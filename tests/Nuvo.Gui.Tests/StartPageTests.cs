using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nuvo.Core.Pages;
using Nuvo.Core.Settings;
using Nuvo.Core.Structure;
using Nuvo.Gui.Menus;

namespace Nuvo.Gui.Tests;

/// <summary>The start page: when it shows, what it offers, and what's turned off while it's showing.</summary>
public sealed class StartPageTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    // A window with settings of its own, so ticking "Don't show again" reaches no other test.
    private static MainWindow Window(string settingsPath) =>
        new(PageStructure.Read, new FakeRenderer().RenderAsync, settingsPath)
        {
            AskAboutChanges = _ => Task.FromResult(UnsavedChoice.Cancel),
        };

    private static string Settings(TemporaryFolder folder, bool showAtStartup, params string[] recent)
    {
        NuvoSettings settings = new() { ShowStartPage = showAtStartup };
        foreach (var page in recent.Reverse())
            settings.Remember(page);
        var path = Path.Combine(folder.Path, "settings.xml");
        NuvoSettings.Save(path, settings.ToBytes());
        return path;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static MenuCommand Item(MainWindow window, string key) =>
        window.Menus.SelectMany(group => group.Entries).OfType<MenuCommand>().Single(item => item.Title == Words.Get(key));

    private static bool IsEnabled(MenuCommand item) => item.IsEnabled?.Invoke() ?? true;

    // File > Open Recent, as the menus are now: they're built again as the recent pages change.
    private static IReadOnlyList<MenuEntry> OpenRecent(MainWindow window) =>
        window.Menus.SelectMany(group => group.Entries).OfType<AppMenuGroup>()
            .Single(group => group.Title == Words.Get(TextKeys.ItemOpenRecent)).Entries;

    // A recent page's right-click menu item, by its words' key.
    private static MenuItem RecentMenuItem(Button page, string key) =>
        page.ContextMenu?.Items.OfType<MenuItem>().Single(item => item.Header as string == Words.Get(key))
        ?? throw new InvalidOperationException("The recent page has no right-click menu.");

    [Fact]
    public void StartingWithNoPageShowsTheStartPageAlone() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window(Settings(folder, showAtStartup: true));

        window.BeginOnStartPage();
        await window.SettingsSettledAsync();

        Assert.Equal([Words.Get(TextKeys.TabStart)], window.PageTabs.Names);
        Assert.True(window.StartView.IsVisible);
        Assert.False(window.Panes.IsVisible);
        Assert.Equal(Words.Get(TextKeys.AppName), window.Title);
    });

    [Fact]
    public void WithDontShowAgainTickedNuvoStartsOnANewPage() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window(Settings(folder, showAtStartup: false));

        window.BeginOnStartPage();
        await window.SettingsSettledAsync();
        TestApp.RunUntil(() => !window.ActiveTab.IsStart, Limit);

        Assert.Equal([Words.Get(TextKeys.PageUntitled)], window.PageTabs.Names);
        Assert.Equal(PageDocument.BlankPage, window.Text);
    });

    [Fact]
    public void WhatWorksOnAPageIsTurnedOffOnTheStartPage() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window(Settings(folder, showAtStartup: true));
        window.Show();
        window.BeginOnStartPage();

        Assert.False(window.Common.IsEnabled);
        Assert.False(window.DesignToggle.IsEnabled);
        Assert.False(window.BottomSide.IsVisible);
        Assert.True(window.Editor.IsReadOnly);
        Assert.False(IsEnabled(Item(window, TextKeys.ItemSave)));
        Assert.False(IsEnabled(Item(window, TextKeys.ItemSaveAs)));
        Assert.False(IsEnabled(Item(window, TextKeys.ItemStrong)));
        Assert.False(window.WarningCount.IsVisible);
        Assert.False(window.BottomSide.IsVisible);

        // Keys for the page do nothing.
        window.KeyPress(Key.B, RawInputModifiers.Control, PhysicalKey.B, null);
        // An edit waits for the page to be read; let the reading come.
        TestApp.RunUntil(() => window.StructureIsCurrent, Limit);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.False(await window.SaveAsync());
        Assert.Equal("", window.Text);
        Assert.False(window.StatusIsProblem);

        // A page brings it all back.
        await window.NewPageAsync();
        Assert.True(window.Common.IsEnabled);
        Assert.True(window.DesignToggle.IsEnabled);
        Assert.True(window.Panes.IsVisible);
        Assert.False(window.StartView.IsVisible);
        Assert.False(window.Editor.IsReadOnly);
        Assert.True(IsEnabled(Item(window, TextKeys.ItemSaveAs)));
    });

    [Fact]
    public void TheRecentPagesAreListedNewestFirstAndOneThatsGoneIsDimmed() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var gone = Path.Combine(folder.Path, "gone.html");
        var about = folder.File("about.html", "<p>About</p>");
        var window = Window(Settings(folder, showAtStartup: true, about, gone, index));

        window.BeginOnStartPage();
        await window.SettingsSettledAsync();
        TestApp.RunUntil(() => window.StartView.RecentButtons.Any(button => button.Classes.Contains("missing")), Limit);

        var buttons = window.StartView.RecentButtons;
        // Each says its path; the one that's gone says it isn't there.
        Assert.Equal([about, Words.Get(TextKeys.PageMissing, gone), index], buttons.Select(button => ToolTip.GetTip(button) as string));
        Assert.Equal([false, true, false], buttons.Select(button => button.Classes.Contains("missing")));
    });

    [Fact]
    public void ARecentPageOpensInTheStartPagesPlace() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var window = Window(Settings(folder, showAtStartup: true, index));
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();

        Click(window.StartView.RecentButtons[0]);
        TestApp.RunUntil(() => window.Page.Path == index, Limit);

        Assert.Equal(["index.html"], window.PageTabs.Names);
        Assert.False(window.StartView.IsVisible);
        await window.SettingsSettledAsync();
    });

    [Fact]
    public void ARecentPageThatsGoneIsSaidAndForgotten() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var gone = Path.Combine(folder.Path, "gone.html");
        var settingsPath = Settings(folder, showAtStartup: true, gone, index);
        var window = Window(settingsPath);
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();

        Assert.False(await window.OpenAsync(gone));
        await window.SettingsSettledAsync();

        Assert.Equal(Words.Get(TextKeys.PageMissing, gone), window.StatusText);
        Assert.True(window.ActiveTab.IsStart);
        Assert.Equal([index], window.RecentPages);
        Assert.Single(window.StartView.RecentButtons);
        Assert.Equal([index], NuvoSettings.Read(settingsPath).Settings.RecentPages);
    });

    [Fact]
    public void RemoveFromRecentTakesOnePageOffAndSavesIt() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var settingsPath = Settings(folder, showAtStartup: true, index, about);
        var window = Window(settingsPath);
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();

        RecentMenuItem(window.StartView.RecentButtons[0], TextKeys.StartRemove).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await window.SettingsSettledAsync();

        Assert.Equal([about], window.RecentPages);
        Assert.Single(window.StartView.RecentButtons);
        Assert.Equal([about], NuvoSettings.Read(settingsPath).Settings.RecentPages);
        // Nothing was opened.
        Assert.True(window.ActiveTab.IsStart);
    });

    [Fact]
    public void DeleteTakesTheFocusedPageOffAndTheNextTakesTheKeyboard() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var window = Window(Settings(folder, showAtStartup: true, index, about));
        window.Show();
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();
        // Laid out, as a page someone presses keys on is: until then, the list's buttons aren't in the window, and
        // can't take the keyboard. Without it, this passed only when an earlier test had laid out a window.
        window.UpdateLayout();
        var first = window.StartView.RecentButtons[0];

        // With the settings read, the key takes the page off and moves the keyboard at once. Where the keyboard is
        // is checked straight after, before anything's awaited: meanwhile, another test's window can take it.
        first.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete });
        Assert.True(window.StartView.RecentButtons[0].IsFocused);
        await window.SettingsSettledAsync();
        Assert.Equal([about], window.RecentPages);

        window.StartView.RecentButtons[0].RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Back });
        Assert.True(window.StartView.OpenButton.IsFocused);
        await window.SettingsSettledAsync();
        Assert.Empty(window.RecentPages);
    });

    [Fact]
    public void OpenRecentListsThePagesAndOpensOne() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var window = Window(Settings(folder, showAtStartup: true, about, index));
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();

        var pages = OpenRecent(window).OfType<MenuCommand>().Where(item => item.Title != Words.Get(TextKeys.ItemClearRecent)).ToList();
        Assert.Equal([MainWindow.RecentTitle(about), MainWindow.RecentTitle(index)], pages.Select(item => item.Title));
        Assert.Equal(Words.Get(TextKeys.ItemRecentPage, "about.html", folder.Path), pages[0].Title);

        pages[1].Run();
        TestApp.RunUntil(() => window.Page.Path == index, Limit);
        await window.SettingsSettledAsync();

        // Opening it put it at the top.
        Assert.Equal(MainWindow.RecentTitle(index), OpenRecent(window).OfType<MenuCommand>().First().Title);
    });

    [Fact]
    public void ClearRecentTakesEveryPageOffEverywhere() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var settingsPath = Settings(folder, showAtStartup: true, index, about);
        var window = Window(settingsPath);
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();

        var clear = OpenRecent(window).OfType<MenuCommand>().Single(item => item.Title == Words.Get(TextKeys.ItemClearRecent));
        Assert.True(IsEnabled(clear));
        clear.Run();
        await window.SettingsSettledAsync();

        Assert.Empty(window.RecentPages);
        Assert.Empty(window.StartView.RecentButtons);
        Assert.Empty(NuvoSettings.Read(settingsPath).Settings.RecentPages);
        // The menu is left with Clear Recent alone, turned off.
        var left = Assert.Single(OpenRecent(window));
        Assert.False(IsEnabled(Assert.IsType<MenuCommand>(left)));
    });

    [Fact]
    public void ClearRecentOnTheStartPageTakesEveryPageOff() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var window = Window(Settings(folder, showAtStartup: true, index, about));
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();

        RecentMenuItem(window.StartView.RecentButtons[1], TextKeys.ItemClearRecent).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await window.SettingsSettledAsync();

        Assert.Empty(window.RecentPages);
        Assert.Empty(window.StartView.RecentButtons);
    });

    [Fact]
    public void BlankPageTakesTheStartPagesPlace() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window(Settings(folder, showAtStartup: true));
        window.BeginOnStartPage();

        Click(window.StartView.BlankButton);
        TestApp.RunUntil(() => !window.ActiveTab.IsStart, Limit);

        // The first Untitled page, since the Start tab isn't one.
        Assert.Equal([Words.Get(TextKeys.PageUntitled)], window.PageTabs.Names);
        Assert.Equal(PageDocument.BlankPage, window.Text);
    });

    [Fact]
    public void DontShowAgainIsSaved() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var settingsPath = Settings(folder, showAtStartup: true);
        var window = Window(settingsPath);
        window.BeginOnStartPage();
        await window.SettingsSettledAsync();
        Assert.False(window.StartView.DontShowBox.IsChecked);

        window.StartView.DontShowBox.IsChecked = true;
        TestApp.RunUntil(() => !NuvoSettings.Read(settingsPath).Settings.ShowStartPage, Limit);

        window.StartView.DontShowBox.IsChecked = false;
        TestApp.RunUntil(() => NuvoSettings.Read(settingsPath).Settings.ShowStartPage, Limit);
    });

    [Fact]
    public void ClosingTheLastPageWithDontShowAgainTickedLeavesANewPage() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var window = Window(Settings(folder, showAtStartup: false));
        await window.SettingsSettledAsync();
        await window.OpenAsync(index);

        Assert.True(await window.CloseTabAsync(window.ActiveTab));

        Assert.Equal([Words.Get(TextKeys.PageUntitled)], window.PageTabs.Names);
        Assert.Equal(PageDocument.BlankPage, window.Text);
        await window.SettingsSettledAsync();
    });

    [Fact]
    public void ClosingTheStartPageAloneLeavesANewPage() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window(Settings(folder, showAtStartup: true));
        window.BeginOnStartPage();

        Assert.True(await window.CloseTabAsync(window.ActiveTab));

        Assert.Equal([Words.Get(TextKeys.PageUntitled)], window.PageTabs.Names);
        Assert.False(window.ActiveTab.IsStart);
    });

    [Fact]
    public void ViewStartPageAddsItOnceThenShowsIt() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var index = folder.File("index.html", "<p>Home</p>");
        var window = Window(Settings(folder, showAtStartup: true));
        await window.OpenAsync(index);

        Item(window, TextKeys.ItemStartPage).Run();
        Assert.Equal(["index.html", Words.Get(TextKeys.TabStart)], window.PageTabs.Names);
        Assert.True(window.StartView.IsVisible);

        window.ShowChosenTab(window.Tabs[0]);
        Assert.False(window.StartView.IsVisible);
        Item(window, TextKeys.ItemStartPage).Run();
        Assert.Equal(2, window.Tabs.Count);
        Assert.True(window.ActiveTab.IsStart);

        // A page opened while the Start tab is shown takes its place.
        var about = folder.File("about.html", "<p>About</p>");
        await window.OpenAsync(about);
        Assert.Equal(["index.html", "about.html"], window.PageTabs.Names);
        // Opening saved the settings, in the folder about to be removed.
        await window.SettingsSettledAsync();
    });
}
