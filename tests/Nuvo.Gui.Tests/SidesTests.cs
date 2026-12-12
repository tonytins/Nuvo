using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using FluentIcons.Common;
using Avalonia.Media;
using Avalonia.Threading;
using Nuvo.Gui.Menus;

namespace Nuvo.Gui.Tests;

/// <summary>The inspector at the right of the page, which the View menu and its edge's tab hide and show.</summary>
public sealed class SidesTests
{
    [Fact]
    public void TheInspectorStartsShownAndChecked() => TestApp.Run(() =>
    {
        MainWindow window = new();

        Assert.True(window.ShowsInspector);
        Assert.True(window.InspectorSide.IsVisible);
        Assert.True(Item(window, TextKeys.ItemInspector).IsChecked?.Invoke());
    });

    [Fact]
    public void ThePageHasTheWindowsLeftSide() => TestApp.Run(() =>
    {
        MainWindow window = new();

        // The page's column, then the inspector's edge, then the inspector.
        Assert.Equal(3, window.Columns.ColumnDefinitions.Count);
        Assert.True(window.Columns.ColumnDefinitions[0].Width.IsStar);
        Assert.Null(AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuView), "Outline"));
    });

    [Fact]
    public void TheViewMenuHidesTheInspectorAndGivesItsRoomToThePage() => TestApp.Run(() =>
    {
        MainWindow window = new();
        var inspector = Item(window, TextKeys.ItemInspector);

        inspector.Run();

        Assert.False(window.ShowsInspector);
        Assert.False(inspector.IsChecked?.Invoke());
        Assert.False(window.InspectorSide.IsVisible);
        Assert.False(window.InspectorSplitter.IsVisible);
        Assert.Equal(0, window.Columns.ColumnDefinitions[2].Width.Value);
        // Its edge stays, with the tab to bring it back.
        Assert.Equal(8, window.Columns.ColumnDefinitions[1].Width.Value);
        Assert.True(window.InspectorTab.IsVisible);

        inspector.Run();

        Assert.True(window.InspectorSide.IsVisible);
        Assert.Equal(260, window.Columns.ColumnDefinitions[2].Width.Value);
    });

    [Fact]
    public void TheInspectorsTabHidesItAndBringsItBack() => TestApp.Run(() =>
    {
        MainWindow window = new();
        Assert.Equal(Symbol.CaretRight, window.InspectorTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeHideInspector), ToolTip.GetTip(window.InspectorTab));

        Click(window.InspectorTab);

        Assert.False(window.ShowsInspector);
        Assert.False(window.InspectorSide.IsVisible);
        Assert.Equal(Symbol.CaretLeft, window.InspectorTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeShowInspector), ToolTip.GetTip(window.InspectorTab));

        Click(window.InspectorTab);

        Assert.True(window.InspectorSide.IsVisible);
        Assert.Equal(Symbol.CaretRight, window.InspectorTabIcon.Symbol);
    });

    [Fact]
    public void AHiddenSidesEdgeCantBeDragged() => TestApp.Run(() =>
    {
        MainWindow window = new() { ShowsInspector = false };

        Assert.False(window.InspectorSplitter.IsVisible);
    });

    [Fact]
    public void DraggingItsEdgeResizesTheInspector() => TestApp.Run(() =>
    {
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var column = window.Columns.ColumnDefinitions[2];
        var before = column.ActualWidth;
        // Away from the tab in the middle.
        var at = window.InspectorSplitter.TranslatePoint(new Point(4, 100), window) ?? throw new InvalidOperationException("Not shown.");

        // The inspector grows as its edge moves left.
        Drag(window, at, new Point(-60, 0));

        Assert.Equal(before + 60, column.ActualWidth, 1);
        window.Close();
    });

    [Fact]
    public void TheInspectorComesBackAtTheWidthItWasReallyDraggedTo() => TestApp.Run(() =>
    {
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var at = window.InspectorSplitter.TranslatePoint(new Point(4, 100), window) ?? throw new InvalidOperationException("Not shown.");
        Drag(window, at, new Point(-50, 0));
        var dragged = window.Columns.ColumnDefinitions[2].ActualWidth;

        window.ShowsInspector = false;
        window.ShowsInspector = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(dragged, window.Columns.ColumnDefinitions[2].ActualWidth, 1);
        window.Close();
    });

    private static void Drag(Window window, Point at, Point by)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + by / 2);
        window.MouseMove(at + by);
        window.MouseUp(at + by, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void ASideComesBackAtTheWidthItWasDraggedTo() => TestApp.Run(() =>
    {
        MainWindow window = new();
        // As the splitter leaves it.
        window.Columns.ColumnDefinitions[2].Width = new GridLength(333);

        window.ShowsInspector = false;
        window.ShowsInspector = true;

        Assert.Equal(333, window.Columns.ColumnDefinitions[2].Width.Value);
    });

    [Fact]
    public void HidingTheSideWithFocusMovesItToTheCode() => TestApp.Run(() =>
    {
        const string text = "<p id=a>x</p>";
        MainWindow window = new() { View = PageView.Split };
        window.Show();
        window.Editor.Text = text;
        TestApp.RunUntil(() => window.StructureIsCurrent, TimeSpan.FromSeconds(10));
        window.Choose(0);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.Inspector.ValueBoxes[0].Focus());

        window.ShowsInspector = false;

        Assert.False(window.Inspector.IsKeyboardFocusWithin);
        Assert.True(window.Editor.TextArea.IsKeyboardFocusWithin);
        // Leaving the box unchanged changes nothing.
        Assert.Equal(text, window.Text);
        window.Close();
    });

    [Fact]
    public void SelectedCodeUsesTheSelectionRole() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.Show();
        // The editor's text area is made, and styled, once the window has been through its first layout.
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.True(window.TryFindResource("codeSelection", window.ActualThemeVariant, out var role));
        Assert.Equal(((ISolidColorBrush)role!).Color, Assert.IsAssignableFrom<ISolidColorBrush>(window.Editor.TextArea.SelectionBrush).Color);
        // The syntax colors show through.
        Assert.Null(window.Editor.TextArea.SelectionForeground);
        window.Close();
    });

    [Fact]
    public void TheInspectorIsAGroupThatMinimizesToItsTitle() => TestApp.Run(() =>
    {
        MainWindow window = new();
        Assert.Equal(Words.Get(TextKeys.PaneInspector), window.InspectorGroup.Title);

        Click(window.InspectorGroup.TitleButton);

        Assert.False(window.InspectorGroup.IsOpen);
        Assert.False(window.Inspector.IsVisible);
        // Minimizing a group leaves the side, and its title, in place.
        Assert.True(window.ShowsInspector);
        Assert.True(window.InspectorSide.IsVisible);
    });

    [Fact]
    public void MinimizedGroupsStayMinimizedWhileTheirSideIsHidden() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.StylesGroup.IsOpen = false;

        window.ShowsInspector = false;
        window.ShowsInspector = true;

        Assert.False(window.StylesGroup.IsOpen);
        Assert.True(window.InspectorGroup.IsOpen);
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static MenuCommand Item(MainWindow window, string key) =>
        AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuView), Words.Get(key))
        ?? throw new InvalidOperationException($"The View menu has no {key}.");
}
