using Avalonia.Input;
using Avalonia.Interactivity;
using Nuvo.Gui.Files;

namespace Nuvo.Gui.Tests;

/// <summary>The Files group: the files beside the page, and opening pages from it.</summary>
public sealed class FilesTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static MainWindow Window(UnsavedChoice answer = UnsavedChoice.Cancel) => new()
    {
        AskAboutChanges = _ => Task.FromResult(answer),
    };

    private static IReadOnlyList<FileRow> Rows(MainWindow window) =>
        window.FileList.ItemsSource as IReadOnlyList<FileRow> ?? [];

    private static void WaitForRows(MainWindow window, int count) =>
        TestApp.RunUntil(() => Rows(window).Count == count, Limit);

    [Fact]
    public void AnUntitledPageSaysToSaveIt() => TestApp.Run(() =>
    {
        var window = Window();

        Assert.Empty(Rows(window));
        Assert.True(window.FilesNote.IsVisible);
        Assert.Equal(Words.Get(TextKeys.FilesUntitled), window.FilesNote.Text);
        // The left side holds it after the outline and warnings, as the early mock had it.
        Assert.Equal([window.OutlineGroup, window.WarningsGroup, window.FilesGroup], window.Sidebar.Groups);
    });

    [Fact]
    public void OpeningAPageListsItsFolderWithThePageMarked() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var index = site.File("index.html", "<p>Home</p>");
        site.File("about.html", "<p>About</p>");
        Directory.CreateDirectory(Path.Combine(site.Path, "css"));
        site.File("css/site.css", "p {}");
        var window = Window();

        await window.OpenAsync(index);
        WaitForRows(window, 4);

        var rows = Rows(window);
        Assert.Equal(["css", "site.css", "about.html", "index.html"], rows.Select(row => row.Name));
        Assert.Equal([false, false, false, true], rows.Select(row => row.IsOpen));
        Assert.True(rows[1].Indent.Left > rows[0].Indent.Left);
        Assert.False(window.FilesNote.IsVisible);
    });

    [Fact]
    public void APageFromTheListOpens() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var index = site.File("index.html", "<p>Home</p>");
        var about = site.File("about.html", "<p>About</p>");
        var window = Window();
        await window.OpenAsync(index);
        WaitForRows(window, 2);

        Assert.True(await window.OpenFromFilesAsync(about));

        Assert.Equal("<p>About</p>", window.Text);
        TestApp.RunUntil(() => Rows(window).FirstOrDefault(row => row.IsOpen)?.Name == "about.html", Limit);
        Assert.Equal("about.html", Rows(window).Single(row => row.IsOpen).Name);
    });

    [Fact]
    public void EnterOnAPageRowOpensIt() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var index = site.File("index.html", "<p>Home</p>");
        site.File("about.html", "<p>About</p>");
        var window = Window();
        await window.OpenAsync(index);
        WaitForRows(window, 2);

        window.FileList.SelectedIndex = 0;
        window.FileList.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        TestApp.RunUntil(() => window.Text == "<p>About</p>", Limit);

        Assert.Equal("about.html", window.Page.FileName);
    });

    [Fact]
    public void APageFromTheListOpensBesideUnsavedChanges() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var index = site.File("index.html", "<p>Home</p>");
        var about = site.File("about.html", "<p>About</p>");
        var asked = 0;
        var window = Window();
        window.AskAboutChanges = _ =>
        {
            asked++;
            return Task.FromResult(UnsavedChoice.Cancel);
        };
        await window.OpenAsync(index);
        window.Editor.Document.Insert(0, "edited ");

        Assert.True(await window.OpenFromFilesAsync(about));

        Assert.Equal(0, asked);
        Assert.Equal("about.html", window.Page.FileName);
        Assert.Equal("edited <p>Home</p>", window.Tabs[0].Text.Text);
    });

    [Fact]
    public void AFileThatIsntAPageIsRefusedAndThePageStays() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var index = site.File("index.html", "<p>Home</p>");
        var css = site.File("site.css", "p {}");
        var window = Window();
        await window.OpenAsync(index);

        Assert.False(await window.OpenFromFilesAsync(css));

        Assert.True(window.StatusIsProblem);
        Assert.Equal(Words.Get(TextKeys.FilesNotPage, "site.css"), window.StatusText);
        Assert.Equal("<p>Home</p>", window.Text);
    });

    [Fact]
    public void ThePageOpenIsntOpenedAgainSoItsChangesStay() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var index = site.File("index.html", "<p>Home</p>");
        var window = Window();
        await window.OpenAsync(index);
        window.Editor.Document.Insert(0, "edited ");

        Assert.True(await window.OpenFromFilesAsync(index));

        Assert.Equal("edited <p>Home</p>", window.Text);
    });

    [Fact]
    public void SavingAsANewFileListsIt() => TestApp.Run(async () =>
    {
        using TemporaryFolder site = new();
        var index = site.File("index.html", "<p>Home</p>");
        var window = Window();
        await window.OpenAsync(index);
        WaitForRows(window, 1);
        Assert.Equal(Words.Get(TextKeys.FilesEmpty), window.FilesNote.Text);

        await window.SaveAsAsync(Path.Combine(site.Path, "copy.html"));
        WaitForRows(window, 2);

        Assert.Equal("copy.html", Rows(window).Single(row => row.IsOpen).Name);
    });
}
