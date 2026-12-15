using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Nuvo.Gui.Tabs;

namespace Nuvo.Gui.Tests;

/// <summary>What the controls draw once the theme and Nuvo's styles have both had their say.</summary>
public class ControlsTests
{
    [Fact]
    public void AChosenRowIsInTheAccent() => TestApp.Run(() =>
    {
        var list = new ListBox { Classes = { "rows" }, ItemsSource = (string[])["One", "Two"], SelectedIndex = 0 };
        var window = Show(list);
        var row = Assert.IsType<ListBoxItem>(list.ContainerFromIndex(0));
        var fill = row.GetVisualDescendants().OfType<ContentPresenter>().First();
        var words = row.GetVisualDescendants().OfType<TextBlock>().First();

        Assert.Equal(Role(window, "accent"), Color(fill.Background));
        Assert.Equal(Role(window, "accentFg"), Color(words.Foreground));
        Assert.Equal(Tokens.Row, fill.Bounds.Height);

        window.MouseMove(row.TranslatePoint(new Point(20, 10), window) ?? default);
        Assert.Equal(Role(window, "accentHover"), Color(fill.Background));
        window.Close();
    });

    [Fact]
    public void ABoxBeingTypedInShowsItsWholeRing() => TestApp.Run(() =>
    {
        var box = new TextBox();
        var window = Show(box);
        // Two pixels left of the box, halfway down: in the ring, past the gap.
        var corner = box.TranslatePoint(default, window) ?? default;
        var beside = new PixelPoint((int)corner.X - 2, (int)(corner.Y + (box.Bounds.Height / 2)));
        Assert.Equal(Role(window, "window"), Pixel(window, beside));

        box.Focus();
        Assert.Equal(Role(window, "accent"), Pixel(window, beside));
        window.Close();
    });

    [Fact]
    public void TheBottomTabsSitInTheMiddleOfTheirTrackAndRead() => TestApp.Run(() =>
    {
        var tab = new TabItem { Header = "One" };
        var tabs = new TabControl { Classes = { "bottomTabs" }, Items = { tab } };
        var window = Show(tabs);
        var track = tabs.GetVisualDescendants().OfType<Border>().First();
        var words = tab.GetVisualDescendants().OfType<TextBlock>().First();

        Assert.Equal(Middle(track, window), Middle(tab, window), 1.0);
        Assert.Equal(Middle(track, window), Middle(words, window), 1.0);

        window.MouseMove(words.TranslatePoint(new Point(2, 2), window) ?? default);
        Assert.Equal(Role(window, "text"), Color(words.Foreground));
        window.Close();
    });

    [Fact]
    public void TheDialogSuggestsSaving() => TestApp.Run(() =>
    {
        UnsavedDialog dialog = new("page.html");
        dialog.Show();
        dialog.UpdateLayout();
        var buttons = dialog.GetVisualDescendants().OfType<Button>().ToList();
        var save = Assert.Single(buttons, button => button.IsDefault);

        Assert.Same(buttons[^1], save);
        Assert.Equal(Role(dialog, "accent"), Fill(save));
        Assert.All(buttons.SkipLast(1), button => Assert.Equal(Role(dialog, "control"), Fill(button)));
        Assert.Equal(Role(dialog, "card"), Color(dialog.Background));
        Assert.All(buttons.SkipLast(1), button => Assert.Equal(Role(dialog, "borderStrong"),
            Color(button.GetVisualDescendants().OfType<ContentPresenter>().First().BorderBrush)));
        dialog.Close();
    });

    [Fact]
    public void AMissingPagesNameCanStillBeRead() => TestApp.Run(() =>
    {
        StartPage start = new();
        start.Show(["/a/gone.html"], new HashSet<string> { "/a/gone.html" }, showAtStartup: true);
        var window = Show(start);
        var item = Assert.Single(start.RecentButtons);

        Assert.Equal(1, item.Opacity);
        Assert.Equal(Tokens.Row, item.Bounds.Height);
        Assert.All(item.GetVisualDescendants().OfType<TextBlock>(), words => Assert.Equal(Role(window, "secondaryText"), Color(words.Foreground)));
        window.Close();
    });

    private static Color Fill(Button button) => Color(button.GetVisualDescendants().OfType<ContentPresenter>().First().Background);

    private static Window Show(Control control)
    {
        var window = new Window { Width = 400, Height = 300, Content = new StackPanel { Margin = new Thickness(20), Children = { control } } };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    // Read from the drawn frame: a ring that's set can still be cut off, or never drawn.
    private static Color Pixel(Window window, PixelPoint at)
    {
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using var pixels = new WriteableBitmap(new PixelSize(1, 1), frame.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
        var bytes = new byte[4];
        using (var buffer = pixels.Lock())
        {
            frame.CopyPixels(new PixelRect(at, new PixelSize(1, 1)), buffer.Address, buffer.RowBytes, buffer.RowBytes);
            Marshal.Copy(buffer.Address, bytes, 0, bytes.Length);
        }

        return frame.Format == PixelFormat.Rgba8888
            ? Avalonia.Media.Color.FromRgb(bytes[0], bytes[1], bytes[2])
            : Avalonia.Media.Color.FromRgb(bytes[2], bytes[1], bytes[0]);
    }

    private static double Middle(Visual visual, Visual window) =>
        (visual.TranslatePoint(new Point(0, visual.Bounds.Height / 2), window) ?? default).Y;

    private static Color Role(Window window, string name) =>
        window.TryFindResource(name, window.ActualThemeVariant, out var brush) ? Color(brush as IBrush) : default;

    private static Color Color(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
}
