using Nuvo.Core.Pages;

namespace Nuvo.Core.Tests;

/// <summary><see cref="SiteFolder"/>: paths compared as the file system compares them.</summary>
public sealed class SiteFolderTests
{
    [Fact]
    public void APathIsItself() => Assert.True(SiteFolder.SamePath("/sites/a/index.html", "/sites/a/index.html"));

    [Fact]
    public void CaseCountsOnlyOnLinux() =>
        Assert.Equal(!OperatingSystem.IsLinux(), SiteFolder.SamePath("/sites/a/Index.html", "/sites/a/index.html"));

    [Theory]
    [InlineData(null, "/a.html")]
    [InlineData("/a.html", null)]
    [InlineData(null, null)]
    [InlineData("/a.html", "/b.html")]
    public void NothingAndOtherPathsAreNotTheSame(string? first, string? second) =>
        Assert.False(SiteFolder.SamePath(first, second));
}
