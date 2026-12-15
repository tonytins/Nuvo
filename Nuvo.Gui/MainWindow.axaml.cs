using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit.Editing;
using AvaloniaEdit.TextMate;
using FluentIcons.Common;
using Nuvo.Core.Design;
using Nuvo.Core.Editing;
using Nuvo.Core.Pages;
using Nuvo.Core.Rendering;
using Nuvo.Core.Settings;
using Nuvo.Core.Structure;
using Nuvo.Core.Styles;
using Nuvo.Gui.Design;
using Nuvo.Gui.Insert;
using Nuvo.Gui.Logging;
using Nuvo.Gui.Inspector;
using Nuvo.Gui.Menus;
using Nuvo.Gui.Structure;
using Nuvo.Gui.Tabs;
using TextMateSharp.Grammars;

namespace Nuvo.Gui;

/// <summary>
/// Nuvo's window: the bar as the toolbar, the page in Design, Code, or Split view, and a status bar.
/// It's the glue; what doesn't need a window belongs in Nuvo.Core.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly NativeMenu nativeMenu = new();
    private readonly Dictionary<PageView, ToggleButton> viewToggles;
    private PageView view;
    // The pages open, in the order their tabs show, and the one shown in the editor and the design view.
    private readonly List<PageTab> tabs = [];
    private PageTab tab = new(PageDocument.Untitled());
    // Counts every change to the editor's text, showing another page's included, so a reading, or an open, that
    // started before the change is known to be out of date.
    private int edits;
    private bool closingConfirmed;
    private (bool Unsaved, bool CanUndo, bool CanRedo) shownState;
    private readonly StructureQueue structures;
    // Waits for a pause in typing before the page's structure is read again.
    private readonly DispatcherTimer structureTimer = new() { Interval = StructureDelay };
    private PageStructure structure = PageStructure.Empty;
    // The edit the structure was read at; it's current only while no edit has come since.
    private int structureEdit = -1;
    // The chosen element, by its index in the structure: the caret's, or the one clicked in the design or the tag
    // selector. The inspector, Styles, Properties, the design view, and the tag selector show it.
    private int? chosen;
    // Set while choosing an element selects its text, so the editor's selection doesn't choose again.
    private bool syncingSelection;
    // Whether the inspector is shown, and how wide it was last, so hiding it and showing it again keeps the width it
    // was dragged to.
    private bool showsInspector = true;
    private GridLength inspectorWidth = new(260);
    // The same for the bottom panel's height, which the window's layout sets first.
    private bool showsBottom = true;
    private GridLength bottomHeight = new(120);
    // The element the inspector last changed, its tag's name, and the edit that made the change, so the same
    // element is chosen again once the page has been read, rather than whichever the caret is in.
    private (int Index, string Name, int Edit)? inspectedEdit;
    // Set while a click in the design view chooses an element, which needn't be scrolled to: it's under the pointer.
    private bool choosingInDesign;
    // The tag selector's elements, outermost first, in the structure they're from, so choosing an outer one keeps the
    // inner ones, and the way back to them.
    private IReadOnlyList<int> tagPath = [];
    private PageStructure? tagPathIn;
    private bool choosingFromTagPath;
    // Edits asked for and not yet made, oldest first: what's typed in the design view, and formatting. Each is worked
    // out once the page has been read again after the one before, since its places are the reading's, from the
    // reading and the selection's fixed end and caret; null means there's nothing to change.
    private readonly Queue<Func<PageStructure, int, int, PendingEdit?>> typing = new();
    // Set by Make Link, so the new link's address is asked for once the page is read with it.
    private bool focusLinkOnRead;
    // Set while a typed edit is made, so the change isn't taken for someone else's.
    private bool applyingTyping;
    // The page's stylesheets, as last read for the Styles group; shown only while they're the structure's.
    private PageStyles styles = PageStyles.Empty;
    // What Nuvo remembers between runs, where it's kept, its reading, and its saving: each save waits for the one
    // before, so the newest is written last.
    private NuvoSettings settings = new();
    private readonly string settingsPath;
    private readonly Task settingsRead;
    private Task settingsSaving = Task.CompletedTask;
    // Counts showings of the recent pages, so a check for which are gone that a later showing overtook isn't shown.
    private int latestRecent;

    public MainWindow() : this(PageStructure.Read) { }

    /// <summary>A window that reads pages' structure with <paramref name="readStructure"/>, such as a test's own.</summary>
    internal MainWindow(Func<string, PageStructure> readStructure) : this(readStructure, DesignRenderer.Render) { }

    /// <summary>
    /// A window that reads pages' structure with <paramref name="readStructure"/> and draws them with
    /// <paramref name="render"/>, such as a test's stand-in, or draws nothing without one.
    /// </summary>
    internal MainWindow(Func<string, PageStructure> readStructure, Func<RenderRequest, Task<RenderReply>>? render)
        : this(readStructure, render, SettingsLocation) { }

    /// <summary>A window like the one above that keeps its settings at <paramref name="settingsPath"/>.</summary>
    internal MainWindow(Func<string, PageStructure> readStructure, Func<RenderRequest, Task<RenderReply>>? render, string settingsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        this.settingsPath = settingsPath;
        structures = new(readStructure);
        InitializeComponent();
        viewToggles = new()
        {
            [PageView.Design] = DesignToggle,
            [PageView.Code] = CodeToggle,
            [PageView.Split] = SplitToggle,
        };

        TitleBar.Attach(this, TitleBars.Merges());

        // HTML highlighting, in colors that follow the light or dark look.
        RegistryOptions highlightOptions = new(HighlightTheme());
        var highlighting = Editor.InstallTextMate(highlightOptions);
        highlighting.SetGrammar(highlightOptions.GetScopeByLanguageId(highlightOptions.GetLanguageByExtension(".html").Id));
        ActualThemeVariantChanged += (_, _) =>
        {
            highlighting.SetTheme(highlightOptions.LoadTheme(HighlightTheme()));
            // The page's stylesheets may have other rules for this look. The design draws itself again.
            ReadStyles(structure);
        };
        // Highlighting tokenizes on a thread pool thread of its own, which it holds until it's disposed.
        Closed += (_, _) => highlighting.Dispose();
        Editor.TextChanged += (_, _) =>
        {
            edits++;
            // Typing waiting for the page to be read would land at the wrong places after another change.
            if (!applyingTyping)
                typing.Clear();
            ShowEdited();
            // The design's places are the text's as it was read; the caret shows again once it's read again.
            ShowDesignCaret();
            structureTimer.Stop();
            structureTimer.Start();
        };

        // The page's structure is read again after a pause in typing.
        structureTimer.Tick += (_, _) =>
        {
            structureTimer.Stop();
            RequestStructure();
        };
        structures.Read += (read, edit) =>
        {
            // Text typed since was asked for, or will be after the next pause.
            if (edit == edits)
                ShowStructure(read, edit);
        };
        structures.Failed += exception =>
        {
            // Typing waiting for the reading can't be made without it.
            typing.Clear();
            ShowStatus(Words.Get(TextKeys.StatusStructureFailed, exception.Message), isProblem: true);
        };
        Design.Attach(render);
        Design.ElementClicked += index => ChooseQuietly(index, Design.Drawn?.Tree.Structure);
        Design.CaretPlaced += PlaceCaretFromDesign;
        Design.TextTyped += text => Enqueue((read, anchor, caret) => Typed(TypingEdits.Type(read, anchor, caret, text)));
        Design.KeyTyped += key => Enqueue((read, anchor, caret) => Typed(key switch
        {
            TypingKey.Backspace or TypingKey.Delete when anchor != caret => TypingEdits.Delete(read, anchor, caret),
            TypingKey.Backspace => TypingEdits.DeleteBefore(read, caret),
            TypingKey.Delete => TypingEdits.DeleteAfter(read, caret),
            TypingKey.LineBreak => TypingEdits.Split(read, anchor, caret, lineBreak: true),
            _ => TypingEdits.Split(read, anchor, caret, lineBreak: false),
        }));
        Design.RenderFailed += problem => ShowStatus(problem, isProblem: true);
        Design.PageDrawn += CheckDesign;
        Design.WantsLooks = (drawing, colorScheme) =>
            tab.DesignWarnings.Structure != drawing || tab.DesignWarnings.ColorScheme != colorScheme;
        Inspector.SetAttribute = (attribute, value) =>
            EditChosen((text, element) => AttributeEdits.SetValue(text, element, attribute, value));
        Inspector.AddAttribute = (name, value) =>
            EditChosen((text, element) => AttributeEdits.Add(text, element, name, value));
        Inspector.RemoveAttribute = attribute =>
            EditChosen((text, element) => AttributeEdits.Remove(text, element, attribute));
        Properties.Rename = name => Enqueue((read, anchor, caret) => Formatted(BlockEdits.Rename(read, anchor, caret, name)));
        Properties.Strong = MakeStrong;
        Properties.Emphasis = MakeEmphasis;
        Properties.Align = alignment => Enqueue((read, anchor, caret) => Formatted(BlockEdits.Align(read, anchor, caret, alignment)));
        Properties.List = kind => Enqueue((read, anchor, caret) => Formatted(BlockEdits.List(read, anchor, caret, kind)));
        Properties.SetLink = (link, value) => EditElement(link, (text, element) => SetOrAdd(text, element, "href", value));
        Properties.SetTarget = (link, value) => EditElement(link, (text, element) =>
            value is not null ? SetOrAdd(text, element, "target", value)
            : FindAttribute(element, "target") is { } target ? AttributeEdits.Remove(text, element, target)
            : new TextEdit(element.Start, 0, ""));
        Common.Insert = InsertCommon;
        Snippets.Insert = snippet =>
        {
            InsertPiece(snippet.Piece, block: true);
            // The list had the keyboard; what's typed next goes in the snippet.
            if (DesignPane.IsVisible)
                Design.Focus();
            else
                Editor.TextArea.Focus();
        };
        Editor.TextArea.Caret.PositionChanged += (_, _) =>
        {
            ChooseCaretElement();
            ShowDesignCaret();
        };
        // A selection can change without the caret moving, as when the design view sets the caret before it.
        Editor.TextArea.SelectionChanged += (_, _) =>
        {
            ChooseCaretElement();
            ShowDesignCaret();
        };
        Log.Attach(NuvoLog.Buffer);
        Log.GoTo = GoToPlace;
        Closed += (_, _) => Log.Detach();
        WarningCount.Click += (_, _) => ShowBottomPage(LogPage);

        AskWhatToOpen = AskWhatToOpenAsync;
        AskWhereToSave = AskWhereToSaveAsync;
        AskAboutChanges = name => new UnsavedDialog(name).ShowDialog<UnsavedChoice>(this);
        AskAboutAllChanges = names => new UnsavedDialog(names).ShowDialog<UnsavedChoice>(this);
        AskForImage = AskForImageAsync;

        Menus = BuildMenus();
        NativeMenu.SetMenu(this, nativeMenu);
        foreach (var (key, modifiers, run) in (ReadOnlySpan<(Key, KeyModifiers, Action)>)
                 [
                     (Key.N, KeyModifiers.Control, () => Fire(NewPageAsync)),
                     (Key.O, KeyModifiers.Control, () => Fire(ChooseAndOpenAsync)),
                     (Key.S, KeyModifiers.Control, () => Fire(SaveAsync)),
                     (Key.S, KeyModifiers.Control | KeyModifiers.Shift, () => Fire(() => ChooseAndSaveAsAsync(tab))),
                     (Key.W, KeyModifiers.Control, () => Fire(() => CloseTabAsync(tab))),
                     (Key.W, KeyModifiers.Control | KeyModifiers.Shift, Close),
                     (Key.Tab, KeyModifiers.Control, () => ShowNeighbour(1)),
                     (Key.Tab, KeyModifiers.Control | KeyModifiers.Shift, () => ShowNeighbour(-1)),
                     // The editor's own when it has the keyboard; these are for the design view.
                     (Key.Z, KeyModifiers.Control, () => Editor.Undo()),
                     (Key.Z, KeyModifiers.Control | KeyModifiers.Shift, () => Editor.Redo()),
                     (Key.Y, KeyModifiers.Control, () => Editor.Redo()),
                     (Key.B, KeyModifiers.Control, MakeStrong),
                     (Key.I, KeyModifiers.Control, MakeEmphasis),
                     (Key.L, KeyModifiers.Control, MakeLink),
                     (Key.Q, KeyModifiers.Control, Close),
                 ])
        {
            // Bound to the window, so they act only when the focused control, such as the editor, hasn't already.
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, modifiers), Command = AppMenu.Command(run) });
        }

        MenuButton.Click += (_, _) =>
        {
            var flyout = AppMenu.Flyout(Menus);
            flyout.Placement = PlacementMode.BottomEdgeAlignedLeft;
            flyout.ShowAt(MenuButton);
        };
        foreach (var (shown, toggle) in viewToggles)
            toggle.Click += (_, _) => View = shown;
        InspectorTab.Click += (_, _) => ShowsInspector = !ShowsInspector;
        BottomTab.Click += (_, _) => ShowsBottom = !ShowsBottom;
        // The View menu's checks follow the tab shown.
        BottomTabs.SelectionChanged += (_, _) => RefreshMenus();

        StartView.OpenRecent = path => Fire(() => OpenAsync(path));
        StartView.ForgetRecent = ForgetPage;
        StartView.ClearRecent = ClearRecent;
        StartView.OpenOther = () => Fire(ChooseAndOpenAsync);
        StartView.NewBlank = () => Fire(NewPageAsync);
        StartView.ShowAtStartupChanged = ShowStartPageAtStartup;
        PageTabs.Choose = ShowChosenTab;
        PageTabs.CloseTab = closing => Fire(() => CloseTabAsync(closing));
        Closing += OnClosing;

        // Design first: the page is what's opened to be seen.
        view = PageView.Design;
        ShowView();
        ShowSides();
        ShowWarningCount();
        tabs.Add(tab);
        ShowTab(tab, Words.Get(TextKeys.StatusStart));
        settingsRead = ReadSettingsAsync();
    }

    /// <summary>
    /// Where windows keep their settings: <see cref="NuvoSettings.DefaultPath"/>, unless something else, such as the
    /// tests, gives another, so they never write the person's own.
    /// </summary>
    internal static string SettingsLocation { get; set; } = NuvoSettings.DefaultPath;

    /// <summary>The pages opened or saved most recently, newest first, once the settings have been read.</summary>
    internal IReadOnlyList<string> RecentPages => settings.RecentPages;

    /// <summary>Finishes once the settings have been read, and saved as they were last changed.</summary>
    internal async Task SettingsSettledAsync()
    {
        await settingsRead;
        // A save can be queued while the last is awaited.
        while (true)
        {
            var saving = settingsSaving;
            await saving;
            if (saving == settingsSaving)
                return;
        }
    }

    /// <summary>The menus, as the global menu bar and the ☰ button show them; built again as the recent pages change.</summary>
    public IReadOnlyList<AppMenuGroup> Menus { get; private set; }

    /// <summary>The page shown.</summary>
    public PageDocument Page => tab.Page;

    /// <summary>The pages open, in the order their tabs show.</summary>
    internal IReadOnlyList<PageTab> Tabs => tabs;

    /// <summary>The tab shown.</summary>
    /// <summary>
    /// How long typing pauses before the page is read again, for windows made from now on. Tests shorten it, since
    /// waiting it out was most of their time.
    /// </summary>
    internal static TimeSpan StructureDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    internal PageTab ActiveTab => tab;

    /// <summary>The page's text as it's being edited.</summary>
    public string Text => Editor.Text;

    /// <summary>The page's structure, as last read.</summary>
    public PageStructure Structure => structure;

    /// <summary>Whether <see cref="Structure"/> was read from the text as it is now.</summary>
    public bool StructureIsCurrent => structureEdit == edits;

    /// <summary>Whether the page shown differs from what's saved.</summary>
    public bool HasUnsavedChanges => tab.HasUnsavedChanges;

    /// <summary>What the status bar says.</summary>
    public string? StatusText => Status.Text;

    /// <summary>Whether the status bar is reporting a problem.</summary>
    public bool StatusIsProblem => Status.Classes.Contains("problem");

    /// <summary>Asks which page to open, giving its path, or <see langword="null"/>; tests answer it themselves.</summary>
    public Func<Task<string?>> AskWhatToOpen { get; set; }

    /// <summary>Asks where to save the page, giving the path, or <see langword="null"/>; tests answer it themselves.</summary>
    public Func<Task<string?>> AskWhereToSave { get; set; }

    /// <summary>Asks what to do with unsaved changes to the page of this name; tests answer it themselves.</summary>
    public Func<string, Task<UnsavedChoice>> AskAboutChanges { get; set; }

    /// <summary>
    /// Asks what to do with unsaved changes to the pages of these names, as the window closes; tests answer it
    /// themselves.
    /// </summary>
    public Func<IReadOnlyList<string>, Task<UnsavedChoice>> AskAboutAllChanges { get; set; }

    /// <summary>Asks which image to put in, giving its path, or <see langword="null"/>; tests answer it themselves.</summary>
    public Func<Task<string?>> AskForImage { get; set; }

    /// <summary>How the page is shown: its design, its code, or both.</summary>
    public PageView View
    {
        get => view;
        set
        {
            view = Enum.IsDefined(value) ? value : PageView.Design;
            ShowView();
        }
    }

    /// <summary>Whether the inspector is shown at the right.</summary>
    public bool ShowsInspector
    {
        get => showsInspector;
        set
        {
            if (showsInspector == value)
                return;
            showsInspector = value;
            ShowSides();
        }
    }

    /// <summary>
    /// Whether the bottom panel, with Properties and the log, is shown under the page. It's never shown on the start
    /// page, so this is what it does on a page.
    /// </summary>
    public bool ShowsBottom
    {
        get => showsBottom;
        set
        {
            if (showsBottom == value)
                return;
            showsBottom = value;
            ShowBottom();
        }
    }

    /// <summary>A reading of the page's structure is shown, for tests to see which are.</summary>
    internal event Action<PageStructure>? StructureShown;

    /// <summary>The element chosen, by its index in <see cref="Structure"/>, or <see langword="null"/>.</summary>
    internal int? Chosen => chosen;

    /// <summary>The name a page goes by in titles and messages.</summary>
    public static string NameOf(PageDocument page) => page.FileName ?? Words.Get(TextKeys.PageUntitled);

    /// <summary>The name a tab's page goes by: its file's, or Untitled with its number after the first.</summary>
    internal static string NameOf(PageTab of) =>
        of.IsStart ? Words.Get(TextKeys.TabStart)
        : of.Page.FileName
        ?? (of.UntitledNumber <= 1 ? Words.Get(TextKeys.PageUntitled) : Words.Get(TextKeys.PageUntitledNumbered, of.UntitledNumber));

    /// <summary>What to tell someone about a page that couldn't be opened or saved.</summary>
    public static string Describe(PageFileException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var reason = failure.InnerException?.Message ?? "";
        return failure.Problem switch
        {
            PageFileProblem.Missing => Words.Get(TextKeys.PageMissing, failure.Path),
            PageFileProblem.Unreadable => Words.Get(TextKeys.PageUnreadable, failure.Name, reason),
            PageFileProblem.TooLarge => Words.Get(TextKeys.PageTooLarge, failure.Name,
                string.Format(CultureInfo.CurrentCulture, "{0:N0} MB", PageDocument.MaximumSize / (1024 * 1024))),
            PageFileProblem.NotText => Words.Get(TextKeys.PageNotText, failure.Name),
            PageFileProblem.Unencodable when failure.InnerException is UnencodableTextException unencodable =>
                Words.Get(TextKeys.PageUnencodable, failure.Name, unencodable.Encoding, unencodable.CharacterText, unencodable.CharacterReference),
            _ => Words.Get(TextKeys.PageUnwritable, failure.Name, reason),
        };
    }

    /// <summary>What to tell someone about a settings file that couldn't be used, or was only partly.</summary>
    public static string Describe(SettingsProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        return problem.Kind switch
        {
            SettingsProblemKind.Unreadable => Words.Get(TextKeys.SettingsUnreadable, problem.Path, problem.Detail),
            SettingsProblemKind.TooLarge => Words.Get(TextKeys.SettingsTooLarge, problem.Path,
                string.Format(CultureInfo.CurrentCulture, "{0:N0} MB", NuvoSettings.MaximumSize / (1024 * 1024))),
            SettingsProblemKind.NotXml => Words.Get(TextKeys.SettingsNotXml, problem.Path, problem.Detail),
            SettingsProblemKind.NotNuvo => Words.Get(TextKeys.SettingsNotNuvo, problem.Path),
            SettingsProblemKind.Newer => Words.Get(TextKeys.SettingsNewer, problem.Path),
            _ => Words.Get(TextKeys.SettingsSkipped, problem.Path, problem.Detail),
        };
    }

    /// <summary>What to tell someone about an attribute edit that was refused.</summary>
    public static string Describe(AttributeEditException refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        return refusal.Problem switch
        {
            AttributeEditProblem.InvalidName => Words.Get(TextKeys.AttributeInvalidName, refusal.Attribute),
            AttributeEditProblem.AlreadyThere => Words.Get(TextKeys.AttributeAlreadyThere, refusal.Element, refusal.Attribute),
            _ => Words.Get(TextKeys.TagNotChanged, refusal.Element),
        };
    }

    /// <summary>What to tell someone about a tag edit that was refused.</summary>
    public static string Describe(TagEditException refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        return refusal.Problem switch
        {
            TagEditProblem.InvalidName => Words.Get(TextKeys.TagInvalidName, refusal.Name),
            _ => Words.Get(TextKeys.TagNotChanged, refusal.Element),
        };
    }

    /// <summary>What to tell someone about a warning on line <paramref name="line"/>.</summary>
    public static string Describe(PageWarning warning, int line)
    {
        ArgumentNullException.ThrowIfNull(warning);
        var key = warning.Kind switch
        {
            PageWarningKind.NoStartTag => TextKeys.WarningNoStartTag,
            PageWarningKind.NotClosed => TextKeys.WarningNotClosed,
            PageWarningKind.EndTagNotNeeded => TextKeys.WarningEndTagNotNeeded,
            PageWarningKind.EndTagNotAllowed => TextKeys.WarningEndTagNotAllowed,
            PageWarningKind.LowContrast => TextKeys.WarningLowContrast,
            PageWarningKind.SmallText => TextKeys.WarningSmallText,
            _ => TextKeys.WarningOther,
        };
        return warning.Kind switch
        {
            // Rounded down, so a ratio just short of the mark doesn't read as meeting it.
            PageWarningKind.LowContrast => Words.Get(key, line, warning.Source,
                (Math.Floor((warning.Amount ?? 0) * 10) / 10).ToString("0.0", CultureInfo.CurrentCulture)),
            PageWarningKind.SmallText => Words.Get(key, line, warning.Source, (warning.Amount ?? 0).ToString("0.#", CultureInfo.CurrentCulture)),
            _ => Words.Get(key, line, warning.Source),
        };
    }

    /// <summary>Opens <paramref name="path"/> in the background, as the command line asks; a failure is reported.</summary>
    public void BeginOpen(string path) => Fire(() => OpenAsync(path));

    /// <summary>
    /// Starts on the start page, as Nuvo does with no page named, in place of the new page the window starts with.
    /// Once the settings are read, if they say not to show it and it's still all there is, a new page takes its
    /// place again.
    /// </summary>
    public void BeginOnStartPage()
    {
        if (tabs is not [var only] || only != tab || only.IsStart || !only.IsUntouched)
            return;
        var start = PageTab.Start();
        tabs[0] = start;
        ShowTab(start, null);
        Fire(async () =>
        {
            await settingsRead;
            if (!settings.ShowStartPage && tabs is [var still] && still == start && tab == start)
            {
                var blank = NewUntitled();
                tabs[0] = blank;
                ShowTab(blank, null);
            }
        });
    }

    /// <summary>Shows the Start tab, adding it after the others when it isn't open, as View ▸ Start Page does.</summary>
    public void ShowStartPage()
    {
        if (tabs.FirstOrDefault(open => open.IsStart) is not { } start)
        {
            start = PageTab.Start();
            tabs.Add(start);
        }

        ShowTab(start, null);
    }

    /// <summary>
    /// Opens a page in a tab of its own, read off the window's thread; a page that's open already is shown instead.
    /// An Untitled page nobody has changed, if it's the one shown, gives its place to the page.
    /// </summary>
    /// <returns>Whether it was shown; when it wasn't, the status bar says why.</returns>
    public async Task<bool> OpenAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (TabHolding(path) is { } open)
        {
            ShowTab(open, null);
            RememberPage(open.Page.Path);
            return true;
        }

        ShowStatus(Words.Get(TextKeys.StatusOpening, Path.GetFileName(path)), isProblem: false);
        PageDocument opened;
        try
        {
            opened = await PageDocument.OpenAsync(path);
        }
        catch (PageFileException failure)
        {
            ShowStatus(Describe(failure), isProblem: true);
            // A page that's gone has no place among the recent ones.
            if (failure.Problem == PageFileProblem.Missing)
                ForgetPage(path);
            return false;
        }

        var status = opened.Encoding.IsUtf8
            ? Words.Get(TextKeys.StatusOpened, NameOf(opened))
            : Words.Get(TextKeys.StatusOpenedEncoding, NameOf(opened), opened.Encoding);
        // Opened twice at once, the page still gets one tab: the first read made it.
        if (TabHolding(opened.Path) is { } already)
        {
            ShowTab(already, status);
            RememberPage(opened.Path);
            return true;
        }

        NuvoLog.Info(Words.Get(TextKeys.StatusOpened, opened.Path ?? NameOf(opened)));
        PageTab made = new(opened);
        if (tab.IsUntouched)
            tabs[tabs.IndexOf(tab)] = made;
        else
            tabs.Add(made);
        ShowTab(made, status);
        RememberPage(opened.Path);
        return true;
    }

    /// <summary>Starts a new, untitled page in a tab of its own.</summary>
    /// <returns>Whether it did, which it always does; it's a task like the other commands.</returns>
    public Task<bool> NewPageAsync()
    {
        var made = NewUntitled();
        // Begun from the start page, the page takes its place, as an opened one does.
        if (tab.IsStart)
            tabs[tabs.IndexOf(tab)] = made;
        else
            tabs.Add(made);
        ShowTab(made, Words.Get(TextKeys.StatusNewPage));
        return Task.FromResult(true);
    }

    /// <summary>
    /// Closes a tab, after asking about its unsaved changes with it shown. Closing the last page leaves the start
    /// page, or a new, untitled page when the start page isn't to be shown or was the one closed, so the window is
    /// never empty.
    /// </summary>
    /// <returns>Whether it closed; not when the unsaved changes were kept.</returns>
    internal async Task<bool> CloseTabAsync(PageTab closing)
    {
        ArgumentNullException.ThrowIfNull(closing);
        if (!tabs.Contains(closing))
            return false;
        if (closing.HasUnsavedChanges)
        {
            // The question is about the page in front of you.
            ShowChosenTab(closing);
            if (!await LetGoOfChangesAsync(closing))
                return false;
        }

        var index = tabs.IndexOf(closing);
        if (index < 0)
            return true;
        tabs.RemoveAt(index);
        if (tabs.Count == 0)
        {
            var next = closing.IsStart || !settings.ShowStartPage ? NewUntitled() : PageTab.Start();
            tabs.Add(next);
            ShowTab(next, null);
        }
        else if (closing == tab)
        {
            // The tab that slides into its place, or the one before it when it was the last.
            ShowTab(tabs[Math.Min(index, tabs.Count - 1)], null);
        }
        else
        {
            ShowTabs();
        }

        return true;
    }

    /// <summary>Shows a tab, as a click on it does.</summary>
    internal void ShowChosenTab(PageTab shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        if (shown != tab && tabs.Contains(shown))
            ShowTab(shown, null);
    }

    // The next tab along, or the one before, wrapping round at the ends.
    private void ShowNeighbour(int step)
    {
        if (tabs.Count < 2)
            return;
        var index = tabs.IndexOf(tab);
        ShowTab(tabs[((index + step) % tabs.Count + tabs.Count) % tabs.Count], null);
    }

    // A new Untitled page, numbered after the lowest number no open Untitled page has.
    private PageTab NewUntitled()
    {
        var number = 1;
        while (tabs.Any(open => !open.IsStart && open.Page.IsUntitled && open.UntitledNumber == number))
            number++;
        return new PageTab(PageDocument.Untitled()) { UntitledNumber = number };
    }

    // The tab holding the file at a path, if one does.
    private PageTab? TabHolding(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path that can't be made full can't be open; opening it says why.
            return null;
        }

        return tabs.FirstOrDefault(open => SiteFolder.SamePath(open.Page.Path, full));
    }

    /// <summary>
    /// Saves the text exactly as it is, in the page's encoding; an untitled page asks where it goes.
    /// </summary>
    /// <returns>Whether it saved; when it didn't, the status bar says why.</returns>
    public Task<bool> SaveAsync() => SaveAsync(tab);

    /// <summary>Saves the text to <paramref name="path"/>, which becomes the page's file.</summary>
    /// <returns>Whether it saved; when it didn't, the status bar says why.</returns>
    public Task<bool> SaveAsAsync(string path) => SaveAsAsync(tab, path);

    // Saves a tab's page, which needn't be the one shown by the time it's written.
    private async Task<bool> SaveAsync(PageTab saving)
    {
        // The start page has nothing to save.
        if (saving.IsStart)
            return false;
        if (saving.Page.IsUntitled)
            return await ChooseAndSaveAsAsync(saving);

        try
        {
            await saving.Page.SaveAsync(saving.Text.Text);
        }
        catch (PageFileException failure)
        {
            ShowStatus(Describe(failure), isProblem: true);
            return false;
        }

        if (saving == tab)
            ShowSaved();
        else
            ShowTabs();
        RememberPage(saving.Page.Path);
        return true;
    }

    private async Task<bool> SaveAsAsync(PageTab saving, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (saving.IsStart)
            return false;
        // Two tabs on one file would each save over the other's work.
        if (TabHolding(path) is { } other && other != saving)
        {
            ShowStatus(Words.Get(TextKeys.PageAlreadyOpen, Path.GetFileName(path)), isProblem: true);
            return false;
        }

        PageDocument saved;
        try
        {
            saved = await saving.Page.SaveAsAsync(path, saving.Text.Text);
        }
        catch (PageFileException failure)
        {
            ShowStatus(Describe(failure), isProblem: true);
            return false;
        }

        // The tab's page is the new file even if another is shown by now.
        saving.Page = saved;
        if (saving == tab)
            ShowSaved();
        else
            ShowTabs();
        RememberPage(saved.Path);
        return true;
    }

    /// <summary>Reports an exception nothing handled, so the window carries on and says what happened.</summary>
    public void ShowUnexpected(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var message = Words.Get(TextKeys.StatusUnexpected, exception.Message);
        NuvoLog.Unexpected(exception, message);
        DisplayStatus(message, isProblem: true);
    }

    private async Task<bool> ChooseAndOpenAsync() => await AskWhatToOpen() is { } path && await OpenAsync(path);

    /// <summary>Asks where a tab's page goes, and saves it there.</summary>
    /// <returns>Whether it was saved; not choosing a file is not saving.</returns>
    private async Task<bool> ChooseAndSaveAsAsync(PageTab saving) =>
        !saving.IsStart && await AskWhereToSave() is { } path && await SaveAsAsync(saving, PageDocument.WithHtmlExtension(path));

    private async Task<string?> AskWhatToOpenAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Words.Get(TextKeys.ChooseOpen),
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Words.Get(TextKeys.FilesPages)) { Patterns = ["*.html", "*.htm", "*.xhtml"] },
                new FilePickerFileType(Words.Get(TextKeys.FilesAll)) { Patterns = ["*"] },
            ],
        });
        return files is [var file] ? file.TryGetLocalPath() : null;
    }

    private async Task<string?> AskForImageAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Words.Get(TextKeys.ChooseImage),
            AllowMultiple = false,
            SuggestedStartLocation = tab.Page.Path is { } open && Path.GetDirectoryName(open) is { } folder
                ? await StorageProvider.TryGetFolderFromPathAsync(folder)
                : null,
            FileTypeFilter =
            [
                new FilePickerFileType(Words.Get(TextKeys.FilesImages)) { Patterns = ["*.png", "*.gif", "*.jpg", "*.jpeg", "*.webp", "*.svg", "*.bmp"] },
                new FilePickerFileType(Words.Get(TextKeys.FilesAll)) { Patterns = ["*"] },
            ],
        });
        return files is [var file] ? file.TryGetLocalPath() : null;
    }

    private async Task<string?> AskWhereToSaveAsync()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Words.Get(TextKeys.ChooseSaveAs),
            SuggestedFileName = tab.Page.FileName ?? "index.html",
            DefaultExtension = "html",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType(Words.Get(TextKeys.FilesPages)) { Patterns = ["*.html", "*.htm"] }],
        });
        return file?.TryGetLocalPath();
    }

    // Whether whatever's unsaved in a tab has been saved or let go of, asking if there's any.
    private async Task<bool> LetGoOfChangesAsync(PageTab of)
    {
        if (!of.HasUnsavedChanges)
            return true;
        return await AskAboutChanges(NameOf(of)) switch
        {
            UnsavedChoice.Save => await SaveAsync(of),
            UnsavedChoice.DontSave => true,
            _ => false,
        };
    }

    // Whether every unsaved page has been saved or let go of: one page is asked about with it shown, several at once.
    private async Task<bool> LetGoOfAllChangesAsync(IReadOnlyList<PageTab> unsaved)
    {
        if (unsaved is [var only])
        {
            ShowChosenTab(only);
            return await LetGoOfChangesAsync(only);
        }

        switch (await AskAboutAllChanges([.. unsaved.Select(NameOf)]))
        {
            case UnsavedChoice.Save:
                foreach (var saving in unsaved)
                {
                    if (!tabs.Contains(saving))
                        continue;
                    // Where an untitled page goes is asked with it shown; a page that can't be saved is left shown.
                    if (saving.Page.IsUntitled)
                        ShowChosenTab(saving);
                    if (!await SaveAsync(saving))
                    {
                        ShowChosenTab(saving);
                        return false;
                    }
                }

                return true;
            case UnsavedChoice.DontSave:
                return true;
            default:
                return false;
        }
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (closingConfirmed)
            return;
        List<PageTab> unsaved = [.. tabs.Where(open => open.HasUnsavedChanges)];
        if (unsaved.Count == 0)
            return;
        e.Cancel = true;
        try
        {
            if (await LetGoOfAllChangesAsync(unsaved))
            {
                closingConfirmed = true;
                Close();
            }
        }
        catch (Exception exception)
        {
            // Asking failed, so the window stays open and the work with it.
            ShowStatus(Words.Get(TextKeys.StatusUnsavedFailed, exception.Message), isProblem: true);
        }
    }

    /// <summary>Shows About Nuvo. The app's menu works while a dialog is open, so one that is comes forward instead.</summary>
    internal void ShowAbout()
    {
        if (OwnedWindows.Count > 0)
            OwnedWindows[^1].Activate();
        else if (IsVisible)
            Fire(() => new AboutDialog().ShowDialog(this));
    }

    // Runs a command from a menu or a key. Commands report their own failures; anything that slips past is shown
    // rather than lost, since nothing awaits a command.
    private async void Fire(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception)
        {
            ShowUnexpected(exception);
        }
    }

    private void Fire(Func<Task<bool>> work) => Fire(async () => { await work(); });

    // Reads the settings off the window's thread. What's wrong with them is said, and the defaults are used.
    private async Task ReadSettingsAsync()
    {
        var (read, problem) = await Task.Run(() => NuvoSettings.Read(settingsPath));
        settings = read;
        if (problem is not null)
            ShowStatus(Describe(problem), isProblem: true);
        RecentChanged();
    }

    // Puts a page at the top of the recent pages, once the settings are read, so a page opened as Nuvo starts isn't
    // lost when they arrive; then saves them.
    private void RememberPage(string? path)
    {
        if (path is null)
            return;
        Fire(async () =>
        {
            await settingsRead;
            if (!settings.Remember(path))
                return;
            SaveSettings();
            RecentChanged();
        });
    }

    // Takes a page off the recent pages, once the settings are read, and saves them.
    private void ForgetPage(string path) => Fire(async () =>
    {
        await settingsRead;
        if (!settings.RecentPages.Any(page => SiteFolder.SamePath(page, path)))
            return;
        settings.Forget(path);
        SaveSettings();
        RecentChanged();
    });

    // Takes every page off the recent pages, once the settings are read, and saves them.
    private void ClearRecent() => Fire(async () =>
    {
        await settingsRead;
        if (settings.RecentPages.Count == 0)
            return;
        settings.ForgetAll();
        SaveSettings();
        RecentChanged();
    });

    // File > Open Recent lists the recent pages, so the menus are built again with them, then the start page shows them.
    private void RecentChanged()
    {
        Menus = BuildMenus();
        RefreshMenus();
        ShowRecent();
    }

    // "Don't show again" was ticked or cleared: saved once the settings are read, so the reading doesn't undo it.
    private void ShowStartPageAtStartup(bool show) => Fire(async () =>
    {
        await settingsRead;
        if (settings.ShowStartPage == show)
            return;
        settings.ShowStartPage = show;
        SaveSettings();
        ShowRecent();
    });

    // Shows the recent pages on the start page while it's open: at once, then, once it's known off the window's
    // thread which of them are gone, again with those dimmed.
    private void ShowRecent()
    {
        if (!tabs.Any(open => open.IsStart))
            return;
        List<string> recent = [.. settings.RecentPages];
        StartView.Show(recent, new HashSet<string>(), settings.ShowStartPage);
        var ticket = ++latestRecent;
        Fire(async () =>
        {
            var missing = await Task.Run(() => recent.Where(page => !File.Exists(page)).ToHashSet());
            if (ticket == latestRecent && missing.Count > 0)
                StartView.Show(recent, missing, settings.ShowStartPage);
        });
    }

    // Saves the settings as they are now, after any save before; a failure is said, and the next save tries again.
    // Settings from a file that couldn't be used aren't saved, so the file is left as it is.
    private void SaveSettings()
    {
        if (!settings.CanSave)
            return;
        var bytes = settings.ToBytes();
        var before = settingsSaving;
        settingsSaving = SaveSettingsAsync(before, bytes);
    }

    private async Task SaveSettingsAsync(Task before, byte[] bytes)
    {
        await before;
        try
        {
            await Task.Run(() => NuvoSettings.Save(settingsPath, bytes));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowStatus(Words.Get(TextKeys.SettingsUnsaved, exception.Message), isProblem: true);
        }
    }

    // Shows a tab in place of the one shown: its text, with its own undo history, goes in the editor, with the caret,
    // selection, and scrolling it had. The one it replaces keeps its own for when it's shown again.
    private void ShowTab(PageTab shown, string? status)
    {
        if (shown != tab && tabs.Contains(tab))
        {
            var (anchor, caret) = EditorSelection();
            (tab.Anchor, tab.Caret) = (anchor, caret);
            (tab.VerticalOffset, tab.HorizontalOffset) = (Editor.VerticalOffset, Editor.HorizontalOffset);
        }

        // What was asked of the last page is that page's.
        typing.Clear();
        focusLinkOnRead = false;
        inspectedEdit = null;
        tab = shown;
        // Counted whether or not the editor reports the new text as a change, so a reading of the last page's text
        // can't be taken for this one's.
        edits++;
        Editor.Document = shown.Text;
        var length = shown.Text.TextLength;
        var area = Editor.TextArea;
        area.Caret.Offset = Math.Clamp(shown.Caret, 0, length);
        var from = Math.Clamp(shown.Anchor, 0, length);
        if (from != area.Caret.Offset)
            area.Selection = Selection.Create(area, from, area.Caret.Offset);
        // The editor scrolls once it has laid the new text out.
        var (vertical, horizontal) = (shown.VerticalOffset, shown.HorizontalOffset);
        Dispatcher.UIThread.Post(() =>
        {
            if (tab != shown)
                return;
            Editor.ScrollToVerticalOffset(vertical);
            Editor.ScrollToHorizontalOffset(horizontal);
        }, DispatcherPriority.Loaded);
        Design.RevealCaretOnceDrawn();
        ShowStartState();
        ShowState();
        if (status is not null)
            ShowStatus(status, isProblem: false);
        ShowWarningCount();
        // A new page's structure is wanted now, not after a pause.
        structureTimer.Stop();
        RequestStructure();
    }

    // The start page takes the page's place: what works on a page is turned off, the panes say there's no page, and
    // the editor, out of sight, takes no typing.
    private void ShowStartState()
    {
        var onStart = tab.IsStart;
        Editor.IsReadOnly = onStart;
        Panes.IsVisible = !onStart;
        StartView.IsVisible = onStart;
        Common.IsEnabled = !onStart;
        Snippets.IsEnabled = !onStart;
        foreach (var toggle in viewToggles.Values)
            toggle.IsEnabled = !onStart;
        ShowBottom();
        if (onStart)
            ShowRecent();
    }

    // The status bar says how many warnings the page has, as last read, when it has any; on the start page, or before
    // the shown page is read, there's nothing to count.
    private void ShowWarningCount()
    {
        // The design's warnings are of what's drawn, so they count while it's shown.
        var count = tab.IsStart || !StructureIsCurrent ? 0
            : structure.Warnings.Count + (view == PageView.Code ? 0 : tab.DesignWarnings.Warnings.Count);
        WarningCount.IsVisible = count > 0;
        if (count == 0)
            return;
        var words = count == 1 ? Words.Get(TextKeys.WarningCountOne) : Words.Get(TextKeys.WarningCount, count.ToString("N0", CultureInfo.CurrentCulture));
        WarningCount.Content = words;
        ToolTip.SetTip(WarningCount, Words.Get(TextKeys.WarningCountTip));
        AutomationProperties.SetName(WarningCount, words);
    }

    // Logs the page's warnings as they first appear in it, with their lines, so the log isn't filled again at every
    // reading. A warning is known by its kind and its markup, since its place moves as the page is edited; a page
    // with two alike has two logged.
    private void LogNewWarnings(IReadOnlyList<PageWarning> warnings)
    {
        if (tab.IsStart)
            return;
        var document = Editor.Document;
        Dictionary<(PageWarningKind, string), int> seen = [];
        foreach (var warning in warnings)
        {
            var key = (warning.Kind, warning.Source);
            var count = seen[key] = seen.GetValueOrDefault(key) + 1;
            if (count <= tab.LoggedWarnings.GetValueOrDefault(key))
                continue;
            tab.LoggedWarnings[key] = count;
            var line = document.GetLineByOffset(Math.Clamp(warning.Offset, 0, document.TextLength)).LineNumber;
            NuvoLog.PageWarning(Words.Get(TextKeys.LogPageWarning, NameOf(tab), Describe(warning, line)), tab, line);
        }
    }

    // A drawing of the page that's current is checked for design warnings, once for each structure and look drawn. The
    // design asks for looks until then; a drawing without them, as when scrolled, or from a pgmk too old to give them, has
    // nothing to check.
    private void CheckDesign(DrawnPage drawn, ColorScheme colorScheme)
    {
        if (tab.IsStart || !StructureIsCurrent || drawn.Tree.Structure != structure || drawn.Map.Looks is null)
            return;
        // A drawing asked for before the look changed; the one that follows is checked.
        if (colorScheme != PageColorScheme)
            return;
        if (tab.DesignWarnings.Structure == structure && tab.DesignWarnings.ColorScheme == colorScheme)
            return;
        var found = DesignChecks.Find(drawn);
        tab.DesignWarnings = (found, structure, colorScheme);
        ShowWarningCount();
        LogNewWarnings(found);
    }

    private void RequestStructure() => structures.Request(Editor.Text, edits);

    private void ShowStructure(PageStructure read, int edit)
    {
        structure = read;
        structureEdit = edit;
        StructureShown?.Invoke(read);
        // The last structure's index means nothing in this one.
        chosen = null;
        ShowWarningCount();
        LogNewWarnings(read.Warnings);

        // After an inspector edit, the element it changed stays chosen; it's at the same index in the new structure,
        // since an attribute edit adds and removes no elements.
        if (inspectedEdit is { } changed && changed.Edit == edit && changed.Index < read.Elements.Count
            && read.Elements[changed.Index].Name == changed.Name)
        {
            chosen = changed.Index;
            ShowChosen();
        }
        else
        {
            ChooseCaretElement();
        }

        inspectedEdit = null;
        ReadStyles(read);
        ShowDesignCaret();
        if (focusLinkOnRead && typing.Count == 0)
        {
            focusLinkOnRead = false;
            Properties.FocusLink();
        }

        // Typing that waited for this reading is made now; the page is drawn once it's all made and read.
        if (typing.Count > 0 && MakePending())
            return;
        // Last, once the choice is settled, since drawing can finish at once and show the choice.
        DrawDesign();
    }

    // The inspector and the design view show the chosen element. The design view shows it only when it's drawing the
    // same structure, since its places are that structure's.
    private void ShowChosen()
    {
        var chosen = this.chosen is { } index && index < structure.Elements.Count ? this.chosen : null;
        var shown = chosen is { } element ? structure.Elements[element] : null;
        Inspector.Show(shown);
        ShowStyles(chosen);
        InspectorGroup.Detail = shown is null ? "" : Words.Get(TextKeys.InspectorElement, shown.Name);
        var (anchor, caret) = EditorSelection();
        Properties.Show(shown, structure, BlockEdits.PropertiesOf(structure, anchor, caret));
        Design.Choose(chosen, structure, bringIntoView: !choosingInDesign);
        ShowTagPath(chosen);
    }

    // Until this structure's stylesheets are read, the last ones would name the wrong elements.
    private void ShowStyles(int? chosen) =>
        StyleRules.Show(styles.Structure == structure ? styles : PageStyles.Empty, styles.Structure == structure ? chosen : null);

    // Reads the stylesheets of a structure off the window's thread, and shows them once they're read, unless the page
    // was read again, or Nuvo's look changed, meanwhile. A failure is reported and leaves the group as it was.
    private void ReadStyles(PageStructure read)
    {
        var reading = tab;
        var colorScheme = PageColorScheme;
        var folder = reading.Page.Path is { } path ? Path.GetDirectoryName(path) : null;
        Fire(async () =>
        {
            var found = await Task.Run(() => PageStyles.ReadAsync(read, folder, colorScheme));
            if (read != structure || reading != tab || colorScheme != PageColorScheme)
                return;
            styles = found;
            ShowStyles(chosen);
        });
    }

    // The tag selector shows the chosen element and those it's inside. Choosing one of its tags keeps those inside
    // it, so the way back in stays.
    private void ShowTagPath(int? chosen)
    {
        if (chosen is not { } index)
            tagPath = [];
        else if (!choosingFromTagPath || tagPathIn != structure || !tagPath.Contains(index))
            tagPath = structure.AncestorsOf(index);

        tagPathIn = structure;
        TagPath.Children.Clear();
        foreach (var element in tagPath)
        {
            Button tag = new() { Content = TagLabel(structure.Elements[element]), Classes = { "tag" } };
            tag.Classes.Set("chosen", element == chosen);
            tag.Click += (_, _) =>
            {
                choosingFromTagPath = true;
                try
                {
                    ChooseQuietly(element, tagPathIn);
                }
                finally
                {
                    choosingFromTagPath = false;
                }
            };
            TagPath.Children.Add(tag);
        }
    }

    /// <summary>
    /// How the tag selector names an element: its tag, with its id after <c>#</c> and its classes
    /// after dots, as CSS selects them.
    /// </summary>
    internal static string TagLabel(PageElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var label = new System.Text.StringBuilder("<").Append(element.Name);
        if (element.Attribute("id") is { Length: > 0 } id && !id.Any(char.IsWhiteSpace))
            label.Append('#').Append(id);
        if (element.Attribute("class") is { } classes)
        {
            foreach (var name in classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                label.Append('.').Append(name);
        }

        return label.Append('>').ToString();
    }

    // Draws the page in the design view when it's shown and isn't drawing this structure already.
    private void DrawDesign()
    {
        if (tab.IsStart || !DesignPane.IsVisible || Design.Shown == structure)
            return;
        var drawing = structure;
        var drawn = tab;
        var folder = drawn.Page.Path is { } path ? Path.GetDirectoryName(path) : null;
        Fire(async () =>
        {
            await Design.ShowAsync(drawing, folder);
            if (drawing == structure && drawn == tab)
                ShowChosen();
        });
    }

    // Chooses an element from the design view or the tag selector, where it's in sight, so the design doesn't scroll.
    private void ChooseQuietly(int index, PageStructure? from)
    {
        // A click on an older drawing would choose by that drawing's places.
        if (from != structure || !StructureIsCurrent || index >= structure.Elements.Count)
            return;
        choosingInDesign = true;
        try
        {
            Choose(index);
        }
        finally
        {
            choosingInDesign = false;
        }
    }

    // The design view placed the caret or made a selection: the editor's move with it, and the choice follows.
    private void PlaceCaretFromDesign(int anchor, int caret)
    {
        // Places from an older drawing are that drawing's.
        if (Design.Drawn?.Tree.Structure != structure || !StructureIsCurrent)
            return;
        var length = Editor.Document.TextLength;
        anchor = Math.Clamp(anchor, 0, length);
        caret = Math.Clamp(caret, 0, length);
        var area = Editor.TextArea;
        choosingInDesign = true;
        try
        {
            area.Caret.Offset = caret;
            if (anchor == caret)
                area.ClearSelection();
            else
                area.Selection = Selection.Create(area, anchor, caret);
            if (CodePane.IsVisible)
                area.Caret.BringCaretToView();
        }
        finally
        {
            choosingInDesign = false;
        }
    }

    // An edit waits its turn behind what was asked for before it.
    private void Enqueue(Func<PageStructure, int, int, PendingEdit?> make)
    {
        // The start page has no page to change.
        if (tab.IsStart)
            return;
        typing.Enqueue(make);
        if (typing.Count == 1)
            MakePending();
    }

    private static PendingEdit Typed(TypingEdit typed) => new(typed.Edit, typed.Caret, typed.Caret);

    private static PendingEdit Formatted(FormatEdit formatted) => new(formatted.Edit, formatted.Start, formatted.End);

    private void MakeStrong() => Enqueue((read, anchor, caret) => Formatted(FormatEdits.Toggle(read, anchor, caret, "strong", FormatEdits.Strong)));

    private void MakeEmphasis() => Enqueue((read, anchor, caret) => Formatted(FormatEdits.Toggle(read, anchor, caret, "em", FormatEdits.Emphasis)));

    // Makes the selection a link, or, in one already, chooses it; either way the Properties panel's Link then has the
    // keyboard for its address.
    private void MakeLink() => Enqueue((read, anchor, caret) =>
    {
        focusLinkOnRead = true;
        if (FormatEdits.Around(read, anchor, caret, FormatEdits.Links) is { } link)
        {
            ChooseQuietly(link, read);
            focusLinkOnRead = false;
            Properties.FocusLink();
            return null;
        }

        return Formatted(FormatEdits.Link(read, anchor, caret));
    });

    // The Insert buttons' pieces: blocks go after the block the caret is in, the rest at the caret.
    private void InsertCommon(CommonPiece piece)
    {
        switch (piece)
        {
            case CommonPiece.Link:
                InsertLink();
                break;
            case CommonPiece.Image:
                Fire(InsertImageAsync);
                break;
            case CommonPiece.Table:
                InsertPiece(Pieces.Table, block: true);
                break;
            case CommonPiece.Rule:
                InsertPiece(Pieces.Rule, block: true);
                break;
            case CommonPiece.LineBreak:
                InsertPiece(Pieces.LineBreak, block: false);
                break;
            case CommonPiece.Division:
                InsertPiece(Pieces.Division, block: true);
                break;
        }
    }

    private void InsertPiece(HtmlPiece piece, bool block) => Enqueue((read, _, caret) =>
        Formatted(block ? InsertEdits.Block(read, caret, piece) : InsertEdits.Inline(read, caret, piece)));

    // A selection becomes a link, as Make Link makes it; at a caret, a new link's words are put in, selected for
    // typing over. Either way the Properties panel's Link then has the keyboard for its address.
    private void InsertLink()
    {
        var (anchor, caret) = EditorSelection();
        if (anchor != caret)
        {
            MakeLink();
            return;
        }

        var words = Words.Get(TextKeys.CommonLinkWords);
        Enqueue((read, _, at) =>
        {
            focusLinkOnRead = true;
            return Formatted(InsertEdits.Inline(read, at, Pieces.Link(words)));
        });
    }

    // Asks for an image and puts it in at the caret, named as the page names files beside it.
    private async Task InsertImageAsync()
    {
        var asked = tab;
        if (asked.IsStart)
            return;
        // Asked for one page, the image doesn't go in another.
        if (await AskForImage() is not { } path || asked != tab)
            return;
        var folder = asked.Page.Path is { } open ? Path.GetDirectoryName(open) : null;
        InsertPiece(Pieces.Image(PageResources.Reference(folder, path)), block: false);
    }

    private void RemoveLink() => Enqueue((read, anchor, caret) => Formatted(FormatEdits.Unlink(read, anchor, caret)));

    // Makes what's waiting into edits, one at a time, each against the page as it was read after the one before;
    // when the reading is behind, asks for it at once, and goes on when it comes. A refusal is reported, and what was
    // asked for after it is let go.
    // Returns whether it changed the text.
    private bool MakePending()
    {
        var changed = false;
        while (typing.Count > 0)
        {
            if (!StructureIsCurrent)
            {
                structureTimer.Stop();
                RequestStructure();
                return changed;
            }

            var make = typing.Dequeue();
            var area = Editor.TextArea;
            var (anchor, caret) = EditorSelection();

            PendingEdit? made;
            try
            {
                made = make(structure, anchor, caret);
            }
            catch (Exception refusal) when (refusal is TypingEditException or FormatEditException or TagEditException or AttributeEditException)
            {
                typing.Clear();
                focusLinkOnRead = false;
                // Backspace at the page's start, or Delete at its end, has nothing to do, and says nothing.
                if (Refusal(refusal) is { } words)
                    ShowStatus(words, isProblem: true);
                // A control the refusal came from, such as Format, goes back to what the page says.
                ShowChosen();
                return changed;
            }

            if (made is not { } edit || edit.Edit.IsEmpty)
                continue;
            applyingTyping = true;
            choosingInDesign = true;
            try
            {
                Editor.Document.Replace(edit.Edit.Offset, edit.Edit.Length, edit.Edit.Text);
                var length = Editor.Document.TextLength;
                var (newAnchor, newCaret) = (Math.Clamp(edit.Anchor, 0, length), Math.Clamp(edit.Caret, 0, length));
                area.Caret.Offset = newCaret;
                if (newAnchor == newCaret)
                    area.ClearSelection();
                else
                    area.Selection = Selection.Create(area, newAnchor, newCaret);
                if (CodePane.IsVisible)
                    area.Caret.BringCaretToView();
            }
            finally
            {
                applyingTyping = false;
                choosingInDesign = false;
            }

            changed = true;
            Design.RevealCaretOnceDrawn();
        }

        // Read at once, rather than after a pause, so the caret is drawn again as soon as it can be.
        if (changed)
        {
            structureTimer.Stop();
            RequestStructure();
        }

        return changed;
    }

    // What to say about an edit that was refused, or null when there's nothing to say.
    private static string? Refusal(Exception exception) => exception switch
    {
        TypingEditException { Problem: TypingEditProblem.NotInText } => Words.Get(TextKeys.TypingNotInText),
        TypingEditException { Problem: TypingEditProblem.CrossesBlock } => Words.Get(TextKeys.TypingCrossesBlock),
        FormatEditException { Problem: FormatEditProblem.NotInText } => Words.Get(TextKeys.TypingNotInText),
        FormatEditException { Problem: FormatEditProblem.NothingSelected } => Words.Get(TextKeys.FormatNothingSelected),
        FormatEditException { Problem: FormatEditProblem.NotFormatted } => Words.Get(TextKeys.FormatNoLink),
        FormatEditException { Problem: FormatEditProblem.NoBlock } => Words.Get(TextKeys.FormatNoBlock),
        TagEditException tag => Describe(tag),
        AttributeEditException attribute => Describe(attribute),
        _ => null,
    };

    // The design view shows the editor's caret and selection while the structure it draws is the text's.
    private void ShowDesignCaret()
    {
        var (anchor, caret) = EditorSelection();
        Design.ShowCaret(anchor, caret, StructureIsCurrent ? structure : null);
    }

    // The editor's selection, where it began and where the caret is; both the caret when nothing's selected.
    private (int Anchor, int Caret) EditorSelection()
    {
        var area = Editor.TextArea;
        var caret = area.Caret.Offset;
        var anchor = caret;
        if (!area.Selection.IsEmpty && area.Selection.SurroundingSegment is { } selected)
            anchor = caret == selected.Offset ? selected.EndOffset : selected.Offset;
        return (anchor, caret);
    }

    // An inspector edit to the element it shows.
    private bool EditChosen(Func<string, PageElement, TextEdit> makeEdit) =>
        Inspector.Element is { } element && EditElement(element, makeEdit);

    // Makes a designer edit to an element's tag, as one change to the text that one Undo takes back, then reads the
    // page again at once. Refused, it's reported and the page is left as it was. The chosen element stays chosen;
    // after a rename, it's chosen again by the selection choosing it made, which the edit falls inside, rather than
    // by its old name.
    private bool EditElement(PageElement element, Func<string, PageElement, TextEdit> makeEdit)
    {
        if (tab.IsStart)
            return false;
        // The element's places are only right for the text they were read from.
        if (!StructureIsCurrent)
        {
            structureTimer.Stop();
            RequestStructure();
            ShowStatus(Words.Get(TextKeys.AttributeBehind), isProblem: true);
            return false;
        }

        TextEdit edit;
        try
        {
            edit = makeEdit(Editor.Text, element);
        }
        catch (AttributeEditException refusal)
        {
            ShowStatus(Describe(refusal), isProblem: true);
            return false;
        }
        catch (TagEditException refusal)
        {
            ShowStatus(Describe(refusal), isProblem: true);
            return false;
        }

        if (edit.IsEmpty)
            return true;
        var name = chosen is { } index && index < structure.Elements.Count ? structure.Elements[index].Name : null;
        Editor.Document.Replace(edit.Offset, edit.Length, edit.Text);
        inspectedEdit = chosen is { } changed && name is not null ? (changed, name, edits) : null;
        structureTimer.Stop();
        RequestStructure();
        return true;
    }

    /// <summary>
    /// Chooses an element of the current structure, as a click on it in the design view or the tag selector does:
    /// its text is selected, and the inspector and the rest show it. <see langword="null"/> chooses none.
    /// </summary>
    internal void Choose(int? choice)
    {
        if (choice is null)
        {
            chosen = null;
            ShowChosen();
            return;
        }

        if (!StructureIsCurrent || choice is not (>= 0 and var index) || index >= structure.Elements.Count)
            return;
        chosen = index;
        var element = structure.Elements[index];
        syncingSelection = true;
        try
        {
            Editor.Select(element.Start, element.End - element.Start);
            var location = Editor.Document.GetLocation(element.Start);
            Editor.ScrollTo(location.Line, location.Column);
        }
        finally
        {
            syncingSelection = false;
        }

        ShowChosen();
    }

    // The caret's element, or the selection's, is chosen.
    private void ChooseCaretElement()
    {
        if (syncingSelection || !StructureIsCurrent)
            return;
        // A selection, such as one choosing an element made, chooses the element that holds it; the caret is at its end.
        chosen = Editor.SelectionLength > 0
            ? structure.ElementAround(Editor.SelectionStart, Editor.SelectionStart + Editor.SelectionLength)
            : structure.ElementAt(Editor.CaretOffset);
        ShowChosen();
    }

    /// <summary>
    /// Goes to a warning from the log: the caret goes to the start of its line, in its page, which is shown if it
    /// isn't. The line is where the warning was when it was logged; the page may have changed since.
    /// </summary>
    internal void GoToPlace(LogPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (!tabs.Contains(place.Page))
        {
            ShowStatus(Words.Get(TextKeys.LogPageClosed, NameOf(place.Page)), isProblem: false);
            return;
        }

        if (place.Page != tab)
            ShowTab(place.Page, null);
        var document = Editor.Document;
        var line = document.GetLineByNumber(Math.Clamp(place.Line, 1, document.LineCount));
        Editor.TextArea.ClearSelection();
        Editor.CaretOffset = line.Offset;
        // After a tab shown puts its scrolling back, which waits for the editor's layout too.
        Dispatcher.UIThread.Post(() => Editor.TextArea.Caret.BringCaretToView(), DispatcherPriority.Loaded);
        Design.RevealCaretOnceDrawn();
        if (CodePane.IsVisible)
            Editor.TextArea.Focus();
        else
            Design.Focus();
    }

    private void ShowSaved()
    {
        ShowState();
        ShowStatus(Words.Get(TextKeys.StatusSaved, NameOf(tab)), isProblem: false);
        NuvoLog.Info(Words.Get(TextKeys.StatusSaved, tab.Page.Path ?? NameOf(tab)));
    }

    // After an edit, the title and menus follow only when what's unsaved or undoable changed, so typing doesn't
    // rebuild the menus at every key.
    private void ShowEdited()
    {
        if ((HasUnsavedChanges, Editor.CanUndo, Editor.CanRedo) != shownState)
            ShowState();
    }

    // Shows what's unsaved and undoable in the title and menus, and remembers it for ShowEdited. Anything that
    // changes it without an edit, such as saving or opening, must come through here.
    private void ShowState()
    {
        shownState = (HasUnsavedChanges, Editor.CanUndo, Editor.CanRedo);
        ShowTitle();
        ShowTabs();
        RefreshMenus();
    }

    // The tabs show each page's name and whether it has unsaved changes; called whenever either may have changed.
    private void ShowTabs() =>
        PageTabs.Show(tabs, tab, NameOf, open => open.Page.Path ?? NameOf(open));

    private void ShowTitle() =>
        Title = tab.IsStart ? Words.Get(TextKeys.AppName)
            : Words.Get(HasUnsavedChanges ? TextKeys.TitlePageEdited : TextKeys.TitlePage, NameOf(tab));

    private void ShowView()
    {
        var showsCode = view is PageView.Code or PageView.Split;
        var showsDesign = view is PageView.Design or PageView.Split;
        // The caret may have moved in the design while the code was hidden; the code opens where it is.
        var revealCode = showsCode && !CodePane.IsVisible;
        CodePane.IsVisible = showsCode;
        DesignPane.IsVisible = showsDesign;
        PaneSplitter.IsVisible = view == PageView.Split;
        // A hidden pane gives its row up, so the other fills the window.
        // The design is above the code.
        Panes.RowDefinitions[0].Height = showsDesign ? GridLength.Star : new GridLength(0);
        Panes.RowDefinitions[1].Height = view == PageView.Split ? new GridLength(4) : new GridLength(0);
        Panes.RowDefinitions[2].Height = showsCode ? GridLength.Star : new GridLength(0);
        // The tabs float over the top of the page. The design scrolls clear of them; alone, the code starts below them.
        Editor.Margin = new Thickness(0, view == PageView.Code ? Tokens.TabInset : 0, 0, 0);

        if (revealCode)
            Dispatcher.UIThread.Post(() => Editor.TextArea.Caret.BringCaretToView(), DispatcherPriority.Loaded);

        // A toggle clicked while on would turn itself off; the view in use always shows as on.
        foreach (var (shown, toggle) in viewToggles)
            toggle.IsChecked = shown == view;
        RefreshMenus();
        ShowBottom();
        ShowWarningCount();
        // The design isn't drawn while it's hidden, so it may be behind the page.
        DrawDesign();
    }

    // The bottom panel, under the page in every view: Properties, which goes with the design, so Code view hides its
    // tab and shows the log, and the log. Hidden from its edge's tab, it keeps the edge so the tab can bring it back.
    // The start page has nothing to show there. Called from ShowView in the constructor, before the menus exist.
    private void ShowBottom()
    {
        var rows = PageColumn.RowDefinitions;
        // The splitter may have changed the height since it was set.
        if (rows[2].Height is { IsAbsolute: true, Value: > 0 } height)
            bottomHeight = height;

        var onPage = !tab.IsStart;
        var shown = onPage && showsBottom;
        var withProperties = view != PageView.Code;
        // Typing mustn't go on into a part that can't be seen. A tab's content is drawn by the TabControl, not inside
        // its TabItem, so it's the pane that's asked; and it's asked before the switch, which takes the keyboard away.
        var loseFocus = !shown && BottomSide.IsKeyboardFocusWithin || !withProperties && Properties.IsKeyboardFocusWithin;
        if (!withProperties && BottomTabs.SelectedItem == PropertiesPage)
            BottomTabs.SelectedItem = LogPage;
        PropertiesPage.IsVisible = withProperties;
        if (loseFocus)
            FocusPage();
        rows[1].Height = new GridLength(onPage ? 8 : 0);
        rows[2].Height = shown ? bottomHeight : new GridLength(0);
        BottomEdge.IsVisible = onPage;
        BottomTab.IsVisible = onPage;
        BottomSplitter.IsVisible = shown;
        BottomSide.IsVisible = shown;
        ShowTab(BottomTab, BottomTabIcon, showsBottom ? Symbol.CaretDown : Symbol.CaretUp,
            showsBottom ? TextKeys.EdgeHideBottom : TextKeys.EdgeShowBottom);
        RefreshMenus();
    }

    /// <summary>
    /// Shows the bottom panel on <paramref name="page"/>, Properties or the log, as the View menu and the warning count
    /// ask. Properties can't be shown in Code view.
    /// </summary>
    internal void ShowBottomPage(TabItem page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page == PropertiesPage && view == PageView.Code)
            return;
        BottomTabs.SelectedItem = page;
        showsBottom = true;
        ShowBottom();
    }

    // Whether the bottom panel shows this page now, which the View menu checks.
    private bool ShowsBottomPage(TabItem page) => showsBottom && !tab.IsStart && BottomTabs.SelectedItem == page;

    // A View menu item for a bottom panel page: shows the panel on it, or hides the panel when it's already showing it.
    private void ToggleBottomPage(TabItem page)
    {
        if (ShowsBottomPage(page))
            ShowsBottom = false;
        else
            ShowBottomPage(page);
    }

    private void ShowSides()
    {
        ShowSide(InspectorSide, InspectorSplitter, 2, showsInspector, ref inspectorWidth);
        // The tab's caret points the way the pane would go: toward the window's edge to hide it, back out to show it.
        ShowTab(InspectorTab, InspectorTabIcon, showsInspector ? Symbol.CaretRight : Symbol.CaretLeft,
            showsInspector ? TextKeys.EdgeHideInspector : TextKeys.EdgeShowInspector);
        RefreshMenus();
    }

    private static void ShowTab(Button tab, FluentIcons.Avalonia.SymbolIcon icon, Symbol caret, string key)
    {
        icon.Symbol = caret;
        var words = Words.Get(key);
        ToolTip.SetTip(tab, words);
        AutomationProperties.SetName(tab, words);
    }

    // A hidden side gives its column up, so the page fills the room. Its edge stays, with the tab to bring it back,
    // but can't be dragged, since there's nothing to size.
    private void ShowSide(Control pane, GridSplitter splitter, int column, bool shows, ref GridLength width)
    {
        var columns = Columns.ColumnDefinitions;
        if (shows)
        {
            columns[column].Width = width;
        }
        else
        {
            // The splitter may have changed it since it was shown.
            if (pane.IsVisible && columns[column].Width.Value > 0)
                width = columns[column].Width;
            // Typing mustn't go on into a pane that can't be seen.
            if (pane.IsKeyboardFocusWithin)
                FocusPage();
            columns[column].Width = new GridLength(0);
        }

        pane.IsVisible = shows;
        splitter.IsVisible = shows;
    }

    private void FocusPage()
    {
        if (CodePane.IsVisible)
            Editor.TextArea.Focus();
        else
            Focus();
    }

    private List<AppMenuGroup> BuildMenus()
    {
        KeyGesture Ctrl(Key key, KeyModifiers more = KeyModifiers.None) => new(key, KeyModifiers.Control | more);
        bool OnPage() => !tab.IsStart;
        MenuCommand ViewItem(PageView shown, string key) =>
            new(Words.Get(key), () => View = shown, IsEnabled: OnPage, IsChecked: () => View == shown);

        return
        [
            new(Words.Get(TextKeys.MenuFile),
            [
                new MenuCommand(Words.Get(TextKeys.ItemNewPage), () => Fire(NewPageAsync), Ctrl(Key.N)),
                new MenuCommand(Words.Get(TextKeys.ItemOpen), () => Fire(ChooseAndOpenAsync), Ctrl(Key.O)),
                OpenRecentMenu(),
                new MenuSeparator(),
                new MenuCommand(Words.Get(TextKeys.ItemSave), () => Fire(SaveAsync), Ctrl(Key.S), () => OnPage() && (HasUnsavedChanges || tab.Page.IsUntitled)),
                new MenuCommand(Words.Get(TextKeys.ItemSaveAs), () => Fire(() => ChooseAndSaveAsAsync(tab)), Ctrl(Key.S, KeyModifiers.Shift), OnPage),
                new MenuSeparator(),
                new MenuCommand(Words.Get(TextKeys.ItemClosePage), () => Fire(() => CloseTabAsync(tab)), Ctrl(Key.W)),
                new MenuCommand(Words.Get(TextKeys.ItemCloseWindow), Close, Ctrl(Key.W, KeyModifiers.Shift)),
                new MenuCommand(Words.Get(TextKeys.ItemQuit), Close, Ctrl(Key.Q)),
            ]),
            new(Words.Get(TextKeys.MenuEdit),
            [
                new MenuCommand(Words.Get(TextKeys.ItemUndo), () => Editor.Undo(), Ctrl(Key.Z), () => Editor.CanUndo),
                new MenuCommand(Words.Get(TextKeys.ItemRedo), () => Editor.Redo(), Ctrl(Key.Z, KeyModifiers.Shift), () => Editor.CanRedo),
            ]),
            new(Words.Get(TextKeys.MenuFormat),
            [
                new MenuCommand(Words.Get(TextKeys.ItemStrong), MakeStrong, Ctrl(Key.B), OnPage),
                new MenuCommand(Words.Get(TextKeys.ItemEmphasis), MakeEmphasis, Ctrl(Key.I), OnPage),
                new MenuSeparator(),
                new MenuCommand(Words.Get(TextKeys.ItemMakeLink), MakeLink, Ctrl(Key.L), OnPage),
                new MenuCommand(Words.Get(TextKeys.ItemRemoveLink), RemoveLink, IsEnabled: OnPage),
            ]),
            new(Words.Get(TextKeys.MenuView),
            [
                ViewItem(PageView.Design, TextKeys.ViewDesign),
                ViewItem(PageView.Code, TextKeys.ViewCode),
                ViewItem(PageView.Split, TextKeys.ViewSplit),
                new MenuSeparator(),
                new MenuCommand(Words.Get(TextKeys.ItemStartPage), ShowStartPage),
                new MenuSeparator(),
                new MenuCommand(Words.Get(TextKeys.ItemInspector), () => ShowsInspector = !ShowsInspector, IsChecked: () => ShowsInspector),
                new MenuCommand(Words.Get(TextKeys.ItemProperties), () => ToggleBottomPage(PropertiesPage),
                    IsEnabled: () => OnPage() && View != PageView.Code, IsChecked: () => ShowsBottomPage(PropertiesPage)),
                new MenuCommand(Words.Get(TextKeys.ItemLog), () => ToggleBottomPage(LogPage),
                    IsEnabled: OnPage, IsChecked: () => ShowsBottomPage(LogPage)),
            ]),
            .. HelpMenu(),
        ];
    }

    // About Nuvo, except on macOS, which has it in the menu under the app's name.
    private IEnumerable<AppMenuGroup> HelpMenu() => OperatingSystem.IsMacOS()
        ? []
        : [new(Words.Get(TextKeys.MenuHelp), [new MenuCommand(Words.Get(TextKeys.ItemAbout), ShowAbout)])];

    // The recent pages, then Clear Recent. Each is named by its file, then its folder, since many sites have an
    // index.html; a menu too narrow for the whole of it cuts the folder, not the name.
    private AppMenuGroup OpenRecentMenu()
    {
        List<MenuEntry> entries = [.. settings.RecentPages.Select(page => new MenuCommand(RecentTitle(page), () => Fire(() => OpenAsync(page))))];
        if (entries.Count > 0)
            entries.Add(new MenuSeparator());
        entries.Add(new MenuCommand(Words.Get(TextKeys.ItemClearRecent), ClearRecent, IsEnabled: () => settings.RecentPages.Count > 0));
        return new AppMenuGroup(Words.Get(TextKeys.ItemOpenRecent), entries);
    }

    /// <summary>A recent page as File > Open Recent names it: its file, then its folder.</summary>
    internal static string RecentTitle(string page) =>
        (Path.GetFileName(page), Path.GetDirectoryName(page)) is ({ Length: > 0 } name, { Length: > 0 } folder)
            ? Words.Get(TextKeys.ItemRecentPage, name, folder)
            : page;

    // The global menu bar holds a copy of the menus, so it's filled again whenever what's enabled or checked changes.
    // Menus is null only while the constructor builds it.
    private void RefreshMenus()
    {
        if (Menus is not null)
            AppMenu.Fill(nativeMenu, Menus);
    }

    // Says something in the status bar; a problem goes in the log too.
    private void ShowStatus(string message, bool isProblem)
    {
        if (isProblem)
            NuvoLog.Problem(message);
        DisplayStatus(message, isProblem);
    }

    private void DisplayStatus(string message, bool isProblem)
    {
        Status.Text = message;
        Status.Classes.Set("problem", isProblem);
    }

    // The look pages are drawn in and their stylesheets read for: Nuvo's own.
    private ColorScheme PageColorScheme => DesignView.ColorSchemeFor(ActualThemeVariant);

    private ThemeName HighlightTheme() => ActualThemeVariant == ThemeVariant.Dark ? ThemeName.DarkPlus : ThemeName.LightPlus;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Where the desktop shows the menus in its own menu bar, ☰ would only repeat them, and its divider would lead
        // nowhere. Both are null while InitializeComponent loads the window.
        if (change.Property == NativeMenu.IsNativeMenuExportedProperty && MenuButton is not null && MenuDivider is not null)
        {
            MenuButton.IsVisible = !NativeMenu.GetIsNativeMenuExported(this);
            MenuDivider.IsVisible = MenuButton.IsVisible;
        }
    }

    private static PageAttribute? FindAttribute(PageElement element, string name) =>
        element.Attributes.FirstOrDefault(attribute => string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase));

    // Sets an attribute's value, adding it when the element hasn't got it.
    private static TextEdit SetOrAdd(string text, PageElement element, string name, string value) =>
        FindAttribute(element, name) is { } attribute
            ? AttributeEdits.SetValue(text, element, attribute, value)
            : AttributeEdits.Add(text, element, name, value);
}

/// <summary>An edit worked out from the page and the selection, and the selection after it.</summary>
internal readonly record struct PendingEdit(TextEdit Edit, int Anchor, int Caret);
