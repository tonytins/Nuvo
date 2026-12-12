using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentIcons.Common;
using Nuvo.Gui.Menus;

namespace Nuvo.Gui.Tests;

/// <summary>The bottom panel under the page: Properties, in Design and Split views, and the log.</summary>
public sealed class BottomTests
{
    private static RowDefinitions Rows(MainWindow window) => window.PageColumn.RowDefinitions;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static MenuCommand Item(MainWindow window, string key) =>
        AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuView), Words.Get(key))
        ?? throw new InvalidOperationException($"The View menu has no {key}.");

    [Theory]
    [InlineData(PageView.Design)]
    [InlineData(PageView.Split)]
    [InlineData(PageView.Code)]
    public void ItsShownInEveryView(PageView view) => TestApp.Run(() =>
    {
        MainWindow window = new() { View = view };

        Assert.True(window.BottomSide.IsVisible);
        Assert.True(window.BottomEdge.IsVisible);
        Assert.True(window.BottomTab.IsVisible);
        Assert.Equal(120, Rows(window)[2].Height.Value);
        Assert.Equal(8, Rows(window)[1].Height.Value);
        Assert.Equal(Words.Get(TextKeys.PaneProperties), window.PropertiesPage.Header);
        Assert.Equal(Words.Get(TextKeys.PaneLog), window.LogPage.Header);
    });

    [Fact]
    public void ItOpensOnProperties() => TestApp.Run(() =>
    {
        MainWindow window = new();

        Assert.Same(window.PropertiesPage, window.BottomTabs.SelectedItem);
        Assert.True(Item(window, TextKeys.ItemProperties).IsChecked?.Invoke());
        Assert.False(Item(window, TextKeys.ItemLog).IsChecked?.Invoke());
    });

    [Fact]
    public void CodeViewHasOnlyTheLog() => TestApp.Run(() =>
    {
        MainWindow window = new();

        window.View = PageView.Code;

        Assert.False(window.PropertiesPage.IsVisible);
        Assert.Same(window.LogPage, window.BottomTabs.SelectedItem);
        Assert.False(Item(window, TextKeys.ItemProperties).IsEnabled?.Invoke());
        Assert.True(Item(window, TextKeys.ItemLog).IsChecked?.Invoke());

        window.View = PageView.Design;

        Assert.True(window.PropertiesPage.IsVisible);
        Assert.True(Item(window, TextKeys.ItemProperties).IsEnabled?.Invoke());
    });

    [Fact]
    public void TheViewMenuShowsATabAndHidesItWhenItsShown() => TestApp.Run(() =>
    {
        MainWindow window = new();
        var log = Item(window, TextKeys.ItemLog);

        log.Run();

        Assert.Same(window.LogPage, window.BottomTabs.SelectedItem);
        Assert.True(window.BottomSide.IsVisible);
        Assert.True(log.IsChecked?.Invoke());

        log.Run();

        Assert.False(window.ShowsBottom);
        Assert.False(window.BottomSide.IsVisible);
        Assert.False(log.IsChecked?.Invoke());

        Item(window, TextKeys.ItemProperties).Run();

        Assert.True(window.BottomSide.IsVisible);
        Assert.Same(window.PropertiesPage, window.BottomTabs.SelectedItem);
    });

    [Fact]
    public void ItsTabHidesItAndBringsItBack() => TestApp.Run(() =>
    {
        MainWindow window = new();
        Assert.Equal(Symbol.CaretDown, window.BottomTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeHideBottom), ToolTip.GetTip(window.BottomTab));

        Click(window.BottomTab);

        Assert.False(window.ShowsBottom);
        Assert.False(window.BottomSide.IsVisible);
        Assert.False(window.BottomSplitter.IsVisible);
        Assert.Equal(0, Rows(window)[2].Height.Value);
        // The edge and its tab stay, to bring it back.
        Assert.True(window.BottomTab.IsVisible);
        Assert.Equal(8, Rows(window)[1].Height.Value);
        Assert.Equal(Symbol.CaretUp, window.BottomTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeShowBottom), ToolTip.GetTip(window.BottomTab));
        Assert.False(Item(window, TextKeys.ItemProperties).IsChecked?.Invoke());

        Click(window.BottomTab);

        Assert.True(window.BottomSide.IsVisible);
        Assert.Equal(120, Rows(window)[2].Height.Value);
        Assert.Equal(Symbol.CaretDown, window.BottomTabIcon.Symbol);
    });

    [Fact]
    public void HiddenItStaysHiddenAcrossViews() => TestApp.Run(() =>
    {
        MainWindow window = new() { ShowsBottom = false };

        window.View = PageView.Code;
        window.View = PageView.Split;

        Assert.False(window.BottomSide.IsVisible);
        Assert.True(window.BottomTab.IsVisible);
    });

    [Fact]
    public void TheStartPageHasNone() => TestApp.Run(() =>
    {
        MainWindow window = new();

        window.BeginOnStartPage();

        Assert.False(window.BottomSide.IsVisible);
        Assert.False(window.BottomTab.IsVisible);
        Assert.Equal(0, Rows(window)[1].Height.Value);
        Assert.False(Item(window, TextKeys.ItemLog).IsEnabled?.Invoke());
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

        window.ShowsBottom = false;
        window.View = PageView.Code;
        window.View = PageView.Design;
        window.ShowsBottom = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(dragged, window.BottomSide.Bounds.Height, 1);
        window.Close();
    });

    [Fact]
    public void HidingItWithFocusInsideMovesFocusToTheCode() => TestApp.Run(() =>
    {
        MainWindow window = new() { View = PageView.Split };
        window.Show();
        window.ShowBottomPage(window.LogPage);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.Log.View.TextArea.Focus());

        window.ShowsBottom = false;

        Assert.False(window.BottomSide.IsKeyboardFocusWithin);
        Assert.True(window.Editor.TextArea.IsKeyboardFocusWithin);
        window.Close();
    });

    [Fact]
    public void SwitchingToCodeWithFocusInPropertiesMovesFocusToTheCode() => TestApp.Run(() =>
    {
        MainWindow window = new() { View = PageView.Split };
        window.Show();
        window.Editor.Text = "<p>x</p>";
        TestApp.RunUntil(() => window.StructureIsCurrent, TimeSpan.FromSeconds(10));
        window.Editor.CaretOffset = 4;
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.PropertiesPage.IsVisible);
        var focusable = window.Properties.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Focusable && control.IsEffectivelyVisible)
            ?? throw new InvalidOperationException("Nothing in Properties takes the keyboard.");
        Assert.True(focusable.Focus());

        window.View = PageView.Code;

        Assert.False(window.Properties.IsKeyboardFocusWithin);
        Assert.True(window.Editor.TextArea.IsKeyboardFocusWithin);
        window.Close();
    });
}
