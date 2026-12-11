using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace OmniPage.Gui;

/// <summary>
/// OmniPage's title bar, which is also its toolbar: Roundhouse's coloured bar, VentureOS's blue running into its teal,
/// laid out as VentureOS's own title bar is, with the window's buttons and the <see cref="Start"/> items at the left,
/// the window's title centred, and the <see cref="End"/> items at the right. Where the desktop allows
/// (<see cref="TitleBars.Merges()"/>), it's the window's title bar; otherwise it sits under the window manager's.
/// Adapted from VentureOS's Roundhouse (public domain), with Depot's title binding.
/// </summary>
/// <remarks>Put the items in it, then call <see cref="Attach"/> from the window. Its look is in TitleBarStyles.axaml.</remarks>
public sealed class WindowTitleBar : Border
{
    /// <summary>The bar's height, which is the title bar's where they merge.</summary>
    public const double BarHeight = 44;

    /// <summary>
    /// The shortest title bar macOS may give the bar once its buttons are centred (<see cref="MacTitleBar"/>); in a
    /// shorter one, the bar's items would be cramped, so the bar keeps <see cref="BarHeight"/>.
    /// </summary>
    public const double MinimumMacHeight = 34;

    /// <summary>
    /// The room macOS's close, minimize, and zoom buttons take at the bar's left end, with a gap after them. Avalonia
    /// doesn't report it on macOS (its <see cref="Window.WindowDecorationMargin"/> has only the title bar's height).
    /// </summary>
    public const double MacButtonsWidth = 70;

    private readonly TitleBarPanel content = new();
    private readonly StackPanel startItems = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel endItems = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock title = new() { Classes = { "barTitle" }, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private Window? host;
    private bool macButtonsCentred;

    public WindowTitleBar()
    {
        Height = BarHeight;
        // Roundhouse's blue into teal: exact colors, the same on light and dark, since the bar is the app's mark.
        Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#3584E4"), 0), new GradientStop(Color.Parse("#2190A4"), 1) },
        };

        // VentureOS's red close, orange minimize, and green zoom (its DesktopPalette.Light), drawn where OmniPage
        // draws the frame.
        CloseButton = WindowButton("CloseButton", Words.Get(TextKeys.WindowClose), Color.FromRgb(236, 95, 86));
        MinimizeButton = WindowButton("MinimizeButton", Words.Get(TextKeys.WindowMinimize), Color.FromRgb(245, 178, 50));
        MaximizeButton = WindowButton("MaximizeButton", Words.Get(TextKeys.WindowZoom), Color.FromRgb(98, 197, 85));
        CloseButton.Click += (_, _) => host?.Close();
        MinimizeButton.Click += (_, _) =>
        {
            if (host is not null)
                host.WindowState = WindowState.Minimized;
        };
        MaximizeButton.Click += (_, _) => ToggleMaximized();
        WindowButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            Children = { CloseButton, MinimizeButton, MaximizeButton },
        };

