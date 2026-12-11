using Avalonia.Threading;
using OmniPage.Gui.Menus;

namespace OmniPage.Gui.Tests;

/// <summary><see cref="MainWindow"/>: its views, menus, and how it carries on after something goes wrong.</summary>
public sealed class MainWindowTests
{
    [Fact]
    public void ItStartsInCodeViewOnANewPage() => TestApp.Run(() =>
    {
        MainWindow window = new();

        // Code, until the design view draws pages.
        Assert.Equal(PageView.Code, window.View);
        Assert.True(window.CodePane.IsVisible);
        Assert.False(window.DesignPane.IsVisible);
        Assert.True(window.CodeToggle.IsChecked);
        Assert.True(window.Page.IsUntitled);
        Assert.Equal(window.Page.SavedText, window.Text);
        Assert.False(window.HasUnsavedChanges);
    });

    [Theory]
    [InlineData(PageView.Design, true, false)]
    [InlineData(PageView.Code, false, true)]
    [InlineData(PageView.Split, true, true)]
    public void EachViewShowsItsPanes(PageView view, bool design, bool code) => TestApp.Run(() =>
    {
        MainWindow window = new();

        window.View = view;

        Assert.Equal(design, window.DesignPane.IsVisible);
        Assert.Equal(code, window.CodePane.IsVisible);
        Assert.Equal(view == PageView.Split, window.PaneSplitter.IsVisible);
    });

    [Fact]
    public void ClickingTheViewInUseLeavesItOn() => TestApp.Run(() =>
    {
        MainWindow window = new();

        // A toggle turns itself off when clicked; the window turns it back on, since a view is always in use.
        window.CodeToggle.IsChecked = false;
        window.View = PageView.Code;

        Assert.True(window.CodeToggle.IsChecked);
        Assert.False(window.DesignToggle.IsChecked);
        Assert.False(window.SplitToggle.IsChecked);
    });

    [Fact]
    public void TheViewMenuChoosesAndChecksTheView() => TestApp.Run(() =>
    {
        MainWindow window = new();
        var split = AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuView), Words.Get(TextKeys.ViewSplit));
        var design = AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuView), Words.Get(TextKeys.ViewDesign));
        Assert.NotNull(split);
        Assert.NotNull(design);

        split.Run();

        Assert.Equal(PageView.Split, window.View);
        Assert.True(window.SplitToggle.IsChecked);
        Assert.True(split.IsChecked?.Invoke());
        Assert.False(design.IsChecked?.Invoke());
    });

    [Fact]
    public void AViewOutsideTheThreeFallsBackToDesign() => TestApp.Run(() =>
    {
        MainWindow window = new() { View = PageView.Code };

        window.View = (PageView)42;

        Assert.Equal(PageView.Design, window.View);
    });

    [Fact]
    public void AnUnexpectedFailureIsShownAsAProblem() => TestApp.Run(() =>
    {
        MainWindow window = new();

        window.ShowUnexpected(new InvalidOperationException("the page vanished"));

        Assert.True(window.StatusIsProblem);
        Assert.Equal(Words.Get(TextKeys.StatusUnexpected, "the page vanished"), window.StatusText);
    });

    [Fact]
    public void AnExceptionNothingHandledDoesntEscapeTheApp() => TestApp.Run(() =>
    {
        var ran = false;
        Dispatcher.UIThread.Post(() =>
        {
            ran = true;
            throw new InvalidOperationException("nothing caught this");
        });

        // Without the app's last resort, the exception comes out of RunJobs and fails the test.
        Dispatcher.UIThread.RunJobs();

        Assert.True(ran);
    });
}
