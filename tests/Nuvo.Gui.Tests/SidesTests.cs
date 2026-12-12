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

/// <summary>The outline and the inspector, either side of the page, which the View menu hides and shows.</summary>
public sealed class SidesTests
{
    [Fact]
    public void BothSidesStartShownAndChecked() => TestApp.Run(() =>
    {
        MainWindow window = new();

        Assert.True(window.ShowsOutline);
        Assert.True(window.ShowsInspector);
        Assert.True(window.SidebarPane.IsVisible);
        Assert.True(window.InspectorSide.IsVisible);
        Assert.True(Item(window, TextKeys.ItemOutline).IsChecked?.Invoke());
        Assert.True(Item(window, TextKeys.ItemInspector).IsChecked?.Invoke());
    });

    [Fact]
    public void TheViewMenuHidesTheOutlineAndGivesItsRoomToThePage() => TestApp.Run(() =>
    {
        MainWindow window = new();
        var outline = Item(window, TextKeys.ItemOutline);

        outline.Run();

        Assert.False(window.ShowsOutline);
        Assert.False(outline.IsChecked?.Invoke());
        Assert.False(window.SidebarPane.IsVisible);
        Assert.False(window.SidebarSplitter.IsVisible);
        Assert.Equal(0, window.Columns.ColumnDefinitions[0].Width.Value);
        // Its edge stays, with the tab to bring it back.
        Assert.Equal(8, window.Columns.ColumnDefinitions[1].Width.Value);
        Assert.True(window.OutlineTab.IsVisible);
        // The other side stays.
        Assert.True(window.InspectorSide.IsVisible);

        outline.Run();

        Assert.True(window.ShowsOutline);
        Assert.True(window.SidebarPane.IsVisible);
        Assert.Equal(220, window.Columns.ColumnDefinitions[0].Width.Value);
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
        Assert.Equal(0, window.Columns.ColumnDefinitions[4].Width.Value);
        Assert.Equal(8, window.Columns.ColumnDefinitions[3].Width.Value);
        Assert.True(window.InspectorTab.IsVisible);
        Assert.True(window.SidebarPane.IsVisible);

        inspector.Run();

        Assert.True(window.InspectorSide.IsVisible);
        Assert.Equal(260, window.Columns.ColumnDefinitions[4].Width.Value);
    });

    [Fact]
    public void TheOutlinesTabHidesItAndBringsItBack() => TestApp.Run(() =>
    {
        MainWindow window = new();
        Assert.Equal(Symbol.CaretLeft, window.OutlineTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeHideOutline), ToolTip.GetTip(window.OutlineTab));

        Click(window.OutlineTab);

        Assert.False(window.ShowsOutline);
        Assert.False(window.SidebarPane.IsVisible);
        Assert.Equal(Symbol.CaretRight, window.OutlineTabIcon.Symbol);
        Assert.Equal(Words.Get(TextKeys.EdgeShowOutline), ToolTip.GetTip(window.OutlineTab));
        Assert.False(Item(window, TextKeys.ItemOutline).IsChecked?.Invoke());

        Click(window.OutlineTab);

        Assert.True(window.SidebarPane.IsVisible);
        Assert.Equal(Symbol.CaretLeft, window.OutlineTabIcon.Symbol);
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
        MainWindow window = new() { ShowsOutline = false, ShowsInspector = false };

        Assert.False(window.SidebarSplitter.IsVisible);
        Assert.False(window.InspectorSplitter.IsVisible);
    });

    [Theory]
    [InlineData(true, 60)]
    [InlineData(false, -60)]
    public void DraggingAnEdgeResizesItsSide(bool outline, double by) => TestApp.Run(() =>
    {
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var column = window.Columns.ColumnDefinitions[outline ? 0 : 4];
        var before = column.ActualWidth;
        GridSplitter splitter = outline ? window.SidebarSplitter : window.InspectorSplitter;
        // Away from the tab in the middle.
        var at = splitter.TranslatePoint(new Point(4, 100), window) ?? throw new InvalidOperationException("Not shown.");

        Drag(window, at, new Point(by, 0));

        // The outline grows as its edge moves right; the inspector as its edge moves left.
        Assert.Equal(before + Math.Abs(by), column.ActualWidth, 1);
        window.Close();
    });

    [Fact]
    public void ASideComesBackAtTheWidthItWasReallyDraggedTo() => TestApp.Run(() =>
    {
        MainWindow window = new() { Width = 1100, Height = 720 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var at = window.SidebarSplitter.TranslatePoint(new Point(4, 100), window) ?? throw new InvalidOperationException("Not shown.");
        Drag(window, at, new Point(50, 0));
        var dragged = window.Columns.ColumnDefinitions[0].ActualWidth;

        window.ShowsOutline = false;
        window.ShowsOutline = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(dragged, window.Columns.ColumnDefinitions[0].ActualWidth, 1);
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
        window.Columns.ColumnDefinitions[4].Width = new GridLength(333);

        window.ShowsInspector = false;
        window.ShowsInspector = true;

        Assert.Equal(333, window.Columns.ColumnDefinitions[4].Width.Value);
    });

    [Fact]
    public void HidingTheSideWithFocusMovesItToTheCode() => TestApp.Run(() =>
    {
        const string text = "<p id=a>x</p>";
        MainWindow window = new() { View = PageView.Split };
        window.Show();
        window.Editor.Text = text;
        TestApp.RunUntil(() => window.StructureIsCurrent, TimeSpan.FromSeconds(10));
        window.Outline.SelectedIndex = 0;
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
        window.WarningsGroup.IsOpen = false;

        window.ShowsOutline = false;
        window.ShowsOutline = true;

        Assert.False(window.WarningsGroup.IsOpen);
        Assert.True(window.OutlineGroup.IsOpen);
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static MenuCommand Item(MainWindow window, string key) =>
        AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuView), Words.Get(key))
        ?? throw new InvalidOperationException($"The View menu has no {key}.");
}
