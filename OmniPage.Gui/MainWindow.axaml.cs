using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using OmniPage.Gui.Menus;

namespace OmniPage.Gui;

/// <summary>
/// OmniPage's window: Roundhouse's blue bar as the toolbar, the page in Design, Code, or Split view, and a status bar.
/// It's the glue; what doesn't need a window belongs in OmniPage.Core.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly NativeMenu nativeMenu = new();
    private readonly Dictionary<PageView, ToggleButton> viewToggles;
    private PageView view = PageView.Design;

    public MainWindow()
    {
        InitializeComponent();
        viewToggles = new()
        {
            [PageView.Design] = DesignToggle,
            [PageView.Code] = CodeToggle,
            [PageView.Split] = SplitToggle,
        };

        TitleBar.Attach(this, TitleBars.Merges());

        Menus = BuildMenus();
        NativeMenu.SetMenu(this, nativeMenu);
        foreach (var (key, run) in (ReadOnlySpan<(Key, Action)>)[(Key.W, Close), (Key.Q, Close)])
        {
            // Bound to the window, so they act only when the focused control hasn't already.
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, KeyModifiers.Control), Command = AppMenu.Command(run) });
        }

        MenuButton.Click += (_, _) =>
        {
            var flyout = AppMenu.Flyout(Menus);
            flyout.Placement = PlacementMode.BottomEdgeAlignedLeft;
            flyout.ShowAt(MenuButton);
        };
        foreach (var (shown, toggle) in viewToggles)
            toggle.Click += (_, _) => View = shown;

        ShowView();
    }

    /// <summary>The menus, as the global menu bar and the ☰ button show them.</summary>
    public IReadOnlyList<AppMenuGroup> Menus { get; }

    /// <summary>What the status bar says.</summary>
    public string? StatusText => Status.Text;

    /// <summary>Whether the status bar is reporting a problem.</summary>
    public bool StatusIsProblem => Status.Classes.Contains("problem");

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

    /// <summary>Reports an exception nothing handled, so the window carries on and says what happened.</summary>
    public void ShowUnexpected(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ShowStatus(Words.Get(TextKeys.StatusUnexpected, exception.Message), isProblem: true);
    }

    private void ShowView()
    {
        var showsCode = view is PageView.Code or PageView.Split;
        var showsDesign = view is PageView.Design or PageView.Split;
        CodePane.IsVisible = showsCode;
        DesignPane.IsVisible = showsDesign;
        PaneSplitter.IsVisible = view == PageView.Split;
        // A hidden pane gives its row up, so the other fills the window.
        Panes.RowDefinitions[0].Height = showsCode ? GridLength.Star : new GridLength(0);
        Panes.RowDefinitions[1].Height = view == PageView.Split ? new GridLength(4) : new GridLength(0);
        Panes.RowDefinitions[2].Height = showsDesign ? GridLength.Star : new GridLength(0);

        // A toggle clicked while on would turn itself off; the view in use always shows as on.
        foreach (var (shown, toggle) in viewToggles)
            toggle.IsChecked = shown == view;
        RefreshMenus();
    }

    private List<AppMenuGroup> BuildMenus()
    {
        KeyGesture Ctrl(Key key) => new(key, KeyModifiers.Control);
        MenuCommand ViewItem(PageView shown, string key) => new(Words.Get(key), () => View = shown, IsChecked: () => View == shown);

        return
        [
            new(Words.Get(TextKeys.MenuFile),
            [
                new MenuCommand(Words.Get(TextKeys.ItemCloseWindow), Close, Ctrl(Key.W)),
                new MenuCommand(Words.Get(TextKeys.ItemQuit), Close, Ctrl(Key.Q)),
            ]),
            new(Words.Get(TextKeys.MenuView),
            [
                ViewItem(PageView.Design, TextKeys.ViewDesign),
                ViewItem(PageView.Code, TextKeys.ViewCode),
                ViewItem(PageView.Split, TextKeys.ViewSplit),
            ]),
        ];
    }

    // The global menu bar holds a copy of the menus, so it's filled again whenever what's enabled or checked changes.
    // Menus is null only while the constructor builds it.
    private void RefreshMenus()
    {
        if (Menus is not null)
            AppMenu.Fill(nativeMenu, Menus);
    }

    private void ShowStatus(string message, bool isProblem)
    {
        Status.Text = message;
        Status.Classes.Set("problem", isProblem);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // Where the desktop shows the menus in its own menu bar, ☰ would only repeat them. MenuButton is null while
        // InitializeComponent loads the window.
        if (change.Property == NativeMenu.IsNativeMenuExportedProperty && MenuButton is not null)
            MenuButton.IsVisible = !NativeMenu.GetIsNativeMenuExported(this);
    }
}
