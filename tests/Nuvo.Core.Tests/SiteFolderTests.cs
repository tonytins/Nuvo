using Nuvo.Core.Pages;

namespace Nuvo.Core.Tests;

/// <summary><see cref="SiteFolder"/>: the files beside a page.</summary>
public sealed class SiteFolderTests
{
    private static void Write(TemporaryFolder folder, string relative)
    {
        var path = Path.Combine(folder.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }

    private static string[] Rows(SiteListing listing) =>
        [.. listing.Files.Select(file => new string(' ', file.Depth * 2) + file.Name + (file.IsFolder ? "/" : ""))];

    [Fact]
    public void FoldersComeFirstEachFollowedByWhatsInIt()
    {
        using TemporaryFolder site = new();
        Write(site, "index.html");
        Write(site, "about.html");
        Write(site, "css/core/core.css");
        Write(site, "css/site.css");
        Write(site, "img/logo.png");

        var listing = SiteFolder.List(site.Path);

        Assert.Equal(
            ["css/", "  core/", "    core.css", "  site.css", "img/", "  logo.png", "about.html", "index.html"],
            Rows(listing));
        Assert.False(listing.IsCut);
        Assert.Equal(Path.GetFullPath(site.Path), listing.Folder);
    }

    [Fact]
    public void PagesAreMarkedByTheirExtension()
    {
        using TemporaryFolder site = new();
        Write(site, "a.html");
        Write(site, "b.HTM");
        Write(site, "c.xhtml");
        Write(site, "d.css");
        Write(site, "e");

        var listing = SiteFolder.List(site.Path);

        Assert.Equal([true, true, true, false, false], listing.Files.Select(file => file.IsPage));
    }

    [Fact]
    public void NamesStartingWithADotAreLeftOut()
    {
        using TemporaryFolder site = new();
        Write(site, ".git/HEAD");
        Write(site, ".DS_Store");
        Write(site, "index.html");

        Assert.Equal(["index.html"], Rows(SiteFolder.List(site.Path)));
    }

    [Fact]
    public void ABigFolderIsCutAtTheLimitAndSaysSo()
    {
        using TemporaryFolder site = new();
        for (var i = 0; i < 5; i++)
            Write(site, $"page{i}.html");

        var listing = SiteFolder.List(site.Path, maximumFiles: 3);

        Assert.Equal(3, listing.Files.Count);
        Assert.True(listing.IsCut);
        Assert.False(SiteFolder.List(site.Path, maximumFiles: 5).IsCut);
    }

    [Fact]
    public void DeepFoldersStopAtTheDepthLimit()
    {
        using TemporaryFolder site = new();
        var deep = string.Join('/', Enumerable.Range(0, SiteFolder.MaximumDepth + 3).Select(i => $"d{i}"));
        Write(site, deep + "/bottom.html");

        var listing = SiteFolder.List(site.Path);

        Assert.Equal(SiteFolder.MaximumDepth, listing.Files.Max(file => file.Depth));
        Assert.DoesNotContain(listing.Files, file => file.Name == "bottom.html");
    }

    [Fact]
    public void ALinkToAFolderIsListedButNotWalkedIntoSoItCantLoop()
    {
        using TemporaryFolder site = new();
        Write(site, "index.html");
        Directory.CreateSymbolicLink(Path.Combine(site.Path, "loop"), site.Path);

        var listing = SiteFolder.List(site.Path);

        Assert.Equal(["index.html", "loop/"], Rows(listing).Order());
    }

    [Fact]
    public void AFolderInsideThatCantBeReadIsMarkedAndTheRestListed()
    {
        if (OperatingSystem.IsWindows())
            return;
        using TemporaryFolder site = new();
        Write(site, "locked/secret.html");
        Write(site, "index.html");
        var locked = Path.Combine(site.Path, "locked");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var listing = SiteFolder.List(site.Path);

            Assert.Equal(["locked/", "index.html"], Rows(listing));
            Assert.True(listing.Files[0].IsUnreadable);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void AMissingFolderIsReported()
    {
        using TemporaryFolder site = new();
        var missing = Path.Combine(site.Path, "gone");

        var failure = Assert.Throws<SiteFolderException>(() => SiteFolder.List(missing));

        Assert.Equal(missing, failure.Folder);
    }
}
