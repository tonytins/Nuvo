using System.Text;
using OmniPage.Core.Design;

namespace OmniPage.Core.Tests;

/// <summary><see cref="PageResources"/>: a page's files, found beside it, and never fetched from the web.</summary>
public sealed class PageResourcesTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "site");

    [Theory]
    [InlineData("style.css", "style.css")]
    [InlineData("css/site.css", "css/site.css")]
    [InlineData("  images/a.png  ", "images/a.png")]
    [InlineData("my%20picture.png", "my picture.png")]
    [InlineData("style.css?v=2", "style.css")]
    [InlineData("page.css#top", "page.css")]
    [InlineData("../shared/a.css", "../shared/a.css")]
    public void ARelativeReferenceIsBesideThePage(string reference, string expected) =>
        Assert.Equal(Path.GetFullPath(Path.Combine(Folder, expected)), PageResources.Find(Folder, reference));

    [Theory]
    [InlineData("http://example.com/a.css")]
    [InlineData("https://example.com/a.png")]
    [InlineData("//example.com/a.png")]
    [InlineData("/images/a.png")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("?only=query")]
    public void OtherReferencesFindNothing(string? reference) => Assert.Null(PageResources.Find(Folder, reference));

    [Fact]
    public void AFileAddressIsUsedWherever()
    {
        var path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "elsewhere", "a b.css"));

        Assert.Equal(path, PageResources.Find(Folder, new Uri(path).AbsoluteUri));
        Assert.Equal(path, PageResources.Find(null, new Uri(path).AbsoluteUri));
    }

    [Fact]
    public void AnUntitledPageFindsNothingRelative() => Assert.Null(PageResources.Find(null, "style.css"));

    [Fact]
    public async Task AStylesheetIsReadInItsEncoding()
    {
        using TemporaryFolder folder = new();
        var path = Path.Combine(folder.Path, "a.css");
        await File.WriteAllBytesAsync(path, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("p::before { content: \"é\" }")], TestContext.Current.CancellationToken);

        Assert.Equal("p::before { content: \"é\" }", await PageResources.ReadStylesheetAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhatCantBeReadGivesNothing()
    {
        using TemporaryFolder folder = new();
        var large = Path.Combine(folder.Path, "large.css");
        await File.WriteAllBytesAsync(large, new byte[PageResources.MaximumStylesheetSize + 1], TestContext.Current.CancellationToken);
        var binary = Path.Combine(folder.Path, "binary.css");
        await File.WriteAllBytesAsync(binary, [0x50, 0x00, 0x4B], TestContext.Current.CancellationToken);

        Assert.Null(await PageResources.ReadStylesheetAsync(Path.Combine(folder.Path, "missing.css"), TestContext.Current.CancellationToken));
        Assert.Null(await PageResources.ReadStylesheetAsync(large, TestContext.Current.CancellationToken));
        Assert.Null(await PageResources.ReadStylesheetAsync(binary, TestContext.Current.CancellationToken));
        Assert.Null(await PageResources.ReadStylesheetAsync(folder.Path, TestContext.Current.CancellationToken));
        Assert.Null(await PageResources.ReadAsync(large, 10, TestContext.Current.CancellationToken));
    }
}
