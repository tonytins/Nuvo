using Avalonia.Controls;
using Avalonia.Threading;
using Nuvo.Gui.Menus;

namespace Nuvo.Gui.Tests;

/// <summary><see cref="MainWindow"/>: its views, menus, and how it carries on after something goes wrong.</summary>
public sealed class MainWindowTests
{
    // macOS's menu bar shows it; left out, it says "Avalonia Application".
    [Fact]
    public void TheAppIsNamedForTheMenuBar() => TestApp.Run(() =>
        Assert.Equal(Words.Get(TextKeys.AppName), Avalonia.Application.Current?.Name));

    // Avalonia adds an About of its own to an app without a menu.
    [Fact]
    public void TheAppsMenuHasNuvosAbout() => TestApp.Run(() =>
    {
        var app = Avalonia.Application.Current;
        Assert.NotNull(app);
        var item = Assert.IsType<NativeMenuItem>(Assert.Single(NativeMenu.GetMenu(app)?.Items ?? []));

        Assert.Equal(Words.Get(TextKeys.ItemAbout), item.Header);
        Assert.NotNull(item.Command);
    });

    // macOS has About under the app's name instead, so run this on both to check each side.
    [Fact]
    public void HelpHasAboutExceptOnMacOS() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.Show();
        var about = AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuHelp), Words.Get(TextKeys.ItemAbout));

        if (OperatingSystem.IsMacOS())
        {
            Assert.DoesNotContain(window.Menus, menu => menu.Title == Words.Get(TextKeys.MenuHelp));
            return;
        }

        Assert.NotNull(about);
        about.Run();
        Assert.IsType<AboutDialog>(Assert.Single(window.OwnedWindows));
    });

    [Fact]
    public void AboutShowsOnceHoweverOftenItsAskedFor() => TestApp.Run(() =>
    {
        MainWindow window = new();
        window.ShowAbout();
        Assert.Empty(window.OwnedWindows);

        window.Show();
        window.ShowAbout();
        window.ShowAbout();

        var about = Assert.IsType<AboutDialog>(Assert.Single(window.OwnedWindows));
        about.Close();
        Assert.Empty(window.OwnedWindows);
    });

    [Fact]
    public void ItStartsInDesignViewOnANewPage() => TestApp.Run(() =>
    {
        MainWindow window = new();

        Assert.Equal(PageView.Design, window.View);
        Assert.True(window.DesignPane.IsVisible);
        Assert.False(window.CodePane.IsVisible);
        Assert.True(window.DesignToggle.IsChecked);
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
    public void SplitPutsTheDesignAboveTheCode() => TestApp.Run(() =>
    {
        MainWindow window = new() { View = PageView.Split };

        Assert.True(Grid.GetRow(window.DesignPane) < Grid.GetRow(window.PaneSplitter));
        Assert.True(Grid.GetRow(window.PaneSplitter) < Grid.GetRow(window.CodePane));
        Assert.True(window.Panes.RowDefinitions[Grid.GetRow(window.DesignPane)].Height.IsStar);
        Assert.True(window.Panes.RowDefinitions[Grid.GetRow(window.CodePane)].Height.IsStar);
    });

    [Theory]
    [InlineData(PageView.Design)]
    [InlineData(PageView.Code)]
    public void AViewOfOnePaneGivesItTheWholeWindow(PageView view) => TestApp.Run(() =>
    {
        MainWindow window = new() { View = view };
        var shown = view == PageView.Design ? window.DesignPane : window.CodePane;
        var hidden = view == PageView.Design ? window.CodePane : window.DesignPane;

        Assert.True(window.Panes.RowDefinitions[Grid.GetRow(shown)].Height.IsStar);
        Assert.Equal(0, window.Panes.RowDefinitions[Grid.GetRow(hidden)].Height.Value);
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
