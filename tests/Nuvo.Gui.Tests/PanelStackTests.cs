using Avalonia.Automation;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FluentIcons.Common;
using Avalonia.Threading;
using Nuvo.Gui.Panels;

namespace Nuvo.Gui.Tests;

/// <summary><see cref="PanelStack"/> and <see cref="PanelGroup"/>: groups that minimize to their title rows.</summary>
public sealed class PanelStackTests
{
    private static PanelGroup Group(string title, double weight = 1) =>
        new() { Title = title, Weight = weight, Body = new Border() };

    private static (PanelStack Stack, PanelGroup Top, PanelGroup Bottom) TwoGroups()
    {
        var top = Group("top", 3);
        var bottom = Group("bottom");
        PanelStack stack = new();
        stack.Children.Add(top);
        stack.Children.Add(bottom);
        return (stack, top, bottom);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void GroupsStartOpenAndShareTheHeightByWeight() => TestApp.Run(() =>
    {
        var (stack, top, bottom) = TwoGroups();

        Assert.Equal([top, bottom], stack.Groups);
        Assert.Equal(new GridLength(3, GridUnitType.Star), stack.RowDefinitions[0].Height);
        Assert.Equal(new GridLength(1, GridUnitType.Star), stack.RowDefinitions[1].Height);
        Assert.Equal(0, Grid.GetRow(top));
        Assert.Equal(1, Grid.GetRow(bottom));
        Assert.True(top.Body?.IsVisible);
        Assert.Equal(Symbol.CaretDown, top.Caret);
    });

    [Fact]
    public void ClickingTheTitleMinimizesTheGroupToItAndOpensItAgain() => TestApp.Run(() =>
    {
        var (stack, top, _) = TwoGroups();

        Click(top.TitleButton);

        Assert.False(top.IsOpen);
        Assert.False(top.Body?.IsVisible);
        Assert.True(top.TitleButton.IsVisible);
        Assert.Equal(Symbol.CaretRight, top.Caret);
        Assert.Equal(GridLength.Auto, stack.RowDefinitions[0].Height);
        // The other group takes the room.
        Assert.Equal(new GridLength(1, GridUnitType.Star), stack.RowDefinitions[1].Height);

        Click(top.TitleButton);

        Assert.True(top.IsOpen);
        Assert.True(top.Body?.IsVisible);
        Assert.Equal(Symbol.CaretDown, top.Caret);
        Assert.Equal(new GridLength(3, GridUnitType.Star), stack.RowDefinitions[0].Height);
    });

    [Fact]
    public void WithEveryGroupMinimizedOnlyTheTitleRowsAreLeft() => TestApp.Run(() =>
    {
        var (stack, top, bottom) = TwoGroups();

        top.IsOpen = false;
        bottom.IsOpen = false;

        Assert.All(stack.RowDefinitions, row => Assert.Equal(GridLength.Auto, row.Height));
        Assert.True(top.TitleButton.IsVisible);
        Assert.True(bottom.TitleButton.IsVisible);
    });

    [Fact]
    public void TheTitleRowsLieAtTheTopWhenEveryGroupIsMinimized() => TestApp.Run(() =>
    {
        var (stack, top, bottom) = TwoGroups();
        top.IsOpen = false;
        bottom.IsOpen = false;

        stack.Measure(new Avalonia.Size(200, 400));
        stack.Arrange(new Avalonia.Rect(0, 0, 200, 400));

        Assert.Equal(0, top.Bounds.Top);
        Assert.Equal(top.Bounds.Bottom, bottom.Bounds.Top);
        Assert.True(bottom.Bounds.Bottom < 100);
    });

    [Fact]
    public void AGroupMinimizedAfterLayoutKeepsItsTitleRowOnScreen() => TestApp.Run(() =>
    {
        var (stack, _, bottom) = TwoGroups();
        Window window = new() { Width = 200, Height = 400, Content = stack };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        bottom.IsOpen = false;
        Dispatcher.UIThread.RunJobs();

        // It sits at the bottom, as tall as its title row.
        Assert.True(bottom.TitleButton.Bounds.Height > 0);
        Assert.Equal(bottom.TitleButton.Bounds.Height, bottom.Bounds.Height);
        Assert.Equal(stack.Bounds.Height, bottom.Bounds.Bottom);
        window.Close();
    });

    [Fact]
    public void ChangingAWeightChangesTheShare() => TestApp.Run(() =>
    {
        var (stack, _, bottom) = TwoGroups();

        bottom.Weight = 2;

        Assert.Equal(new GridLength(2, GridUnitType.Star), stack.RowDefinitions[1].Height);
    });

    [Fact]
    public void AWeightThatIsntAPositiveNumberIsRefused() => TestApp.Run(() =>
    {
        PanelGroup group = new();

        Assert.Throws<ArgumentException>(() => group.Weight = 0);
        Assert.Throws<ArgumentException>(() => group.Weight = double.NaN);
        Assert.Equal(1, group.Weight);
    });

    [Fact]
    public void TheTitleNamesTheRowForScreenReaders() => TestApp.Run(() =>
    {
        PanelGroup group = new() { Title = "first" };

        group.Title = "second";

        Assert.Equal("second", AutomationProperties.GetName(group.TitleButton));
    });

    [Fact]
    public void ABodySetAgainReplacesTheOldOne() => TestApp.Run(() =>
    {
        Border first = new();
        Border second = new();
        PanelGroup group = new() { Body = first };

        group.Body = second;

        Assert.DoesNotContain(first, group.Children);
        Assert.Contains(second, group.Children);
        group.IsOpen = false;
        Assert.False(second.IsVisible);
    });

    [Fact]
    public void TheDetailSitsInTheTitleRowAndIsReadWithTheTitle() => TestApp.Run(() =>
    {
        PanelGroup group = new() { Title = "Warnings" };

        group.Detail = "3";

        Assert.Equal("Warnings, 3", AutomationProperties.GetName(group.TitleButton));
        group.Detail = "";
        Assert.Equal("Warnings", AutomationProperties.GetName(group.TitleButton));
    });

    private static (Window Window, PanelStack Stack, PanelGroup[] Groups) ThreeGroupsShown()
    {
        PanelGroup[] groups = [Group("one"), Group("two"), Group("three")];
        PanelStack stack = new();
        foreach (var group in groups)
            stack.Children.Add(group);
        Window window = new() { Width = 200, Height = 600, Content = stack };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, stack, groups);
    }

