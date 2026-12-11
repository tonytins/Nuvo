using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FluentIcons.Common;
using OmniPage.Gui.Menus;

namespace OmniPage.Gui.Tests;

/// <summary>The bottom panel under the page, shown in Design and Split views, after Dreamweaver's Properties.</summary>
public sealed class BottomTests
{
    private static RowDefinitions Rows(MainWindow window) => window.PageColumn.RowDefinitions;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static MenuCommand Item(MainWindow window) =>
        AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuView), Words.Get(TextKeys.ItemProperties))
        ?? throw new InvalidOperationException("The View menu has no Properties.");

    [Theory]
    [InlineData(PageView.Design, true)]
    [InlineData(PageView.Split, true)]
    [InlineData(PageView.Code, false)]
    public void ItGoesWithTheDesign(PageView view, bool shown) => TestApp.Run(() =>
    {
        MainWindow window = new() { View = view };

        Assert.Equal(shown, window.BottomSide.IsVisible);
        Assert.Equal(shown, window.BottomEdge.IsVisible);
        Assert.Equal(shown, window.PropertiesTab.IsVisible);
        Assert.Equal(shown ? 120 : 0, Rows(window)[2].Height.Value);
        Assert.Equal(shown ? 8 : 0, Rows(window)[1].Height.Value);
        Assert.Equal(Words.Get(TextKeys.PaneProperties), window.PropertiesGroup.Title);
        // The choice is kept for when the design comes back.
        Assert.True(window.ShowsProperties);
    });

    [Fact]
    public void ItsTabHidesItAndBringsItBack() => TestApp.Run(() =>
    {
        MainWindow window = new();
        Assert.Equal(Symbol.CaretDown, window.PropertiesTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeHideProperties), ToolTip.GetTip(window.PropertiesTab));

        Click(window.PropertiesTab);

        Assert.False(window.ShowsProperties);
        Assert.False(window.BottomSide.IsVisible);
        Assert.False(window.BottomSplitter.IsVisible);
        Assert.Equal(0, Rows(window)[2].Height.Value);
        // The edge and its tab stay, to bring it back.
        Assert.True(window.PropertiesTab.IsVisible);
        Assert.Equal(8, Rows(window)[1].Height.Value);
        Assert.Equal(Symbol.CaretUp, window.PropertiesTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeShowProperties), ToolTip.GetTip(window.PropertiesTab));
        Assert.False(Item(window).IsChecked?.Invoke());

        Click(window.PropertiesTab);

        Assert.True(window.BottomSide.IsVisible);
        Assert.Equal(120, Rows(window)[2].Height.Value);
        Assert.Equal(Symbol.CaretDown, window.PropertiesTabIcon.Symbol);
    });

    [Fact]
    public void TheViewMenuHidesItOutsideCodeView() => TestApp.Run(() =>
    {
        MainWindow window = new();
        var properties = Item(window);
        Assert.True(properties.IsChecked?.Invoke());
        Assert.True(properties.IsEnabled?.Invoke());

        properties.Run();

        Assert.False(window.ShowsProperties);
        Assert.False(window.BottomSide.IsVisible);

        window.View = PageView.Code;

        Assert.False(properties.IsEnabled?.Invoke());
    });

    [Fact]
    public void HiddenItStaysHiddenAcrossViews() => TestApp.Run(() =>
    {
        MainWindow window = new() { ShowsProperties = false };

        window.View = PageView.Code;
        window.View = PageView.Split;

        Assert.False(window.BottomSide.IsVisible);
        Assert.True(window.PropertiesTab.IsVisible);
    });

    [Fact]
    public void MinimizedItIsOnlyItsTitleRowAndCantBeDragged() => TestApp.Run(() =>
    {
        MainWindow window = new();

        Click(window.PropertiesGroup.TitleButton);

        Assert.Equal(GridLength.Auto, Rows(window)[2].Height);
        Assert.True(window.BottomSide.IsVisible);
        Assert.False(window.BottomSplitter.IsVisible);

        Click(window.PropertiesGroup.TitleButton);

        Assert.Equal(120, Rows(window)[2].Height.Value);
        Assert.True(window.BottomSplitter.IsVisible);
    });

    [Fact]
    public void DraggingItsEdgeResizesItAndTheHeightIsKept() => TestApp.Run(() =>
    {
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        // Away from the tab in the middle.
        var at = window.BottomSplitter.TranslatePoint(new Point(40, 4), window) ?? throw new InvalidOperationException("Not shown.");

        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Point(0, -30));
        window.MouseMove(at + new Point(0, -60));
        window.MouseUp(at + new Point(0, -60), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var dragged = window.BottomSide.Bounds.Height;
        Assert.Equal(180, dragged, 1);

        window.ShowsProperties = false;
        window.View = PageView.Code;
        window.View = PageView.Design;
        window.ShowsProperties = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(dragged, window.BottomSide.Bounds.Height, 1);
        window.Close();
    });

    [Fact]
    public void HidingItWithFocusInsideMovesFocusToTheCode() => TestApp.Run(() =>
    {
        MainWindow window = new() { View = PageView.Split };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.PropertiesGroup.TitleButton.Focus());

        window.ShowsProperties = false;

        Assert.False(window.BottomSide.IsKeyboardFocusWithin);
        Assert.True(window.Editor.TextArea.IsKeyboardFocusWithin);
        window.Close();
    });

    [Fact]
    public void SwitchingToCodeWithFocusInsideMovesFocusToTheCode() => TestApp.Run(() =>
    {
        MainWindow window = new() { View = PageView.Split };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.PropertiesGroup.TitleButton.Focus());

        window.View = PageView.Code;

        Assert.False(window.BottomSide.IsKeyboardFocusWithin);
        Assert.True(window.Editor.TextArea.IsKeyboardFocusWithin);
        window.Close();
    });
}
