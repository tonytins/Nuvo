using System.Text.RegularExpressions;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;
using Nuvo.Gui.Logging;

namespace Nuvo.Gui.Tests;

/// <summary>NLog's setup is one for the whole process, so the tests that start the log run alone.</summary>
[CollectionDefinition(nameof(LogCollection), DisableParallelization = true)]
public sealed class LogCollection;

/// <summary>Nuvo's log: the file it keeps, what goes in it, and what it clears away.</summary>
[Collection(nameof(LogCollection))]
public sealed class LogTests : IDisposable
{
    private readonly TemporaryFolder folder = new();

    public void Dispose()
    {
        // Back to the log in memory alone, with the file closed before its folder goes.
        NuvoLog.Configure(null);
        folder.Dispose();
    }

    private string Today => File.ReadAllText(Path.Combine(folder.Path, $"nuvo-{DateTime.Now:yyyy-MM-dd}.log"));

    // Linux's case: macOS and Windows always have the folder.
    [Fact]
    public void ANewAccountsLogGoesInItsOwnFolder()
    {
        var (oldHome, oldData) = (Environment.GetEnvironmentVariable("HOME"), Environment.GetEnvironmentVariable("XDG_DATA_HOME"));
        try
        {
            Environment.SetEnvironmentVariable("HOME", folder.Path);
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", null);

            Assert.True(Path.IsPathFullyQualified(NuvoLog.DefaultFolder), NuvoLog.DefaultFolder);
            if (OperatingSystem.IsLinux())
                Assert.Equal(Path.Combine(folder.Path, ".local", "share", "Nuvo", "logs"), NuvoLog.DefaultFolder);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", oldHome);
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", oldData);
        }
    }

    [Fact]
    public void LinesGoInTodaysFileAsWritten()
    {
        Assert.Null(NuvoLog.Configure(folder.Path));

        NuvoLog.Info("Opened /sites/{0}/index.html.");
        NuvoLog.FromRenderer(new RendererMessage(RendererLevel.Warning, "Image too large"));
        NuvoLog.Unexpected(new InvalidOperationException("broke"), "Something went wrong: broke");
        NLog.LogManager.Flush();

        var log = Today;
        // Braces in a path aren't taken for a template's.
        Assert.Contains("INFO  Nuvo: Opened /sites/{0}/index.html.", log, StringComparison.Ordinal);
        Assert.Contains("WARN  pgmk: Image too large", log, StringComparison.Ordinal);
        Assert.Contains("ERROR Nuvo: Something went wrong: broke", log, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: broke", log, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderThatCantBeMadeIsSaidAndNuvoGoesOn()
    {
        var blocked = folder.File("logs", "a file, not a folder");

        var problem = NuvoLog.Configure(blocked);

        Assert.NotNull(problem);
        Assert.StartsWith(Words.Get(TextKeys.LogCantKeep, blocked, "").TrimEnd(), problem, StringComparison.Ordinal);
        NuvoLog.Info("goes nowhere");
    }

    [Fact]
    public void FilesOlderThanAWeekAreRemoved()
    {
        var old = folder.File("nuvo-2026-01-01.log", "old");
        File.SetLastWriteTime(old, DateTime.Now - NuvoLog.KeptFor - TimeSpan.FromDays(1));
        var recent = folder.File("nuvo-2026-12-11.log", "recent");
        var other = folder.File("notes.log", "not Nuvo's");
        File.SetLastWriteTime(other, DateTime.Now - TimeSpan.FromDays(30));

        Assert.Null(NuvoLog.Configure(folder.Path));

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void AProblemTheWindowReportsIsLogged() => TestApp.Run(async () =>
    {
        Assert.Null(NuvoLog.Configure(folder.Path));
        MainWindow window = new(PageStructure.Read, new FakeRenderer().RenderAsync, Path.Combine(folder.Path, "settings.xml"))
        {
            AskAboutChanges = _ => Task.FromResult(UnsavedChoice.Cancel),
        };
        var gone = Path.Combine(folder.Path, "gone.html");
        var index = folder.File("index.html", "<p>Home</p>");

        Assert.False(await window.OpenAsync(gone));
        Assert.True(await window.OpenAsync(index));
        await window.SettingsSettledAsync();
        NLog.LogManager.Flush();

        var log = Today;
        Assert.Contains($"WARN  Nuvo: {Words.Get(TextKeys.PageMissing, gone)}", log, StringComparison.Ordinal);
        Assert.Contains($"INFO  Nuvo: {Words.Get(TextKeys.StatusOpened, index)}", log, StringComparison.Ordinal);
    });

    [Fact]
    public void WhyThePageIsntDrawnIsLoggedOnceWhileItStands() => TestApp.Run(() =>
    {
        Assert.Null(NuvoLog.Configure(folder.Path));
        MainWindow window = new(PageStructure.Read, render: null, Path.Combine(folder.Path, "settings.xml")) { Width = 1100, Height = 720 };
        window.Show();
        var message = Words.Get(TextKeys.DesignNoRenderer, RendererLocation.Variable);

        foreach (var text in (string[])["<p>x</p>", "<p>xy</p>", "<p>xyz</p>"])
        {
            window.Editor.Text = text;
            TestApp.RunUntil(() => window.StructureIsCurrent && window.Design.Shown == window.Structure && window.Design.Message is not null, TimeSpan.FromSeconds(10));
        }

        NLog.LogManager.Flush();
        Assert.Single(Regex.Matches(Today, Regex.Escape($"WARN  Nuvo: {message}")));
    });
}
