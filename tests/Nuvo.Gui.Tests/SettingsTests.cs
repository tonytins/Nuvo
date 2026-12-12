using Nuvo.Core.Settings;
using Nuvo.Core.Structure;

namespace Nuvo.Gui.Tests;

/// <summary>The window's settings: the recent pages it remembers, and what it says about a file it can't use.</summary>
public sealed class SettingsTests
{
    private static MainWindow Window(string settingsPath) =>
        new(PageStructure.Read, new FakeRenderer().RenderAsync, settingsPath)
        {
            AskAboutChanges = _ => Task.FromResult(UnsavedChoice.Cancel),
        };

    [Fact]
    public void PagesOpenedAndSavedAreRememberedNewestFirst() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var settingsPath = Path.Combine(folder.Path, "Nuvo", "settings.xml");
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        var window = Window(settingsPath);

        await window.OpenAsync(index);
        await window.OpenAsync(about);
        await window.NewPageAsync();
        Assert.True(await window.SaveAsAsync(Path.Combine(folder.Path, "new.html")));
        await window.SettingsSettledAsync();

        string[] newestFirst = [Path.Combine(folder.Path, "new.html"), about, index];
        Assert.Equal(newestFirst, window.RecentPages);
        var (saved, problem) = NuvoSettings.Read(settingsPath);
        Assert.Null(problem);
        Assert.Equal(newestFirst, saved.RecentPages);
    });

    [Fact]
    public void APageOpenedAsTheSettingsAreReadJoinsTheOnesInThem() => TestApp.Run(async () =>
    {
        // The settings file is a named pipe, so reading it waits until the test writes it: the page is surely opened
        // while the settings are still being read.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Named pipes in the file system are Unix's.");
        using TemporaryFolder folder = new();
        var settingsPath = Path.Combine(folder.Path, "settings.xml");
        Assert.Equal(0, MakeFifo(settingsPath, 0b110_000_000));
        var index = folder.File("index.html", "<p>Home</p>");
        var about = folder.File("about.html", "<p>About</p>");
        NuvoSettings earlier = new();
        earlier.Remember(index);
        var bytes = earlier.ToBytes();

        var window = Window(settingsPath);
        await window.OpenAsync(about);
        Assert.Empty(window.RecentPages);
        await Task.Run(() => File.WriteAllBytes(settingsPath, bytes));
        await window.SettingsSettledAsync();

        Assert.Equal([about, index], window.RecentPages);
    });

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "mkfifo", SetLastError = true)]
    private static extern int MakeFifo([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, uint mode);

    [Fact]
    public void ASettingsFileItCantUseIsSaidAndLeftAsItIs() => TestApp.Run(async () =>
    {
        using TemporaryFolder folder = new();
        var settingsPath = folder.File("settings.xml", "<Nuvo version=\"9\"/>");
        var index = folder.File("index.html", "<p>Home</p>");
        var window = Window(settingsPath);
        await window.SettingsSettledAsync();

        Assert.Equal(Words.Get(TextKeys.SettingsNewer, settingsPath), window.StatusText);
        Assert.True(window.StatusIsProblem);

        await window.OpenAsync(index);
        await window.SettingsSettledAsync();
        Assert.Equal([index], window.RecentPages);
        Assert.Equal("<Nuvo version=\"9\"/>", await File.ReadAllTextAsync(settingsPath));
    });

    [Theory]
    [InlineData(SettingsProblemKind.Unreadable)]
    [InlineData(SettingsProblemKind.TooLarge)]
    [InlineData(SettingsProblemKind.NotXml)]
    [InlineData(SettingsProblemKind.NotNuvo)]
    [InlineData(SettingsProblemKind.Newer)]
    [InlineData(SettingsProblemKind.Skipped)]
    public void EverySettingsProblemIsPutInWords(SettingsProblemKind kind)
    {
        var said = MainWindow.Describe(new SettingsProblem(kind, "/home/me/.config/Nuvo/settings.xml", "7"));

        Assert.DoesNotContain(said, typeof(TextKeys).GetFields().Select(field => field.GetRawConstantValue()).OfType<string>());
        Assert.Contains("/home/me/.config/Nuvo/settings.xml", said, StringComparison.Ordinal);
    }
}
