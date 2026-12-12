using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;

namespace Nuvo.Gui.Tests;

/// <summary><see cref="WindowTitleBar"/>: Nuvo's title bar, which is its toolbar.</summary>
public sealed class WindowTitleBarTests
{
    private static (Window Window, WindowTitleBar Bar, Button Item) Make()
    {
        WindowTitleBar bar = new();
        Button item = new() { Content = "Open…" };
        bar.Start.Add(item);
        Window window = new() { Title = "index.html — Nuvo", Content = bar };
        return (window, bar, item);
    }

    [Fact]
    public void UnderTheWindowManagersTitleBarItDrawsNoWindowButtons() => TestApp.Run(() =>
    {
        var (window, bar, item) = Make();

        bar.Attach(window, merged: false);

        Assert.False(bar.IsMerged);
        Assert.False(bar.WindowButtons.IsVisible);
        Assert.False(window.ExtendClientAreaToDecorationsHint);
        Assert.Equal(WindowDecorationsElementRole.None, WindowDecorationProperties.GetElementRole(item));
    });

    [Fact]
    public void AsTheTitleBarItDragsTheWindowAndItsItemsTakeClicks() => TestApp.Run(() =>
    {
        var (window, bar, item) = Make();

        bar.Attach(window, merged: true);

        Assert.True(window.ExtendClientAreaToDecorationsHint);
        Assert.Equal(WindowTitleBar.BarHeight, window.ExtendClientAreaTitleBarHeightHint);
        Assert.Equal(WindowDecorationsElementRole.TitleBar, WindowDecorationProperties.GetElementRole(bar));
        Assert.Equal(WindowDecorationsElementRole.User, WindowDecorationProperties.GetElementRole(item));
        Assert.Equal(WindowDecorationsElementRole.User, WindowDecorationProperties.GetElementRole(bar.CloseButton));
        // Nuvo draws the buttons only where the system doesn't: on Linux.
        Assert.Equal(OperatingSystem.IsLinux(), bar.WindowButtons.IsVisible);
    });

    [Fact]
    public void TheButtonsAreWindowsOrderedMinimizeMaximizeCloseAtTheRightEnd() => TestApp.Run(() =>
    {
        var (_, bar, item) = Make();

        Assert.Equal([bar.MinimizeButton, bar.MaximizeButton, bar.CloseButton], bar.WindowButtons.Children);
        Assert.Equal(Dock.Right, DockPanel.GetDock(bar.WindowButtons));
        // The start items are the bar's own; the buttons aren't among them.
        Assert.Equal([item], bar.Start);
    });

    [Fact]
    public void StartItemsSitAtTheLeftEndAndEndItemsAtTheRight() => TestApp.Run(() =>
    {
        var (window, bar, item) = Make();
        Button last = new() { Content = "Split" };
        bar.End.Add(last);
        window.Width = 800;
        window.Height = 200;
        window.Show();
        bar.Attach(window, merged: false);
        window.UpdateLayout();

        var itemLeft = item.TranslatePoint(default, bar)?.X;
        var lastRight = last.TranslatePoint(new Point(last.Bounds.Width, 0), bar)?.X;
        Assert.InRange(itemLeft ?? -1, 0, 20);
        Assert.InRange(lastRight ?? -1, bar.Bounds.Width - 20, bar.Bounds.Width);
    });

    [Fact]
    public void AWindowThatCantBeResizedDoesntOfferToGrow() => TestApp.Run(() =>
    {
        var (window, bar, _) = Make();
        bar.Attach(window, merged: true);

        window.CanResize = false;

        Assert.False(bar.MaximizeButton.IsEnabled);
    });

    [Fact]
    public void OnMacOSTheItemsKeepClearOfTheButtonsAvaloniaDoesntReport()
    {
        // Avalonia's margin on macOS has only the title bar's height.
        Thickness margin = new(0, 44, 0, 0);

        Assert.Equal(new Thickness(WindowTitleBar.MacButtonsWidth, 0, 0, 0),
            WindowTitleBar.SystemButtonsInset(merged: true, drawsButtons: false, macOS: true, WindowState.Normal, margin));
        // In full screen, macOS hides the buttons with the title bar.
        Assert.Equal(default, WindowTitleBar.SystemButtonsInset(merged: true, drawsButtons: false, macOS: true, WindowState.FullScreen, margin));
        // Under the system's own title bar, the buttons are there, not in the bar.
        Assert.Equal(default, WindowTitleBar.SystemButtonsInset(merged: false, drawsButtons: false, macOS: true, WindowState.Normal, margin));
    }

    [Fact]
    public void ElsewhereTheItemsKeepClearOfWhatTheMarginReports()
    {
        Thickness margin = new(0, 32, 138, 0);

        Assert.Equal(new Thickness(0, 0, 138, 0),
            WindowTitleBar.SystemButtonsInset(merged: true, drawsButtons: false, macOS: false, WindowState.Normal, margin));
        // Where Nuvo draws the buttons, they're in the bar's own layout.
        Assert.Equal(default, WindowTitleBar.SystemButtonsInset(merged: true, drawsButtons: true, macOS: false, WindowState.Normal, margin));
    }

    [Fact]
    public void OnMacOSTheBarTakesTheTitleBarsHeightUnlessItsTooShort()
    {
        Assert.Equal(38, WindowTitleBar.MacHeight(38));
        Assert.Equal(52, WindowTitleBar.MacHeight(52));
        // A standard title bar, or none known, would cramp the bar's items.
        Assert.Equal(WindowTitleBar.BarHeight, WindowTitleBar.MacHeight(28));
        Assert.Equal(WindowTitleBar.BarHeight, WindowTitleBar.MacHeight(-1));
    }

    [Fact]
    public void ABarBelongsToOneWindow() => TestApp.Run(() =>
    {
        var (window, bar, _) = Make();
        bar.Attach(window, merged: true);

        Assert.Throws<InvalidOperationException>(() => bar.Attach(new Window(), merged: true));
    });
}
