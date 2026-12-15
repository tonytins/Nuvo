using Avalonia;
using Nuvo.Gui.Logging;
using Nuvo.Gui.Tabs;
using Velopack;

namespace Nuvo.Gui;

/// <summary>Starts Nuvo.</summary>
public static class Program
{
    /// <summary>Starts the log, then Nuvo, and closes the log as Nuvo ends.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        // First, since Windows' installer and uninstaller start Nuvo to tell it what they did, and wait for it to
        // end: this answers them and ends, before there's a log or a window. Nuvo doesn't look for updates.
        VelopackApp.Build().Run();

        if (NuvoLog.Configure(NuvoLog.DefaultFolder) is { } problem)
        {
            Console.Error.WriteLine($"Nuvo: {problem}");
            NuvoLog.Problem(problem);
        }
        NuvoLog.Info(Words.Get(TextKeys.LogStarted, StartPage.Version));
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            NuvoLog.Shutdown();
        }
    }

    /// <summary>Nuvo's Avalonia app, kept separate so off-screen tests can start it without a window.</summary>
    /// <remarks>
    /// On X11, Avalonia leaves the window manager to draw the title bar, buttons and all, unless it's asked to draw
    /// the frame itself, which Nuvo's bar needs to be the title bar; Roundhouse and Depot ask the same. The option
    /// is marked experimental in Avalonia 12, so it's on only where <see cref="TitleBars.Merges()"/> would merge the bar.
    /// </remarks>
    public static AppBuilder BuildAvaloniaApp()
    {
#pragma warning disable AVALONIA_X11_CSD // Experimental; Roundhouse and Depot draw their merged title bars on X11 the same way.
        X11PlatformOptions x11 = new() { EnableDrawnDecorations = TitleBars.Merges() };
#pragma warning restore AVALONIA_X11_CSD
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(x11)
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
    }
}
