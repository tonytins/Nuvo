using Avalonia;
using Avalonia.Headless;

namespace OmniPage.Gui.Tests;

/// <summary>
/// OmniPage's app, off-screen: rendered with Skia, so tests can look at real frames. Avalonia starts once a process,
/// so every test shares one session and hands it its work. From Depot.
/// </summary>
public static class TestApp
{
    // One application for the whole run. The default, a new one for each test, races when xUnit runs test classes
    // side by side: one test's setup can find the render loop another test's thread made.
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp), AvaloniaTestIsolationLevel.PerAssembly);

    /// <summary>Avalonia finds the app here, as it does in Program.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    /// <summary>Runs work on Avalonia's thread and waits for it.</summary>
    public static void Run(Action work) => Session.Dispatch(work, CancellationToken.None).GetAwaiter().GetResult();
}
