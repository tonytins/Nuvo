using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Nuvo.Gui;

/// <summary>
/// Has the theme's controls draw with Nuvo's color roles. The theme looks each of its colors up by a key of its own;
/// this is the one table of which role each key gets, for both looks.
/// </summary>
internal static class ThemeRoles
{
    // No color at all, such as a button's edge or a toggle at rest.
    private const string None = "";

    private static readonly (string Key, string Role)[] Roles =
    [
        // What's in the accent.
        ("AccentFillColorDefaultBrush", "accent"),
        ("AccentFillColorSecondaryBrush", "accentHover"),
        ("AccentFillColorTertiaryBrush", "accentActive"),
        ("TextOnAccentFillColorPrimaryBrush", "accentFg"),
        ("AccentTextFillColorPrimaryBrush", "accentText"),
        .. States("AccentButtonBackground", "accent", "accentHover", "accentActive", "controlDisabled"),
        .. States("AccentButtonForeground", "accentFg", "accentFg", "accentFg", "disabledText"),
        .. States("AccentButtonBorderBrush", None, None, None, None),

        .. States("ButtonBackground", "control", "controlHover", "controlActive", "controlDisabled"),
        .. States("ButtonForeground", "text", "text", "text", "disabledText"),
        .. States("ButtonBorderBrush", None, None, None, None),

        .. States("ToggleButtonBackground", None, "rowHover", "controlActive", None),
        .. States("ToggleButtonForeground", "text", "text", "text", "disabledText"),
        .. States("ToggleButtonBorderBrush", None, None, None, None),
        .. States("ToggleButtonBackgroundChecked", "accentTint", "accentTint", "controlActive", "controlDisabled"),
        .. States("ToggleButtonForegroundChecked", "accentText", "accentText", "text", "disabledText"),
        .. States("ToggleButtonBorderBrushChecked", None, None, None, None),

        ("TextControlBackground", "view"),
        ("TextControlBackgroundPointerOver", "view"),
        ("TextControlBackgroundFocused", "view"),
        ("TextControlBackgroundDisabled", "controlDisabled"),
        ("TextControlBorderBrush", "border"),
        ("TextControlBorderBrushPointerOver", "borderStrong"),
        ("TextControlBorderBrushFocused", "accent"),
        ("TextControlBorderBrushDisabled", "border"),
        ("TextControlForeground", "text"),
        ("TextControlForegroundPointerOver", "text"),
        ("TextControlForegroundFocused", "text"),
        ("TextControlForegroundDisabled", "disabledText"),
        ("TextControlPlaceholderForeground", "secondaryText"),
        ("TextControlPlaceholderForegroundPointerOver", "secondaryText"),
        ("TextControlPlaceholderForegroundFocused", "secondaryText"),
        ("TextControlPlaceholderForegroundDisabled", "disabledText"),

        // A box to choose from looks like a button, and what it opens like a menu.
        .. States("ComboBoxBackground", "control", "controlHover", "controlActive", "controlDisabled"),
        .. States("ComboBoxBorderBrush", None, None, None, None),
        ("ComboBoxForeground", "text"),
        ("ComboBoxForegroundDisabled", "disabledText"),
        ("ComboBoxDropDownGlyphForeground", "secondaryText"),
        ("ComboBoxDropDownGlyphForegroundDisabled", "disabledText"),
        ("ComboBoxDropDownBackground", "card"),
        ("ComboBoxDropDownBorderBrush", "border"),
        .. States("ComboBoxItemBackground", None, "rowHover", "controlActive", None),
        .. States("ComboBoxItemBackgroundSelected", "rowHover", "rowHover", "controlActive", None),
        .. States("ComboBoxItemForeground", "text", "text", "text", "disabledText"),
        .. States("ComboBoxItemForegroundSelected", "text", "text", "text", "disabledText"),
        ("ComboBoxItemPillFill", "accent"),

        .. States("CheckBoxCheckBackgroundFillUnchecked", "view", "view", "controlActive", "controlDisabled"),
        .. States("CheckBoxCheckBackgroundStrokeUnchecked", "borderStrong", "accent", "accent", "border"),
        .. States("CheckBoxCheckBackgroundFillChecked", "accent", "accentHover", "accentActive", "controlDisabled"),
        .. States("CheckBoxCheckBackgroundStrokeChecked", "accent", "accentHover", "accentActive", "border"),
        .. States("CheckBoxCheckGlyphForegroundChecked", "accentFg", "accentFg", "accentFg", "disabledText"),
        .. States("CheckBoxForegroundUnchecked", "text", "text", "text", "disabledText"),
        .. States("CheckBoxForegroundChecked", "text", "text", "text", "disabledText"),

        ("ListBoxItemBackgroundPointerOver", "rowHover"),
        ("ListBoxItemBackgroundPressed", "controlActive"),

        ("MenuFlyoutPresenterBackground", "card"),
        ("MenuFlyoutPresenterBorderBrush", "border"),
        .. States("MenuFlyoutItemBackground", None, "rowHover", "controlActive", None),
        .. States("MenuFlyoutItemForeground", "text", "text", "text", "disabledText"),
        .. States("MenuFlyoutItemKeyboardAcceleratorTextForeground", "secondaryText", "secondaryText", "secondaryText", "disabledText"),
        .. States("MenuFlyoutSubItemChevronForeground", "secondaryText", "secondaryText", "secondaryText", "disabledText"),

        ("ToolTipBackground", "card"),
        ("ToolTipBorderBrush", "border"),
        ("ToolTipForeground", "text"),

        ("ScrollBarThumbBackground", "borderStrong"),
        ("ScrollBarThumbFillPointerOver", "secondaryText"),
        ("ScrollBarThumbFillPressed", "secondaryText"),
        ("ScrollBarTrackFill", None),
        ("ScrollBarTrackFillPointerOver", None),
        ("ScrollBarTrackStroke", None),
        ("ScrollBarTrackStrokePointerOver", None),

        // The ring around what has the keyboard, and the gap inside it.
        ("SystemControlFocusVisualPrimaryBrush", "accent"),
        ("SystemControlFocusVisualSecondaryBrush", "window"),
    ];

