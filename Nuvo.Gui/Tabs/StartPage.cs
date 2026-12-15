using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FluentIcons.Avalonia;
using FluentIcons.Common;

namespace Nuvo.Gui.Tabs;

/// <summary>
/// The start page, shown in the Start tab: a card with Nuvo's mark and version over two columns,
/// the recent pages to open and what to begin, and "Don't show again" along the bottom. It only asks; the window opens
/// and makes pages through <see cref="OpenRecent"/>, <see cref="OpenOther"/>, and <see cref="NewBlank"/>. A recent page
/// comes off the list through its right-click menu, or Delete while it has the keyboard.
/// </summary>
public sealed class StartPage : Border
{
    private readonly StackPanel recentList = new() { Spacing = 1 };
    private readonly CheckBox dontShow;
    // Set while the box is ticked to match the settings, so that isn't taken for a click.
    private bool showing;
    // Where the keyboard goes once the list is shown again, after Delete took the recent page that had it.
    private int? focusAt;

    public StartPage()
    {
        Classes.Add("startArea");
        OpenButton = Item(Symbol.FolderOpen, Words.Get(TextKeys.StartOpen), null);
        OpenButton.Click += (_, _) => OpenOther?.Invoke();
        BlankButton = Item(Symbol.Document, Words.Get(TextKeys.StartBlank), null);
        BlankButton.Click += (_, _) => NewBlank?.Invoke();
        dontShow = new CheckBox { Content = Words.Get(TextKeys.StartDontShow), FontSize = 12 };
        dontShow.IsCheckedChanged += (_, _) =>
        {
            if (!showing)
                ShowAtStartupChanged?.Invoke(dontShow.IsChecked != true);
        };

        Grid columns = new() { ColumnDefinitions = new ColumnDefinitions("*,24,*"), Margin = new Thickness(16, 14, 16, 16) };
        StackPanel recent = new() { Children = { Heading(TextKeys.StartRecent), recentList, OpenButton } };
        StackPanel create = new() { Children = { Heading(TextKeys.StartCreate), BlankButton } };
        Grid.SetColumn(create, 2);
        columns.Children.Add(recent);
        columns.Children.Add(create);

        Border footer = new() { Classes = { "startFooter" }, Child = dontShow };
        DockPanel.SetDock(footer, Dock.Bottom);
        var header = Header();
        DockPanel.SetDock(header, Dock.Top);

        Child = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new Border
            {
                Classes = { "startCard" },
                Child = new DockPanel { Children = { header, footer, columns } },
            },
        };
    }

    /// <summary>Opens a recent page, as a click on it asks.</summary>
    internal Action<string>? OpenRecent { get; set; }

    /// <summary>Takes a recent page off the list.</summary>
    internal Action<string>? ForgetRecent { get; set; }

    /// <summary>Takes every recent page off the list.</summary>
    internal Action? ClearRecent { get; set; }

    /// <summary>Asks which page to open, as Open… does.</summary>
    internal Action? OpenOther { get; set; }

    /// <summary>Starts a blank page.</summary>
    internal Action? NewBlank { get; set; }

    /// <summary>Says whether the start page should show when Nuvo starts, as "Don't show again" is cleared or ticked.</summary>
    internal Action<bool>? ShowAtStartupChanged { get; set; }

    /// <summary>The recent pages' buttons, newest first.</summary>
    internal IReadOnlyList<Button> RecentButtons => [.. recentList.Children.OfType<Button>()];

    /// <summary>Open…</summary>
    internal Button OpenButton { get; }

    /// <summary>Blank page.</summary>
    internal Button BlankButton { get; }

    /// <summary>Don't show again.</summary>
    internal CheckBox DontShowBox => dontShow;

    /// <summary>
    /// Nuvo's version, as GitInfo stamps it, without the commit it was built from: "0.1.203". Empty if the build has
    /// none.
    /// </summary>
    public static string Version { get; } =
        typeof(StartPage).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion is { } stamped
            ? stamped.Split('+')[0]
            : "";

    /// <summary>
    /// Shows the recent pages, newest first, each named by its file with its path as a tooltip; those in
    /// <paramref name="missing"/> dimmed, since they're gone. <paramref name="showAtStartup"/> clears or ticks
    /// "Don't show again".
    /// </summary>
    internal void Show(IReadOnlyList<string> recent, IReadOnlySet<string> missing, bool showAtStartup)
    {
        ArgumentNullException.ThrowIfNull(recent);
        ArgumentNullException.ThrowIfNull(missing);
        recentList.Children.Clear();
        for (var index = 0; index < recent.Count; index++)
        {
            var path = recent[index];
            var at = index;
            var name = Path.GetFileName(path);
            var gone = missing.Contains(path);
            var item = Item(Symbol.Document, string.IsNullOrEmpty(name) ? path : name,
                gone ? Words.Get(TextKeys.PageMissing, path) : path);
            item.Classes.Set("missing", gone);
            // Dimmed is only a look; a reader is told in words.
            if (gone)
                AutomationProperties.SetName(item, Words.Get(TextKeys.PageMissing, path));
            item.Click += (_, _) => OpenRecent?.Invoke(path);
            item.ContextMenu = RecentMenu(path);
            item.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Delete or Key.Back) || e.KeyModifiers != KeyModifiers.None)
                    return;
                e.Handled = true;
                focusAt = at;
                ForgetRecent?.Invoke(path);
            };
            recentList.Children.Add(item);
        }

        if (focusAt is { } wanted)
        {
            focusAt = null;
            if (recent.Count > 0)
                recentList.Children[Math.Min(wanted, recent.Count - 1)].Focus(NavigationMethod.Directional);
            else
                OpenButton.Focus(NavigationMethod.Directional);
        }

        if (recent.Count == 0)
        {
            recentList.Children.Add(new TextBlock
            {
                Classes = { "secondary" },
                Text = Words.Get(TextKeys.StartNone),
                FontSize = 12,
                Margin = new Thickness(6, 4),
            });
        }

        showing = true;
        try
        {
            dontShow.IsChecked = !showAtStartup;
        }
        finally
        {
            showing = false;
        }
    }

    private ContextMenu RecentMenu(string path)
    {
        MenuItem remove = new() { Header = Words.Get(TextKeys.StartRemove) };
        remove.Click += (_, _) => ForgetRecent?.Invoke(path);
        MenuItem clear = new() { Header = Words.Get(TextKeys.ItemClearRecent) };
        clear.Click += (_, _) => ClearRecent?.Invoke();
        return new ContextMenu { ItemsSource = new[] { remove, clear } };
    }

    /// <summary>
    /// Nuvo's mark behind the heading: blue into teal, from Passenger IDE (https://github.com/Zaneris/passenger, no
    /// relation) by way of Roundhouse. Exact colors, the same in light and dark.
    /// </summary>
    private static LinearGradientBrush MarkBrush() => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#3584E4"), 0), new GradientStop(Color.Parse("#2190A4"), 1) },
    };

    private static Border Header()
    {
        // A placeholder mark until Nuvo has a logo of its own.
        Border mark = new()
        {
            Classes = { "startMark" },
            Child = new TextBlock
            {
                Text = "N",
                FontSize = 18,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        StackPanel words = new()
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = Words.Get(TextKeys.AppName), FontSize = 17, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
                new TextBlock
                {
                    Text = Words.Get(TextKeys.StartVersion, Version),
                    FontSize = 11,
                    Foreground = Brushes.White,
                    Opacity = 0.85,
                    IsVisible = Version.Length > 0,
                },
            },
        };
        return new Border
        {
            Background = MarkBrush(),
            Padding = new Thickness(16, 14),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { mark, words } },
        };
    }

    private static Border Heading(string key) => new()
    {
        Classes = { "startHeading" },
        Child = new TextBlock { Text = Words.Get(key), FontWeight = FontWeight.SemiBold, FontSize = 12 },
    };

    private static Button Item(Symbol icon, string name, string? tip)
    {
        Button item = new()
        {
            Classes = { "startItem" },
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new SymbolIcon { Symbol = icon, FontSize = 14, Classes = { "startIcon" } },
                    new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
                },
            },
        };
        if (tip is not null)
            ToolTip.SetTip(item, tip);
        AutomationProperties.SetName(item, name);
        return item;
    }
}
