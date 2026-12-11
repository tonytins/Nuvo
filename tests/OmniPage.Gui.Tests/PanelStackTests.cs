using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using FluentIcons.Common;
using Avalonia.Threading;
using OmniPage.Gui.Panels;

namespace OmniPage.Gui.Tests;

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
}
