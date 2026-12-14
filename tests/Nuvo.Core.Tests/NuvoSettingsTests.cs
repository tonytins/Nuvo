using System.Text;
using Nuvo.Core.Settings;

namespace Nuvo.Core.Tests;

/// <summary><see cref="NuvoSettings"/>: what Nuvo remembers between runs, and never losing a file it can't use.</summary>
public sealed class NuvoSettingsTests
{
    private static string Write(TemporaryFolder folder, string text) => folder.File("settings.xml", Encoding.UTF8.GetBytes(text));

    private static void SaveTo(string path, NuvoSettings settings) => NuvoSettings.Save(path, settings.ToBytes());

    [Fact]
    public void NoFileIsTheDefaults()
    {
        using TemporaryFolder folder = new();

        var (settings, problem) = NuvoSettings.Read(Path.Combine(folder.Path, "settings.xml"));

        Assert.Null(problem);
        Assert.True(settings.ShowStartPage);
        Assert.Empty(settings.RecentPages);
        Assert.True(settings.CanSave);
    }

    [Fact]
    public void WhatsSavedReadsBack()
    {
        using TemporaryFolder folder = new();
        var path = Path.Combine(folder.Path, "Nuvo", "settings.xml");
        NuvoSettings settings = new() { ShowStartPage = false };
        settings.Remember(Path.Combine(folder.Path, "about.html"));
        settings.Remember(Path.Combine(folder.Path, "a & \"b\".html"));

        SaveTo(path, settings);
        var (read, problem) = NuvoSettings.Read(path);

        Assert.Null(problem);
        Assert.False(read.ShowStartPage);
        Assert.Equal([Path.Combine(folder.Path, "a & \"b\".html"), Path.Combine(folder.Path, "about.html")], read.RecentPages);
        // Nothing's left beside it from saving through a temporary file.
        Assert.Equal(["settings.xml"], Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
    }

    [Fact]
    public void RememberingMovesAPageToTheTopAndKeepsTheNewest()
    {
        NuvoSettings settings = new();
        var pages = Enumerable.Range(0, NuvoSettings.MostRecent + 2).Select(index => Path.GetFullPath($"page{index}.html")).ToList();
        foreach (var page in pages)
            settings.Remember(page);

        settings.Remember(pages[5]);

        Assert.Equal(NuvoSettings.MostRecent, settings.RecentPages.Count);
        Assert.Equal(pages[5], settings.RecentPages[0]);
        Assert.Equal(pages[^1], settings.RecentPages[1]);
        Assert.Single(settings.RecentPages, page => page == pages[5]);
        Assert.DoesNotContain(pages[0], settings.RecentPages);
    }

    [Fact]
    public void APathXmlCantHoldIsntRemembered()
    {
        NuvoSettings settings = new();

        Assert.False(settings.Remember(Path.GetFullPath("bad\u0001name.html")));
        Assert.False(settings.Remember("   "));

        Assert.Empty(settings.RecentPages);
        // The rest still saves.
        Assert.NotEmpty(settings.ToBytes());
    }

    [Fact]
    public void ForgettingTakesAPageOff()
    {
        NuvoSettings settings = new();
        var page = Path.GetFullPath("gone.html");
        settings.Remember(page);

        settings.Forget(page);

        Assert.Empty(settings.RecentPages);
    }

    [Theory]
    [InlineData("<Nuvo version=\"1\"><Start", SettingsProblemKind.NotXml)]
    [InlineData("<Roundhouse version=\"1\"/>", SettingsProblemKind.NotNuvo)]
    [InlineData("<Nuvo version=\"2\"/>", SettingsProblemKind.Newer)]
    [InlineData("<Nuvo version=\"one\"/>", SettingsProblemKind.Newer)]
    [InlineData("<!DOCTYPE Nuvo [<!ENTITY a \"aaaa\">]><Nuvo version=\"1\"/>", SettingsProblemKind.NotXml)]
    public void AFileItCantUseIsTheDefaultsAndIsntSavedOver(string text, SettingsProblemKind kind)
    {
        using TemporaryFolder folder = new();
        var path = Write(folder, text);

        var (settings, problem) = NuvoSettings.Read(path);

        Assert.Equal(kind, problem?.Kind);
        Assert.Equal(path, problem?.Path);
        Assert.Empty(settings.RecentPages);
        Assert.False(settings.CanSave);
        Assert.Throws<InvalidOperationException>(() => settings.ToBytes());
    }

    [Fact]
    public void AFileTooLargeIsntRead()
    {
        using TemporaryFolder folder = new();
        var path = folder.File("settings.xml", new byte[NuvoSettings.MaximumSize + 1]);

        var (settings, problem) = NuvoSettings.Read(path);

        Assert.Equal(SettingsProblemKind.TooLarge, problem?.Kind);
        Assert.False(settings.CanSave);
    }

    [Fact]
    public void EntriesItCantUseAreSkippedAndCounted()
    {
        using TemporaryFolder folder = new();
        var page = Path.Combine(folder.Path, "index.html");
        var path = Write(folder, $"""
            <Nuvo version="1">
              <Start showAtStartup="maybe"/>
              <Recent/>
              <Recent path="{page}"/>
              <Recent path="{page}"/>
            </Nuvo>
            """);

        var (settings, problem) = NuvoSettings.Read(path);

        Assert.Equal(SettingsProblemKind.Skipped, problem?.Kind);
        Assert.Equal("2", problem?.Detail);
        Assert.True(settings.ShowStartPage);
        Assert.Equal([page], settings.RecentPages);
        Assert.True(settings.CanSave);
    }

    [Fact]
    public void WhatANewerNuvoAddedIsKept()
    {
        using TemporaryFolder folder = new();
        var page = Path.Combine(folder.Path, "index.html");
        var path = Write(folder, $"""
            <Nuvo version="1" theme="dark">
              <Start showAtStartup="false" layout="wide"/>
              <Recent path="{page}" pinned="true"/>
              <Templates><Template name="Blue Ribbon"/></Templates>
            </Nuvo>
            """);
        var (settings, problem) = NuvoSettings.Read(path);
        Assert.Null(problem);

        settings.Remember(Path.Combine(folder.Path, "about.html"));
        SaveTo(path, settings);
        var saved = File.ReadAllText(path);

        Assert.Contains("theme=\"dark\"", saved, StringComparison.Ordinal);
        Assert.Contains("layout=\"wide\"", saved, StringComparison.Ordinal);
        Assert.Contains("pinned=\"true\"", saved, StringComparison.Ordinal);
        Assert.Contains("<Template name=\"Blue Ribbon\" />", saved, StringComparison.Ordinal);
        var (again, _) = NuvoSettings.Read(path);
        Assert.False(again.ShowStartPage);
        Assert.Equal(2, again.RecentPages.Count);
    }

    [Fact]
    public void ForgettingAllTakesEveryPageOffAndKeepsTheRest()
    {
        using TemporaryFolder folder = new();
        var page = Path.Combine(folder.Path, "index.html");
        var path = Write(folder, $"""
            <Nuvo version="1" theme="dark">
              <Start showAtStartup="false"/>
              <Recent path="{page}" pinned="true"/>
              <Recent path="{Path.Combine(folder.Path, "about.html")}"/>
            </Nuvo>
            """);
        var (settings, _) = NuvoSettings.Read(path);

        settings.ForgetAll();
        // A page remembered again comes back without what a newer Nuvo kept beside it before.
        settings.Remember(page);
        SaveTo(path, settings);
        var saved = File.ReadAllText(path);

        Assert.Equal([page], settings.RecentPages);
        Assert.DoesNotContain("pinned", saved, StringComparison.Ordinal);
        Assert.Contains("theme=\"dark\"", saved, StringComparison.Ordinal);
        Assert.False(NuvoSettings.Read(path).Settings.ShowStartPage);
    }
}
