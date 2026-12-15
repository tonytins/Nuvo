using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Nuvo.Core.Editing;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Properties;

/// <summary>
/// The Properties panel: what the text the caret or selection is in is, in two rows. The first
/// has Format, which makes its paragraph a heading or the like, Strong and Emphasis, alignment, and Link, its link's
/// address; the second, which the arrow at the right hides, has lists and the link's Target.
/// </summary>
/// <remarks>
/// The pane only asks; the window makes each change to the page's text, and shows the panel again once the page has
/// been read. The controls are always there, as a toolbar's are; one that doesn't apply where the caret is, such as
/// Link outside a link, or all but Strong and Emphasis when the caret is in no text, is turned off.
/// </remarks>
public sealed class PropertiesPane : Border
{
    /// <summary>The tags Format offers, in the order it lists them, with the words for each.</summary>
    public static readonly IReadOnlyList<(string Tag, string Words)> Formats =
    [
        ("p", Words.Get(TextKeys.FormatParagraph)),
        ("h1", Words.Get(TextKeys.FormatHeading, 1)),
        ("h2", Words.Get(TextKeys.FormatHeading, 2)),
        ("h3", Words.Get(TextKeys.FormatHeading, 3)),
        ("h4", Words.Get(TextKeys.FormatHeading, 4)),
        ("h5", Words.Get(TextKeys.FormatHeading, 5)),
        ("h6", Words.Get(TextKeys.FormatHeading, 6)),
        ("pre", Words.Get(TextKeys.FormatPreformatted)),
    ];

    /// <summary>The targets Target offers besides none, as HTML names them.</summary>
    public static readonly IReadOnlyList<string> Targets = ["_blank", "_parent", "_self", "_top"];

    private readonly DockPanel fields;
    private readonly WrapPanel moreRow;
    private readonly Button moreButton;
    private readonly SymbolIcon moreIcon = new() { Symbol = Symbol.ChevronUp, FontSize = 14 };
    private readonly Dictionary<string, ToggleButton> alignButtons = [];
    private PageStructure? structure;
    private TextProperties? properties;
    private bool showsMore = true;
    // Set while the pane shows what's there, so the controls it fills in don't read as someone's choice.
    private bool showing;
    // The link last handed over, so a box that loses focus before the page is read again doesn't set it twice.
    private string? committedLink;