    /// <summary>The keys Nuvo gives a role, and the role, or an empty string for no color.</summary>
    internal static IReadOnlyList<(string Key, string Role)> Table => Roles;

    /// <summary>
    /// Gives the theme's keys their roles, and its sizes <see cref="Tokens"/>, in <paramref name="resources"/>, which
    /// the app's controls look in before the theme's own.
    /// </summary>
    /// <exception cref="InvalidOperationException">A look has no role by a name in the table.</exception>
    public static void Apply(ResourceDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        foreach (var variant in (ThemeVariant[])[ThemeVariant.Light, ThemeVariant.Dark])
        {
            if (!resources.ThemeDictionaries.TryGetValue(variant, out var provider) || provider is not ResourceDictionary look)
                throw new InvalidOperationException($"App.axaml has no {variant} look.");
            foreach (var (key, role) in Roles)
            {
                look[key] = role.Length == 0 ? Brushes.Transparent
                    : look.TryGetValue(role, out var brush) && brush is not null ? brush
                    : throw new InvalidOperationException($"App.axaml's {variant} look has no role named {role}.");
            }
        }

        resources["ContentControlThemeFontFamily"] = Tokens.Font;
        resources["ControlContentThemeFontSize"] = Tokens.Body;
        resources["ToolTipContentThemeFontSize"] = Tokens.Caption;
        resources["ControlCornerRadius"] = Tokens.RadiusControl;
        resources["OverlayCornerRadius"] = Tokens.RadiusCard;
        resources["ButtonPadding"] = new Thickness(11, 0);
        resources["TextControlThemePadding"] = new Thickness(7, 0);
        resources["TextControlThemeBorderThicknessFocused"] = new Thickness(1);
        resources["ComboBoxPadding"] = new Thickness(11, 0, 0, 0);
        resources["ToolTipBorderPadding"] = new Thickness(6, 4);
        resources["MenuFlyoutPresenterThemePadding"] = new Thickness(4);
        resources["MenuFlyoutItemMargin"] = new Thickness(0);
        resources["MenuFlyoutItemThemePadding"] = new Thickness(8, 0);
        resources["SystemControlFocusVisualPrimaryThickness"] = new Thickness(2);
        resources["SystemControlFocusVisualSecondaryThickness"] = new Thickness(1);
    }

    private static IEnumerable<(string Key, string Role)> States(string key, string rest, string over, string pressed, string disabled) =>
    [
        (key, rest),
        (key + "PointerOver", over),
        (key + "Pressed", pressed),
        (key + "Disabled", disabled),
    ];
}
