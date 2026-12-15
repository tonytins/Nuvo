using Avalonia;
using Avalonia.Media;

namespace Nuvo.Gui;

/// <summary>
/// The Hudson Design Language's fixed sizes, named once so XAML and code ask for the same ones. The colors are roles,
/// in App.axaml, since those change with the look; these don't. macOS's type is a step smaller than the other
/// platforms', as its own controls' is.
/// </summary>
public static class Tokens
{
    /// <summary>The start page's heading.</summary>
    public static double Hero { get; } = OperatingSystem.IsMacOS() ? 28 : 30;

    /// <summary>A dialog's heading.</summary>
    public static double Title { get; } = OperatingSystem.IsMacOS() ? 20 : 22;

    /// <summary>Content, labels, controls, lists, and pane headers.</summary>
    public static double Body { get; } = OperatingSystem.IsMacOS() ? 13 : 14;

    /// <summary>Details, such as the status bar's.</summary>
    public static double Caption { get; } = OperatingSystem.IsMacOS() ? 11 : 12;

    /// <summary>Code and the log.</summary>
    public static double Mono { get; } = OperatingSystem.IsMacOS() ? 12 : 13;

    /// <summary>
    /// The platform's own font. Linux has no one font, so it's GNOME's where that's installed, then the Inter Nuvo
    /// carries, which GNOME's is drawn from.
    /// </summary>
    public static FontFamily Font { get; } = new(
        OperatingSystem.IsMacOS() ? "$Default"
        : OperatingSystem.IsWindows() ? "Segoe UI Variable Text, $Default"
        : "Adwaita Sans, fonts:Inter#Inter, $Default");

    /// <summary>Entries and tags.</summary>
    public static CornerRadius RadiusSmall { get; } = new(4);

    /// <summary>Buttons, tabs, menu items, and cards.</summary>
    public static CornerRadius RadiusControl { get; } = new(6);

    /// <summary>What floats, such as menus, and the track tabs sit in.</summary>
    public static CornerRadius RadiusCard { get; } = new(10);

    /// <summary>Rows and grouped controls: more than half of any control's height, so the ends are round.</summary>
    public static CornerRadius RadiusPill { get; } = new(999);

    /// <summary>The track that holds the tabs, which are <see cref="ControlCompact"/> tall.</summary>
    public const double TabTrack = 36;

    /// <summary>The room the track takes at the top of what it floats on, with a gap above and below it.</summary>
    public const double TabInset = 52;

    /// <summary>A panel group's title row.</summary>
    public const double PaneHeader = 36;

    /// <summary>A row in a list, or a menu's item.</summary>
    public const double Row = 34;

    /// <summary>The status bar, and a control where there's room.</summary>
    public const double Control = 32;

    /// <summary>A control where there's less room, a tab, and a button on the bar.</summary>
    public const double ControlCompact = 28;

    /// <summary>The least height anything to click has, even where it looks smaller.</summary>
    public const double HitMinimum = 24;
}
