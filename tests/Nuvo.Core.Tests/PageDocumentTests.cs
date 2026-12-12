using Nuvo.Core.Editing;
using Nuvo.Core.Pages;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary><see cref="PageDocument"/>: opening pages, and saving them without losing anything.</summary>
public sealed class PageDocumentTests
{
    [Fact]
    public async Task OpeningReadsTheTextAndRemembersTheEncoding()
    {
        using TemporaryFolder folder = new();
        var path = folder.File("index.html", [0xEF, 0xBB, 0xBF, .. "<p>Hi</p>"u8]);

        var page = await PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("<p>Hi</p>", page.SavedText);
        Assert.Same(PageEncoding.Utf8WithByteOrderMark, page.Encoding);
        Assert.Equal(Path.GetFullPath(path), page.Path);
        Assert.Equal("index.html", page.FileName);
        Assert.False(page.IsUntitled);
    }

    [Fact]
    public async Task OpeningAndSavingUnchangedGivesTheSameBytes()
    {
        using TemporaryFolder folder = new();
        // Windows-1252, a mark-free encoding, mixed line endings, and no newline at the end: all kept.
        byte[] bytes = [.. "<p>Caf"u8, 0xE9, .. "</p>\r\n<p>two</p>\n<p>three</p>\r<!-- end -->"u8];
        var path = folder.File("old.htm", bytes);
        var page = await PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await page.SaveAsync(page.SavedText, TestContext.Current.CancellationToken);

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SavingWritesTheTextExactlyAndLeavesNothingBehind()
    {
        using TemporaryFolder folder = new();
        var path = folder.File("index.html", "<p>old</p>"u8.ToArray());
        var page = await PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await page.SaveAsync("<p>new</p>\n", TestContext.Current.CancellationToken);

        Assert.Equal("<p>new</p>\n"u8.ToArray(), await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal("<p>new</p>\n", page.SavedText);
        Assert.Equal(["index.html"], folder.Names());
    }

    [Fact]
    public async Task TextTheEncodingCantHoldIsntSavedAndTheFileIsUntouched()
    {
        using TemporaryFolder folder = new();
        byte[] bytes = [.. "<p>Caf"u8, 0xE9, .. "</p>"u8];
        var path = folder.File("old.html", bytes);
        var page = await PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        var failure = await Assert.ThrowsAsync<PageFileException>(() => page.SaveAsync("<p>日本</p>", TestContext.Current.CancellationToken));

        Assert.Equal(PageFileProblem.Unencodable, failure.Problem);
        Assert.IsType<UnencodableTextException>(failure.InnerException);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal("<p>Café</p>", page.SavedText);
        Assert.Equal(["old.html"], folder.Names());
    }

    [Fact]
    public async Task AFailedSaveLeavesTheFileAsItWas()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix permissions make the folder unwritable.");
            return;
        }

        using TemporaryFolder folder = new();
        var path = folder.File("index.html", "<p>old</p>"u8.ToArray());
        var page = await PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        File.SetUnixFileMode(folder.Path, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        var failure = await Assert.ThrowsAsync<PageFileException>(() => page.SaveAsync("<p>new</p>", TestContext.Current.CancellationToken));

        Assert.Equal(PageFileProblem.Unwritable, failure.Problem);
        Assert.Equal("<p>old</p>"u8.ToArray(), await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal("<p>old</p>", page.SavedText);
    }

    [Fact]
    public async Task SavingKeepsTheFilesPermissions()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix permissions.");
            return;
        }

        using TemporaryFolder folder = new();
        var path = folder.File("private.html", "<p>old</p>"u8.ToArray());
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var page = await PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);