    public PropertiesPane()
    {
        FormatBox = new ComboBox { Classes = { "compact" }, Width = 150, ItemsSource = Formats.Select(format => format.Words).ToList() };
        FormatBox.SelectionChanged += (_, _) => ChooseFormat();

        StrongButton = Toggle(Symbol.TextBold, Words.Get(TextKeys.ItemStrong), () => Strong?.Invoke());
        EmphasisButton = Toggle(Symbol.TextItalic, Words.Get(TextKeys.ItemEmphasis), () => Emphasis?.Invoke());
        foreach (var (alignment, symbol, key) in new[]
                 {
                     ("left", Symbol.TextAlignLeft, TextKeys.PropertiesAlignLeft),
                     ("center", Symbol.TextAlignCenter, TextKeys.PropertiesAlignCenter),
                     ("right", Symbol.TextAlignRight, TextKeys.PropertiesAlignRight),
                     ("justify", Symbol.TextAlignJustify, TextKeys.PropertiesAlignJustify),
                 })
        {
            // The alignment that's on already is taken away.
            alignButtons[alignment] = Toggle(symbol, Words.Get(key),
                () => Align?.Invoke(properties?.Alignment == alignment ? null : alignment));
        }

        LinkBox = new TextBox { Classes = { "compact" }, Width = 170, Margin = new Thickness(0, 0, 0, 8) };
        ToolTip.SetTip(LinkBox, Words.Get(TextKeys.PropertiesLinkTip));
        LinkBox.KeyDown += OnLinkKey;
        LinkBox.LostFocus += (_, _) => CommitLink();

        BulletedButton = Toggle(Symbol.TextBulletList, Words.Get(TextKeys.PropertiesBulletedList), () => List?.Invoke("ul"));
        NumberedButton = Toggle(Symbol.TextNumberList, Words.Get(TextKeys.PropertiesNumberedList), () => List?.Invoke("ol"));

        TargetBox = new ComboBox { Classes = { "compact" }, Width = 170, Margin = new Thickness(0, 0, 0, 8) };
        TargetBox.SelectionChanged += (_, _) => ChooseTarget();

        moreButton = new Button { Classes = { "quiet", "iconOnly" }, Content = moreIcon, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        moreButton.Click += (_, _) => ShowsMore = !ShowsMore;

        // Link at the right of the first row and Target under it, their boxes lined up, since Target belongs to the link; what's
        // at the left wraps in its own column when the window is narrow.
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        Place(grid, Row(Field(Words.Get(TextKeys.PropertiesFormat), FormatBox), Group(StrongButton, EmphasisButton), Segments([.. alignButtons.Values])), 0, 0);
        Place(grid, Label(Words.Get(TextKeys.PropertiesLink)), 0, 1);
        Place(grid, LinkBox, 0, 2);
        var targetLabel = Label(Words.Get(TextKeys.PropertiesTarget));
        moreRow = Row(Group(BulletedButton, NumberedButton));
        moreRow.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
                targetLabel.IsVisible = TargetBox.IsVisible = moreRow.IsVisible;
        };
        Place(grid, moreRow, 1, 0);
        Place(grid, targetLabel, 1, 1);
        Place(grid, TargetBox, 1, 2);
        fields = new DockPanel { Margin = new Thickness(12, 6, 12, 0) };
        DockPanel.SetDock(moreButton, Dock.Right);
        fields.Children.Add(moreButton);
        fields.Children.Add(grid);

        Child = new ScrollViewer
        {
            Content = fields,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        ShowMore();
        Show(null, null, null);
    }

    /// <summary>Changes the Format block's tag to the one given; the window reports a refusal.</summary>
    public Action<string>? Rename { get; set; }

    /// <summary>Toggles Strong on the selection, as the Format menu does.</summary>
    public Action? Strong { get; set; }

    /// <summary>Toggles Emphasis on the selection, as the Format menu does.</summary>
    public Action? Emphasis { get; set; }

    /// <summary>Aligns the selection's blocks, or, given <see langword="null"/>, takes their alignment away.</summary>
    public Action<string?>? Align { get; set; }

    /// <summary>Makes the selection's blocks a list of the kind given, <c>ul</c> or <c>ol</c>, or takes it away.</summary>
    public Action<string>? List { get; set; }

    /// <summary>Sets the link's href, adding it when there's none; gives whether it was set, or refused and reported.</summary>
    public Func<PageElement, string, bool>? SetLink { get; set; }

    /// <summary>Sets the link's target, or, given <see langword="null"/>, takes it away.</summary>
    public Func<PageElement, string?, bool>? SetTarget { get; set; }

    /// <summary>The chosen element, or <see langword="null"/> when none is.</summary>
    public PageElement? Element { get; private set; }

    /// <summary>The link the selection is in, or <see langword="null"/>.</summary>
    public PageElement? Link { get; private set; }

    /// <summary>Whether the second row, with lists and Target, is shown.</summary>
    public bool ShowsMore
    {
        get => showsMore;
        set
        {
            showsMore = value;
            ShowMore();
        }
    }

    internal ComboBox FormatBox { get; }

    internal TextBox LinkBox { get; }

    internal ComboBox TargetBox { get; }

    internal ToggleButton StrongButton { get; }

    internal ToggleButton EmphasisButton { get; }

    internal ToggleButton BulletedButton { get; }

    internal ToggleButton NumberedButton { get; }

    internal Button MoreButton => moreButton;

    internal ToggleButton AlignButton(string alignment) => alignButtons[alignment];

    internal bool ShowsFormat => FormatBox.IsEnabled;

    internal bool ShowsLink => LinkBox.IsEnabled;

    /// <summary>Puts the keyboard in the Link box, with its text selected, when it's shown, as after Make Link.</summary>
    public void FocusLink()
    {
        if (!ShowsLink || !IsEffectivelyVisible)
            return;
        LinkBox.Focus();
        LinkBox.SelectAll();
    }

    /// <summary>
    /// Shows what the selection is in, as <paramref name="shown"/> describes it in <paramref name="read"/>, for the
    /// chosen <paramref name="element"/>. With nothing to describe, the controls that need it are turned off.
    /// </summary>
    public void Show(PageElement? element, PageStructure? read, TextProperties? shown)
    {
        var link = read is not null && shown?.Link is { } index && index < read.Elements.Count ? read.Elements[index] : null;
        var sameLink = Link is { } before && link is not null && before.Start == link.Start;
        Element = element;
        Link = link;
        structure = read;
        properties = shown;
        showing = true;
        try
        {
            var format = read is not null && shown?.Format is { } block && block < read.Elements.Count
                ? IndexOfFormat(read.Elements[block].Name) : -1;
            FormatBox.IsEnabled = format >= 0;
            FormatBox.SelectedIndex = format;

            // Strong and Emphasis work on the selection wherever it is, as the Format menu's do, which report a refusal.
            StrongButton.IsChecked = shown?.Strong == true;
            EmphasisButton.IsChecked = shown?.Emphasis == true;
            foreach (var (alignment, button) in alignButtons)
            {
                button.IsEnabled = shown?.CanAlign == true;
                button.IsChecked = shown?.Alignment == alignment;
            }

            BulletedButton.IsEnabled = shown?.CanList == true;
            BulletedButton.IsChecked = shown?.List == "ul";
            NumberedButton.IsEnabled = shown?.CanList == true;
            NumberedButton.IsChecked = shown?.List == "ol";

            LinkBox.IsEnabled = link is not null;
            var href = link?.Attribute("href") ?? "";
            committedLink = null;
            // What's being typed stays; a box that isn't being typed in shows what the page now says.
            if (!sameLink || !LinkBox.IsFocused || LinkBox.Text == href)
                LinkBox.Text = href;

            ShowTarget(link?.Attribute("target"));
            TargetBox.IsEnabled = link is not null;
        }
        finally
        {
            showing = false;
        }
    }

    // Target lists none, HTML's names, and a frame's name when the link has one.
    private void ShowTarget(string? target)
    {
        List<string> items = [Words.Get(TextKeys.PropertiesTargetNone), .. Targets];
        if (!string.IsNullOrEmpty(target) && !Targets.Contains(target))
            items.Add(target);
        if (TargetBox.ItemsSource is not List<string> listed || !listed.SequenceEqual(items))
            TargetBox.ItemsSource = items;
        TargetBox.SelectedIndex = string.IsNullOrEmpty(target) ? 0 : items.IndexOf(target);
    }

    private void ShowMore()
    {
        moreRow.IsVisible = showsMore;
        moreIcon.Symbol = showsMore ? Symbol.ChevronUp : Symbol.ChevronDown;
        var words = Words.Get(showsMore ? TextKeys.PropertiesLess : TextKeys.PropertiesMore);
        ToolTip.SetTip(moreButton, words);
        AutomationProperties.SetName(moreButton, words);
    }

    private static int IndexOfFormat(string tag)
    {
        for (var i = 0; i < Formats.Count; i++)
        {
            if (Formats[i].Tag == tag)
                return i;
        }

        return -1;
    }

    private void ChooseFormat()
    {
        var index = FormatBox.SelectedIndex;
        if (showing || structure is null || properties?.Format is not { } block || block >= structure.Elements.Count
            || index < 0 || index >= Formats.Count)
            return;
        var tag = Formats[index].Tag;
        if (tag != structure.Elements[block].Name)
            Rename?.Invoke(tag);
    }

    private void ChooseTarget()
    {
        if (showing || Link is not { } link || SetTarget is null || TargetBox.SelectedItem is not string chosen)
            return;
        var target = TargetBox.SelectedIndex == 0 ? null : chosen;
        if (target != link.Attribute("target"))
            SetTarget(link, target);
    }

    private void OnLinkKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                CommitLink();
                break;
            case Key.Escape:
                e.Handled = true;
                LinkBox.Text = committedLink ?? Link?.Attribute("href") ?? "";
                break;
        }
    }

    private void CommitLink()
    {
        if (Link is not { } link || SetLink is null)
            return;
        var value = LinkBox.Text ?? "";
        if (value == (committedLink ?? link.Attribute("href") ?? ""))
            return;
        if (SetLink(link, value))
            committedLink = value;
    }

    // A button that shows whether something's on, with its words as its tooltip and its name for screen readers.
    private static ToggleButton Toggle(Symbol symbol, string words, Action clicked)
    {
        ToggleButton button = new()
        {
            Classes = { "iconOnly" },
            Content = new SymbolIcon { Symbol = symbol, FontSize = 16 },
            Focusable = false,
        };
        ToolTip.SetTip(button, words);
        AutomationProperties.SetName(button, words);
        button.Click += (_, _) => clicked();
        return button;
    }

    private static void Place(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static WrapPanel Row(params Control[] children)
    {
        WrapPanel row = new();
        foreach (var child in children)
            row.Children.Add(child);
        return row;
    }

    private static StackPanel Group(params Control[] buttons)
    {
        StackPanel group = new() { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 0, 12, 8) };
        foreach (var button in buttons)
            group.Children.Add(button);
        return group;
    }

    // Buttons of which at most one is on, in a track of their own.
    private static Border Segments(params Control[] buttons)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
        row.Children.AddRange(buttons);
        return new Border { Classes = { "segments" }, Margin = new Thickness(0, 0, 12, 8), Child = row };
    }

    // A label and its control, side by side, so a row of fields stays one line high.
    private static StackPanel Field(string label, Control control) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 6,
        Margin = new Thickness(0, 0, 12, 8),
        Children = { new TextBlock { Classes = { "secondary" }, Text = label, VerticalAlignment = VerticalAlignment.Center }, control },
    };

    // A label in the column before Link's and Target's boxes, set against them.
    private static TextBlock Label(string label) => new()
    {
        Classes = { "secondary" },
        Text = label,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 6, 8),
    };
}
