using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Nuvo.Gui.Tests;

/// <summary>The tabs over the page: opening into them, switching, closing, and closing the window with several.</summary>
public sealed class TabsTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A window whose questions are answered by the test: changes are kept and nothing is chosen, unless it says.
    private static MainWindow Window(UnsavedChoice answer = UnsavedChoice.Cancel, string? saveTo = null) => new()
    {
        AskAboutChanges = _ => Task.FromResult(answer),
        AskAboutAllChanges = _ => Task.FromResult(answer),
        AskWhereToSave = () => Task.FromResult(saveTo),
    };

    private static IReadOnlyList<string> Names(MainWindow window) => window.PageTabs.Names;

    [Fact]
    public void APageOpenedOverAnUntouchedUntitledTakesItsPlace() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("index.html", "<p>Home</p>");
        var window = Window();

        Assert.True(await window.OpenAsync(path));

        Assert.Equal(["index.html"], Names(window));
    });

    [Fact]
    public void OpeningAPageThatsOpenShowsItsTab() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var window = Window();
        await window.OpenAsync(index);
        await window.OpenAsync(about);

        Assert.True(await window.OpenAsync(index));

        Assert.Equal(["index.html", "about.html"], Names(window));
        Assert.Equal("index.html", window.Page.FileName);
    });

    [Fact]
    public void EachTabKeepsItsCaretSelectionAndUndo() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home page</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var window = Window();
        await window.OpenAsync(index);
        window.Editor.Document.Insert(0, "x");
        window.Editor.Select(4, 4);
        var first = window.ActiveTab;

        await window.OpenAsync(about);
        Assert.False(window.Editor.CanUndo);
        window.Editor.Undo();
        Assert.Equal("<p>About</p>", window.Text);

        window.ShowChosenTab(first);
        Assert.Equal("x<p>Home page</p>", window.Text);
        Assert.Equal((4, 4), (window.Editor.SelectionStart, window.Editor.SelectionLength));
        window.Editor.Undo();
        Assert.Equal("<p>Home page</p>", window.Text);
    });

    [Fact]
    public void ClosingATabWithChangesAsksAndKeepsItOnCancel() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var asked = new List<string>();
        var answer = UnsavedChoice.Cancel;
        var window = Window();
        window.AskAboutChanges = name =>
        {
            asked.Add(name);
            return Task.FromResult(answer);
        };
        await window.OpenAsync(index);
        window.Editor.Document.Insert(0, "edited ");
        var edited = window.ActiveTab;
        await window.OpenAsync(about);

        Assert.False(await window.CloseTabAsync(edited));
        Assert.Equal(["index.html"], asked);
        // It was shown to be asked about, and stays.
        Assert.Same(edited, window.ActiveTab);
        Assert.Equal(["index.html", "about.html"], Names(window));

        answer = UnsavedChoice.DontSave;
        Assert.True(await window.CloseTabAsync(edited));
        Assert.Equal(["about.html"], Names(window));
        Assert.Equal("<p>About</p>", window.Text);
    });

    [Fact]
    public void ClosingTheLastTabLeavesTheStartPage() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var window = Window();
        await window.OpenAsync(index);

        Assert.True(await window.CloseTabAsync(window.ActiveTab));

        Assert.Equal([Words.Get(TextKeys.TabStart)], Names(window));
        Assert.True(window.ActiveTab.IsStart);
    });

    [Fact]
    public void UntitledPagesAreNumberedAndANumberIsUsedAgainOnceItsFree() => TestApp.Run(async () =>
    {
        var window = Window();
        await window.NewPageAsync();
        await window.NewPageAsync();
        string[] three = [Words.Get(TextKeys.PageUntitled), Words.Get(TextKeys.PageUntitledNumbered, 2), Words.Get(TextKeys.PageUntitledNumbered, 3)];
        Assert.Equal(three, Names(window));

        await window.CloseTabAsync(window.Tabs[1]);
        await window.NewPageAsync();

        Assert.Equal(Words.Get(TextKeys.PageUntitledNumbered, 2), Names(window)[^1]);
        Assert.Equal(Words.Get(TextKeys.TitlePage, Words.Get(TextKeys.PageUntitledNumbered, 2)), window.Title);
    });

    [Fact]
    public void ATabShowsADotWhileItHasUnsavedChanges() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var window = Window();
        await window.OpenAsync(index);
        Assert.False(window.PageTabs.ShowsUnsaved(window.ActiveTab));

        window.Editor.Document.Insert(0, "x");
        Assert.True(window.PageTabs.ShowsUnsaved(window.ActiveTab));

        Assert.True(await window.SaveAsync());
        Assert.False(window.PageTabs.ShowsUnsaved(window.ActiveTab));
    });

    [Fact]
    public void ATabsCloseButtonClosesIt() => TestApp.Run(async () =>
    {
        var window = Window();
        await window.NewPageAsync();
        var second = window.ActiveTab;

        var close = window.PageTabs.CloseButtonFor(second);
        Assert.NotNull(close);
        close.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        TestApp.RunUntil(() => window.Tabs.Count == 1, Limit);

        Assert.DoesNotContain(second, window.Tabs);
    });

    [Fact]
    public void ControlTabGoesToTheNextTabAndRoundAgain() => TestApp.Run(async () =>
    {
        var window = Window();
        window.Show();
        await window.NewPageAsync();
        await window.NewPageAsync();
        var (first, second, third) = (window.Tabs[0], window.Tabs[1], window.Tabs[2]);

        window.KeyPress(Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, null);
        Assert.Same(first, window.ActiveTab);
        window.KeyPress(Key.Tab, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Tab, null);
        Assert.Same(third, window.ActiveTab);
        window.KeyPress(Key.Tab, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Tab, null);
        Assert.Same(second, window.ActiveTab);
    });

    [Fact]
    public void ClosingTheWindowAsksOnceAboutEveryUnsavedPage() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var asked = new List<IReadOnlyList<string>>();
        var answer = UnsavedChoice.Cancel;
        var window = Window();
        window.AskAboutChanges = _ => throw new InvalidOperationException("Several pages are asked about at once.");
        window.AskAboutAllChanges = names =>
        {
            asked.Add(names);
            return Task.FromResult(answer);
        };
        window.Show();
        await window.OpenAsync(index);
        window.Editor.Document.Insert(0, "1");
        await window.OpenAsync(about);
        window.Editor.Document.Insert(0, "2");

        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([["index.html", "about.html"]], asked);
        Assert.True(window.IsVisible);

        answer = UnsavedChoice.Save;
        window.Close();
        TestApp.RunUntil(() => !window.IsVisible, Limit);
        Assert.Equal("1<p>Home</p>", await File.ReadAllTextAsync(index));
        Assert.Equal("2<p>About</p>", await File.ReadAllTextAsync(about));
    });

    [Fact]
    public void SavingAsAFileOpenInAnotherTabIsRefused() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var window = Window();
        await window.OpenAsync(index);
        await window.NewPageAsync();
        window.Editor.Document.Insert(0, "mine");

        Assert.False(await window.SaveAsAsync(index));

        Assert.Equal("<p>Home</p>", await File.ReadAllTextAsync(index));
        Assert.True(window.StatusIsProblem);
        Assert.True(window.Page.IsUntitled);
    });

    [Fact]
    public void ASaveAsFinishedAfterSwitchingNamesTheTabItWasFor() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window();
        var saving = window.ActiveTab;
        await window.NewPageAsync();
        var other = window.ActiveTab;
        window.ShowChosenTab(saving);

        var saved = window.SaveAsAsync(Path.Combine(folder.Path, "home.html"));
        window.ShowChosenTab(other);
        Assert.True(await saved);

        Assert.Equal("home.html", saving.Page.FileName);
        Assert.Same(other, window.ActiveTab);
        Assert.Equal(Words.Get(TextKeys.TitlePage, Words.Get(TextKeys.PageUntitledNumbered, 2)), window.Title);
        Assert.Equal(["home.html", Words.Get(TextKeys.PageUntitledNumbered, 2)], Names(window));
    });

    [Fact]
    public void TheTabShownIsKeptInSightWhenTheyDontAllFit() => TestApp.Run(async () =>
    {
        MainWindow window = new() { Width = 1100 };
        window.Show();
        var first = window.ActiveTab;
        for (var i = 0; i < 5; i++)
            await window.NewPageAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.PageTabs.IsInSight(window.ActiveTab));

        // Narrower, so they no longer fit.
        window.Width = 640;
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.PageTabs.IsInSight(first));
        Assert.True(window.PageTabs.IsInSight(window.ActiveTab));

        // And another, past the edge.
        await window.NewPageAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.PageTabs.IsInSight(window.ActiveTab));

        // To the far end and back, when nothing changes size.
        var last = window.ActiveTab;
        window.PageTabs.Choose?.Invoke(first);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(first, window.ActiveTab);
        Assert.True(window.PageTabs.IsInSight(first));
        window.PageTabs.Choose?.Invoke(last);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.PageTabs.IsInSight(last));
    });
}