        // VentureOS's order: the window's buttons first, at the left end, then the start items.
        startItems.Children.Add(WindowButtons);
        content.Children.Add(startItems);
        content.Children.Add(title);
        content.Children.Add(endItems);
        Child = content;
        PlaceContent();
        DoubleTapped += OnDoubleTapped;
    }

    /// <summary>The items at the bar's left end, after the window's buttons.</summary>
    public Avalonia.Controls.Controls Start => startItems.Children;

    /// <summary>The items at the bar's right end.</summary>
    public Avalonia.Controls.Controls End => endItems.Children;

    /// <summary>The title shown in the bar: the window's own.</summary>
    public string? Title => title.Text;

    /// <summary>The window's buttons, close, minimize, and zoom, shown where OmniPage draws them (<see cref="DrawsWindowButtons"/>).</summary>
    public StackPanel WindowButtons { get; }

    public Button CloseButton { get; }

    public Button MinimizeButton { get; }

    public Button MaximizeButton { get; }

    /// <summary>Whether the bar is the window's title bar.</summary>
    public bool IsMerged { get; private set; }

    /// <summary>Whether OmniPage draws the window's buttons in the bar: where the bar is the title bar on Linux.</summary>
    public bool DrawsWindowButtons =>
        IsMerged && OperatingSystem.IsLinux() && host is { WindowState: not WindowState.FullScreen };

    /// <summary>
    /// Makes the bar <paramref name="window"/>'s title bar where <paramref name="merged"/> says it can be, with the
    /// window's buttons drawn in it on Linux and the system's own beside it on Windows and macOS; or leaves the window
    /// manager's title bar above it. Call it once, after the bar's items are in place, since only the controls in it
    /// then are kept from dragging the window.
    /// </summary>
    /// <exception cref="InvalidOperationException">The bar is already attached to a window.</exception>
    public void Attach(Window window, bool merged)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (host is not null)
            throw new InvalidOperationException("The title bar already belongs to a window.");

        host = window;
        IsMerged = merged;
        window.ExtendClientAreaToDecorationsHint = merged;
        window.ExtendClientAreaTitleBarHeightHint = merged ? Height : -1;
        title.Bind(TextBlock.TextProperty, window.GetObservable(Window.TitleProperty));

        // The bar drags the window; what's on it, buttons and toggles alike, takes clicks.
        WindowDecorationProperties.SetElementRole(this, merged ? WindowDecorationsElementRole.TitleBar : WindowDecorationsElementRole.None);
        foreach (var control in this.GetLogicalDescendants().OfType<TemplatedControl>())
            WindowDecorationProperties.SetElementRole(control, merged ? WindowDecorationsElementRole.User : WindowDecorationsElementRole.None);

        // On Linux, Avalonia draws the frame and OmniPage the buttons; the frame draws nothing else (FrameOnly in
        // TitleBarStyles.axaml). Windows and macOS keep their own buttons beside the bar.
        if (merged && OperatingSystem.IsLinux()
            && Application.Current?.TryFindResource("FrameOnly", out var theme) == true && theme is ControlTheme frameOnly)
            window.WindowDecorationsTheme = frameOnly;

        window.PropertyChanged += OnHostPropertyChanged;
        if (merged)
        {
            window.Opened += (_, _) =>
            {
                if (OperatingSystem.IsMacOS())
                    CentreMacButtons(window);
            };
        }
        ShowWindowButtons();
    }

    /// <summary>
    /// Where the bar's items must keep clear of the window buttons the system draws over it: on macOS, its buttons at
    /// the left, which Avalonia doesn't report, except in full screen, where they're hidden; elsewhere, what
    /// <paramref name="margin"/>, the window's decoration margin, says. None where the bar isn't the title bar, or where
    /// OmniPage draws the buttons itself.
    /// </summary>
    public static Thickness SystemButtonsInset(bool merged, bool drawsButtons, bool macOS, WindowState state, Thickness margin)
    {
        if (!merged || drawsButtons)
            return default;
        if (macOS)
            return state == WindowState.FullScreen ? default : new Thickness(MacButtonsWidth, 0, 0, 0);
        return new Thickness(margin.Left, 0, margin.Right, 0);
    }

    /// <summary>
    /// The bar's height in a macOS title bar <paramref name="systemHeight"/> tall, with its buttons centred: the title
    /// bar's own, so the buttons and the bar's items line up, unless that's too short or unknown.
    /// </summary>
    public static double MacHeight(double systemHeight) => systemHeight >= MinimumMacHeight ? systemHeight : BarHeight;

    [System.Runtime.Versioning.SupportedOSPlatform("macos")]
    private void CentreMacButtons(Window window)
    {
        if (macButtonsCentred || !MacTitleBar.CentreButtons(window))
            return;
        macButtonsCentred = true;
        // The title bar is now the toolbar's height; asking for the system's own makes the margin report it.
        window.ExtendClientAreaTitleBarHeightHint = -1;
        FollowMacTitleBar();
    }

    private void FollowMacTitleBar()
    {
        if (macButtonsCentred && host is not null)
            Height = MacHeight(host.WindowDecorationMargin.Top);
    }

    private static Button WindowButton(string name, string tip, Color color)
    {
        Button button = new() { Name = name, Content = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(color) } };
        button.Classes.Add("light");
        ToolTip.SetTip(button, tip);
        return button;
    }

    private void OnHostPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == Window.WindowDecorationMarginProperty)
        {
            FollowMacTitleBar();
            PlaceContent();
        }
        else if (change.Property == Window.WindowStateProperty || change.Property == Window.CanResizeProperty)
            ShowWindowButtons();
    }

    private void ShowWindowButtons()
    {
        WindowButtons.IsVisible = DrawsWindowButtons;

        // A window that can't be resized can't be zoomed either, as VentureOS has it.
        MaximizeButton.IsEnabled = host?.CanResize ?? true;
        ToolTip.SetTip(MaximizeButton, Words.Get(host?.WindowState == WindowState.Maximized ? TextKeys.WindowRestore : TextKeys.WindowZoom));
        PlaceContent();
    }

    /// <summary>Keeps the bar's items clear of any window buttons the system draws over it, as macOS's on the left.</summary>
    private void PlaceContent()
    {
        var system = host is null ? default
            : SystemButtonsInset(IsMerged, DrawsWindowButtons, OperatingSystem.IsMacOS(), host.WindowState, host.WindowDecorationMargin);
        content.Margin = new Thickness(10 + system.Left, 0, 10 + system.Right, 0);
    }

    private void ToggleMaximized()
    {
        if (host is { CanResize: true })
            host.WindowState = host.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Double-clicking the bar itself, not a control on it, maximizes or restores, as a title bar does.
        if (IsMerged && e.Source is Visual source && source.FindAncestorOfType<TemplatedControl>(includeSelf: true) is null)
            ToggleMaximized();
    }
}
