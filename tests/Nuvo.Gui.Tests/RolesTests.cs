using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nuvo.Core.Rendering;

namespace Nuvo.Gui.Tests;

/// <summary>The color roles: each pair words are drawn in reads, in both looks, and the theme's controls use them.</summary>
public class RolesTests
{
    private static readonly string[] Surfaces = ["window", "view", "card"];

    // Words, what they're drawn on, and a see-through fill between the two, if there's one. White on the accent at
    // rest isn't here: it's 4.2 to 1, which Hudson accepts for words of body size and up.
    private static IEnumerable<(string Words, string On, string? Fill)> Pairs()
    {
        foreach (var surface in Surfaces)
        {
            foreach (var words in (string[])["text", "secondaryText", "errorText", "accentText"])
                yield return (words, surface, null);
            yield return ("accentText", surface, "accentTint");
        }

        foreach (var fill in (string[])["control", "rowHover"])
        {
            foreach (var words in (string[])["text", "secondaryText", "errorText", "accentText"])
                yield return (words, fill, null);
        }

        yield return ("text", "controlHover", null);
        yield return ("text", "controlActive", null);
        yield return ("secondaryText", "canvasBackground", null);
        yield return ("errorText", "canvasBackground", null);
        yield return ("accentFg", "accentHover", null);
        yield return ("accentFg", "accentActive", null);
        yield return ("barFg", "barBg", null);
        yield return ("barFg", "barBg", "barHover");
        yield return ("barFg", "barBg", "barActive");
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void WordsReadOnWhatTheyAreDrawnOn(string look) => TestApp.Run(() =>
    {
        var variant = Look(look);
        List<string> low = [];
        foreach (var (words, on, fill) in Pairs())
        {
            var behind = Role(on, variant);
            if (fill is not null)
                behind = Over(Role(fill, variant), behind);
            var ratio = DesignChecks.Contrast(Channels(Role(words, variant)), Channels(behind));
            if (ratio < DesignChecks.TextContrast)
                low.Add($"{words} on {on} {fill}: {ratio:0.00}");
        }

        Assert.Empty(low);
    });

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void TheThemesControlsDrawTheirAccentWithTheRoles(string look) => TestApp.Run(() =>
    {
        var variant = Look(look);
        Assert.Equal(Role("accent", variant), Role("AccentFillColorDefaultBrush", variant));
        Assert.Equal(Role("accentHover", variant), Role("AccentFillColorSecondaryBrush", variant));
        Assert.Equal(Role("accentActive", variant), Role("AccentFillColorTertiaryBrush", variant));
        Assert.Equal(Role("accentFg", variant), Role("TextOnAccentFillColorPrimaryBrush", variant));
        Assert.Equal(Role("accentText", variant), Role("AccentTextFillColorPrimaryBrush", variant));
    });

    [Fact]
    public void AWindowUsesThePlatformsFontAndBodySize() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.Show();
        Assert.Equal(Tokens.Font, window.FontFamily);
        Assert.Equal(Tokens.Body, window.FontSize);
    });

    [Fact]
    public void TheTabStripAndStartPageAreDrawnAsContent() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.Show();
        var view = Role("view", window.ActualThemeVariant);
        Assert.Equal(view, Assert.IsAssignableFrom<ISolidColorBrush>(window.PageTabs.Background).Color);
        Assert.Equal(view, Assert.IsAssignableFrom<ISolidColorBrush>(window.StartView.Background).Color);
    });

    [Fact]
    public void TheBarIsNeutralAndOnlyTheStartPageWearsTheGradient() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.Show();
        Assert.Equal(Role("barBg", window.ActualThemeVariant), Assert.IsAssignableFrom<ISolidColorBrush>(window.TitleBar.Background).Color);
        Assert.Contains(window.StartView.GetLogicalDescendants().OfType<Border>(), part => part.Background is LinearGradientBrush);
    });

    [Fact]
    public void OnlyTheTabShownOffersItsCloseButtonUntilAnotherIsPointedAt() => TestApp.Run(async () =>
    {
        MainWindow window = new();
        window.Show();
        var first = window.ActiveTab;
        await window.NewPageAsync();
        Dispatcher.UIThread.RunJobs();
        var hidden = window.PageTabs.CloseButtonFor(first);
        var shown = window.PageTabs.CloseButtonFor(window.ActiveTab);

        Assert.NotNull(hidden);
        Assert.NotNull(shown);
        Assert.NotSame(hidden, shown);
        Assert.Equal((0, false), (hidden.Opacity, hidden.IsHitTestVisible));
        Assert.Equal((1, true), (shown.Opacity, shown.IsHitTestVisible));
        // It keeps its room, so a tab doesn't change width under the pointer.
        Assert.Equal(shown.Bounds.Width, hidden.Bounds.Width);
        Assert.True(hidden.Bounds.Width >= Tokens.HitMinimum);
    });

    private static ThemeVariant Look(string name) => name == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

    private static Color Role(string key, ThemeVariant look)
    {
        Assert.True(Application.Current!.TryGetResource(key, look, out var found), $"No role named {key}.");
        return Assert.IsAssignableFrom<ISolidColorBrush>(found).Color;
    }

    private static (byte Red, byte Green, byte Blue) Channels(Color color) => (color.R, color.G, color.B);

    private static Color Over(Color fill, Color behind)
    {
        var share = fill.A / 255.0;
        byte Mix(byte top, byte bottom) => (byte)Math.Round((top * share) + (bottom * (1 - share)));
        return Color.FromRgb(Mix(fill.R, behind.R), Mix(fill.G, behind.G), Mix(fill.B, behind.B));
    }
}