        await page.SaveAsync("<p>new</p>", TestContext.Current.CancellationToken);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    [Fact]
    public async Task SavingThroughALinkReplacesTheFileNotTheLink()
    {
        using TemporaryFolder folder = new();
        var real = folder.File("real.html", "<p>old</p>"u8.ToArray());
        var link = Path.Combine(folder.Path, "link.html");
        try
        {
            File.CreateSymbolicLink(link, real);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Links can't be made here: {exception.Message}");
        }

        var page = await PageDocument.OpenAsync(link, cancellationToken: TestContext.Current.CancellationToken);
        await page.SaveAsync("<p>new</p>", TestContext.Current.CancellationToken);

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Equal("<p>new</p>", await File.ReadAllTextAsync(real, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SaveAsWritesANewFileInTheSameEncoding()
    {
        using TemporaryFolder folder = new();
        var path = folder.File("old.html", [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("<p>é</p>")]);
        var page = await PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        var copy = Path.Combine(folder.Path, "copy.html");

        var saved = await page.SaveAsAsync(copy, "<p>é!</p>", TestContext.Current.CancellationToken);

        Assert.Equal(Path.GetFullPath(copy), saved.Path);
        Assert.Same(PageEncoding.Utf16LittleEndian, saved.Encoding);
        Assert.Equal([0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("<p>é!</p>")], await File.ReadAllBytesAsync(copy, TestContext.Current.CancellationToken));
        // The page it came from is unchanged, file and all.
        Assert.Equal("<p>é</p>", page.SavedText);
    }

    [Fact]
    public async Task AnUntitledPageIsSavedWithSaveAsInUtf8()
    {
        using TemporaryFolder folder = new();
        var page = PageDocument.Untitled();

        await Assert.ThrowsAsync<InvalidOperationException>(() => page.SaveAsync("<p>x</p>", TestContext.Current.CancellationToken));
        var saved = await page.SaveAsAsync(Path.Combine(folder.Path, "new.html"), page.SavedText, TestContext.Current.CancellationToken);

        Assert.True(page.IsUntitled);
        Assert.Same(PageEncoding.Utf8, saved.Encoding);
        Assert.Equal(PageDocument.BlankPage, await File.ReadAllTextAsync(Path.Combine(folder.Path, "new.html"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheBlankPageIsAWholeDocument()
    {
        Assert.StartsWith("<!DOCTYPE html>\n", PageDocument.BlankPage, StringComparison.Ordinal);
        Assert.EndsWith("</html>\n", PageDocument.BlankPage, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBlankPageHasAParagraphToTypeIn()
    {
        var structure = PageStructure.Read(PageDocument.BlankPage);

        Assert.Empty(structure.Warnings);
        Assert.Contains(structure.Elements, element => element.Name == "p");
        Assert.StartsWith("&nbsp;</p>", PageDocument.BlankPage[PageDocument.BlankPageCaret..], StringComparison.Ordinal);
        var typed = TypingEdits.Type(structure, PageDocument.BlankPageCaret, PageDocument.BlankPageCaret, "Hi");
        Assert.Contains("<p>Hi</p>", typed.Edit.ApplyTo(PageDocument.BlankPage), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMissingFileSaysSo()
    {
        using TemporaryFolder folder = new();

        var failure = await Assert.ThrowsAsync<PageFileException>(() =>
            PageDocument.OpenAsync(Path.Combine(folder.Path, "gone.html"), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(PageFileProblem.Missing, failure.Problem);
        Assert.Equal("gone.html", failure.Name);
    }

    [Fact]
    public async Task AFolderIsntAPage()
    {
        using TemporaryFolder folder = new();

        var failure = await Assert.ThrowsAsync<PageFileException>(() => PageDocument.OpenAsync(folder.Path, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(PageFileProblem.NotText, failure.Problem);
    }

    [Fact]
    public async Task AFileOverTheLimitIsntRead()
    {
        using TemporaryFolder folder = new();
        var path = folder.File("big.html", new byte[101]);

        var failure = await Assert.ThrowsAsync<PageFileException>(() => PageDocument.OpenAsync(path, maximumSize: 100, TestContext.Current.CancellationToken));

        Assert.Equal(PageFileProblem.TooLarge, failure.Problem);
    }

    [Fact]
    public async Task AFileAtTheLimitIsRead()
    {
        using TemporaryFolder folder = new();
        var path = folder.File("full.html", [.. Enumerable.Repeat((byte)'a', 100)]);

        var page = await PageDocument.OpenAsync(path, maximumSize: 100, TestContext.Current.CancellationToken);

        Assert.Equal(100, page.SavedText.Length);
    }

    [Fact]
    public async Task ABinaryFileIsntAPage()
    {
        using TemporaryFolder folder = new();
        var path = folder.File("picture.png", [0x89, .. "PNG"u8, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D]);

        var failure = await Assert.ThrowsAsync<PageFileException>(() => PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(PageFileProblem.NotText, failure.Problem);
    }

    [Fact]
    public async Task AnUnreadableFileSaysSo()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix permissions make the file unreadable.");
            return;
        }

        Assert.SkipWhen(Environment.UserName == "root", "Root reads any file.");
        using TemporaryFolder folder = new();
        var path = folder.File("locked.html", "<p>x</p>"u8.ToArray());
        File.SetUnixFileMode(path, UnixFileMode.None);

        var failure = await Assert.ThrowsAsync<PageFileException>(() => PageDocument.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(PageFileProblem.Unreadable, failure.Problem);
        Assert.NotNull(failure.InnerException);
    }

    [Theory]
    [InlineData("about", "about.html")]
    [InlineData("about.htm", "about.htm")]
    [InlineData("notes.txt", "notes.txt")]
    public void SaveAsAddsHtmlOnlyToANameWithoutAnExtension(string named, string saved)
    {
        Assert.Equal(saved, PageDocument.WithHtmlExtension(named));
    }
}