    [Fact]
    public void OnlyEdgesWithAnOpenGroupOnEachSideCanBeDragged() => TestApp.Run(() =>
    {
        var (window, stack, groups) = ThreeGroupsShown();

        // The top group has nothing above it.
        Assert.Equal([false, true, true], groups.Select(group => group.Grip.IsVisible));

        groups[0].IsOpen = false;

        // The second's edge has only a minimized group above; the third's sizes the second against itself.
        Assert.Equal([false, false, true], groups.Select(group => group.Grip.IsVisible));
        Assert.Null(stack.Sides(groups[1]));
        Assert.Equal((groups[1], groups[2]), stack.Sides(groups[2]));
        window.Close();
    });

    [Fact]
    public void AnEdgeBetweenOpenGroupsPassesOverAMinimizedOne() => TestApp.Run(() =>
    {
        var (window, stack, groups) = ThreeGroupsShown();

        groups[1].IsOpen = false;

        Assert.Equal((groups[0], groups[2]), stack.Sides(groups[1]));
        Assert.Equal((groups[0], groups[2]), stack.Sides(groups[2]));
        window.Close();
    });

    [Fact]
    public void DraggingAnEdgeSizesTheGroupsEitherSideAndLeavesTheRest() => TestApp.Run(() =>
    {
        var (window, stack, groups) = ThreeGroupsShown();
        var heights = groups.Select(group => group.Bounds.Height).ToArray();

        stack.MoveEdge(groups[1], 60, heights[0], heights[1]);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(heights[0] + 60, groups[0].Bounds.Height, 1);
        Assert.Equal(heights[1] - 60, groups[1].Bounds.Height, 1);
        Assert.Equal(heights[2], groups[2].Bounds.Height, 1);
        window.Close();
    });

    [Fact]
    public void AnEdgeStopsWhereAGroupWouldLoseItsContent() => TestApp.Run(() =>
    {
        var (window, stack, groups) = ThreeGroupsShown();
        var heights = groups.Select(group => group.Bounds.Height).ToArray();

        stack.MoveEdge(groups[1], 10_000, heights[0], heights[1]);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(groups[1].TitleButton.Bounds.Height + PanelStack.MinimumBody, groups[1].Bounds.Height, 1);
        Assert.Equal(heights[0] + heights[1], groups[0].Bounds.Height + groups[1].Bounds.Height, 1);
        window.Close();
    });

    [Fact]
    public void ADraggedShareIsKeptWhenAGroupIsMinimizedAndOpenedAgain() => TestApp.Run(() =>
    {
        var (window, stack, groups) = ThreeGroupsShown();
        var heights = groups.Select(group => group.Bounds.Height).ToArray();
        stack.MoveEdge(groups[1], 60, heights[0], heights[1]);
        Dispatcher.UIThread.RunJobs();
        var dragged = groups.Select(group => group.Bounds.Height).ToArray();

        groups[2].IsOpen = false;
        Dispatcher.UIThread.RunJobs();
        groups[2].IsOpen = true;
        Dispatcher.UIThread.RunJobs();

        for (var i = 0; i < groups.Length; i++)
            Assert.Equal(dragged[i], groups[i].Bounds.Height, 1);
        window.Close();
    });

    [Fact]
    public void ThePointerDragsAnEdge() => TestApp.Run(() =>
    {
        var (window, _, groups) = ThreeGroupsShown();
        var before = groups[0].Bounds.Height;
        var grip = groups[1].Grip;
        var at = grip.TranslatePoint(new Avalonia.Point(50, 2), window) ?? default;

        window.MouseDown(at, Avalonia.Input.MouseButton.Left);
        window.MouseMove(at + new Avalonia.Point(0, 50));
        window.MouseUp(at + new Avalonia.Point(0, 50), Avalonia.Input.MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before + 50, groups[0].Bounds.Height, 1);
        window.Close();
    });
}
