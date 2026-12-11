using Avalonia.Threading;
using OmniPage.Core.Pages;
using OmniPage.Gui.Menus;

namespace OmniPage.Gui.Tests;

/// <summary>The window's pages: opening, saving, and never losing unsaved work.</summary>
public sealed class PageTests
{
    // A window whose questions are answered by the test: no file is chosen and changes are kept, unless it says.
    private static MainWindow Window(UnsavedChoice answer = UnsavedChoice.Cancel, string? saveTo = null, string? open = null)
    {
        MainWindow window = new()
        {
            AskAboutChanges = _ => Task.FromResult(answer),
            AskWhereToSave = () => Task.FromResult(saveTo),
            AskWhatToOpen = () => Task.FromResult(open),
        };
        return window;
    }

    private static void Type(MainWindow window, string text) => window.Editor.Document.Insert(window.Editor.Document.TextLength, text);

    [Fact]
    public void OpeningShowsTheTextAndNamesTheWindow() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("about.html", "<p>About</p>");
        var window = Window();

        Assert.True(await window.OpenAsync(path));

        Assert.Equal("<p>About</p>", window.Text);
        Assert.Equal(Words.Get(TextKeys.TitlePage, "about.html"), window.Title);
        Assert.Equal(Words.Get(TextKeys.StatusOpened, "about.html"), window.StatusText);
        Assert.False(window.StatusIsProblem);
        Assert.False(window.Editor.CanUndo);
    });

    [Fact]
    public void APageNotInUtf8SaysWhatItsWrittenIn() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("old.html", [.. "<p>Caf"u8, 0xE9, .. "</p>"u8]);
        var window = Window();

        await window.OpenAsync(path);

        Assert.Equal("<p>Café</p>", window.Text);
        Assert.Equal(Words.Get(TextKeys.StatusOpenedEncoding, "old.html", PageEncoding.Windows1252), window.StatusText);
    });

    [Fact]
    public void APageThatCantBeOpenedSaysWhyAndLeavesTheOpenOneAlone() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window();
        Type(window, "<p>kept</p>");
        var before = window.Text;

        Assert.False(await window.OpenAsync(Path.Combine(folder.Path, "gone.html")));

        Assert.True(window.StatusIsProblem);
        Assert.Equal(Words.Get(TextKeys.PageMissing, Path.Combine(folder.Path, "gone.html")), window.StatusText);
        Assert.Equal(before, window.Text);
        Assert.True(window.Page.IsUntitled);
    });

    [Fact]
    public void EditingMarksTheTitleAndUndoTakesItBack() => TestApp.Run(() =>
    {
        var window = Window();

        Type(window, "<p>more</p>");

        Assert.True(window.HasUnsavedChanges);
        Assert.Equal(Words.Get(TextKeys.TitlePageEdited, Words.Get(TextKeys.PageUntitled)), window.Title);

        window.Editor.Undo();

        Assert.False(window.HasUnsavedChanges);
        Assert.Equal(Words.Get(TextKeys.TitlePage, Words.Get(TextKeys.PageUntitled)), window.Title);
    });

    [Fact]
    public void SavingWritesTheTextExactly() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("index.html", "<p>old</p>\r\n");
        var window = Window();
        await window.OpenAsync(path);
        window.Editor.Text = "<p>new</p>\r\n<p>and more</p>\n";

        Assert.True(await window.SaveAsync());

        Assert.Equal("<p>new</p>\r\n<p>and more</p>\n", await File.ReadAllTextAsync(path));
        Assert.False(window.HasUnsavedChanges);
        Assert.Equal(Words.Get(TextKeys.StatusSaved, "index.html"), window.StatusText);
        Assert.Equal(Words.Get(TextKeys.TitlePage, "index.html"), window.Title);
    });

    [Fact]
    public void EditingAfterASaveMarksTheTitleAgain() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("index.html", "<p>old</p>");
        var window = Window();
        await window.OpenAsync(path);
        Type(window, "<p>one</p>");
        await window.SaveAsync();

        Type(window, "<p>two</p>");

        Assert.Equal(Words.Get(TextKeys.TitlePageEdited, "index.html"), window.Title);
        var save = AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuFile), Words.Get(TextKeys.ItemSave));
        Assert.True(save?.IsEnabled?.Invoke());
    });

    [Fact]
    public void AFailedSaveSaysWhyAndKeepsTheChanges() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("old.html", [.. "<p>Caf"u8, 0xE9, .. "</p>"u8]);
        var window = Window();
        await window.OpenAsync(path);
        Type(window, "<p>日本</p>");

        Assert.False(await window.SaveAsync());

        Assert.True(window.StatusIsProblem);
        Assert.Equal(Words.Get(TextKeys.PageUnencodable, "old.html", PageEncoding.Windows1252, "日", "&#x65E5;"), window.StatusText);
        Assert.True(window.HasUnsavedChanges);
        Assert.Equal([.. "<p>Caf"u8, 0xE9, .. "</p>"u8], await File.ReadAllBytesAsync(path));
    });

    [Fact]
    public void SavingANewPageAsksWhereAndAddsHtml() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var window = Window(saveTo: Path.Combine(folder.Path, "home"));

        Assert.True(await window.SaveAsync());

        var path = Path.Combine(folder.Path, "home.html");
        Assert.Equal(PageDocument.BlankPage, await File.ReadAllTextAsync(path));
        Assert.Equal(Path.GetFullPath(path), window.Page.Path);
        Assert.Equal(Words.Get(TextKeys.TitlePage, "home.html"), window.Title);
    });

    [Fact]
    public void NotChoosingWhereToSaveIsntSaving() => TestApp.Run(async () =>
    {
        var window = Window(saveTo: null);
        Type(window, "<p>x</p>");

        Assert.False(await window.SaveAsync());

        Assert.True(window.Page.IsUntitled);
        Assert.True(window.HasUnsavedChanges);
    });

    [Fact]
    public void KeepingUnsavedChangesStopsANewPage() => TestApp.Run(async () =>
    {
        var window = Window(UnsavedChoice.Cancel);
        Type(window, "<p>work</p>");
        var before = window.Text;

        Assert.False(await window.NewPageAsync());

        Assert.Equal(before, window.Text);
        Assert.True(window.HasUnsavedChanges);
    });

    [Fact]
    public void LettingChangesGoStartsANewPage() => TestApp.Run(async () =>
    {
        var window = Window(UnsavedChoice.DontSave);
        Type(window, "<p>work</p>");

        Assert.True(await window.NewPageAsync());

        Assert.Equal(PageDocument.BlankPage, window.Text);
        Assert.False(window.HasUnsavedChanges);
        Assert.False(window.Editor.CanUndo);
    });

    [Fact]
    public void SavingFirstWritesTheChangesThenGoesOn() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("index.html", "<p>old</p>");
        var next = folder.File("next.html", "<p>next</p>");
        var window = Window(UnsavedChoice.Save, open: next);
        await window.OpenAsync(path);
        window.Editor.Text = "<p>changed</p>";

        var open = AppMenu.Find(window.Menus, Words.Get(TextKeys.MenuFile), Words.Get(TextKeys.ItemOpen));
        Assert.NotNull(open);
        open.Run();
        TestApp.RunUntil(() => window.Page.FileName == "next.html", TimeSpan.FromSeconds(10));

        Assert.Equal("<p>changed</p>", await File.ReadAllTextAsync(path));
        Assert.Equal("<p>next</p>", window.Text);
    });

    [Fact]
    public void ClosingWithUnsavedChangesAsksAndKeepsTheWindowWhenTheyreKept() => TestApp.Run(() =>
    {
        var asked = 0;
        var window = Window();
        window.AskAboutChanges = _ =>
        {
            asked++;
            return Task.FromResult(UnsavedChoice.Cancel);
        };
        window.Show();
        Type(window, "<p>work</p>");

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, asked);
        Assert.True(window.IsVisible);
        Assert.True(window.HasUnsavedChanges);
        window.AskAboutChanges = _ => Task.FromResult(UnsavedChoice.DontSave);
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible);
    });

    [Fact]
    public void ALaterOpenWinsOverAnEarlierOne() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var first = folder.File("first.html", "<p>first</p>");
        var second = folder.File("second.html", "<p>second</p>");
        var window = Window();

        var opening = window.OpenAsync(first);
        var later = window.OpenAsync(second);
        var shown = await Task.WhenAll(opening, later);

        Assert.Equal([false, true], shown);
        Assert.Equal("<p>second</p>", window.Text);
    });

    [Fact]
    public void TypingWhileAPageIsReadKeepsTheTyping() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var path = folder.File("page.html", "<p>page</p>");
        var window = Window();

        var opening = window.OpenAsync(path);
        Type(window, "<p>typed</p>");

        Assert.False(await opening);
        Assert.EndsWith("<p>typed</p>", window.Text, StringComparison.Ordinal);
        Assert.Equal(Words.Get(TextKeys.StatusOpenStopped, "page.html"), window.StatusText);
    });

    [Theory]
    [InlineData(PageFileProblem.Missing)]
    [InlineData(PageFileProblem.Unreadable)]
    [InlineData(PageFileProblem.TooLarge)]
    [InlineData(PageFileProblem.NotText)]
    [InlineData(PageFileProblem.Unwritable)]
    public void EveryProblemIsPutInWords(PageFileProblem problem)
    {
        var said = MainWindow.Describe(new PageFileException(problem, "/site/index.html", new IOException("disk full")));

        Assert.DoesNotContain(said, typeof(TextKeys).GetFields().Select(field => field.GetRawConstantValue()).OfType<string>());
        Assert.Contains(problem == PageFileProblem.Missing ? "/site/index.html" : "index.html", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "index.html" }, "index.html")]
    [InlineData(new[] { "-psn_0_12345", "site/about.html" }, "site/about.html")]
    [InlineData(new[] { "", "  ", "a.html", "b.html" }, "a.html")]
    public void TheCommandLineNamesThePageToOpen(string[] arguments, string? page)
    {
        Assert.Equal(page, StartupArguments.PagePath(arguments));
    }
}
