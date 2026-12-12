using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;

namespace Nuvo.Gui.Tests;

/// <summary>
/// Nuvo's app, off-screen: rendered with Skia, so tests can look at real frames. Avalonia starts once a process,
/// so every test shares one session and hands it its work. From Depot.
/// </summary>
public static class TestApp
{
    // One application for the whole run. The default, a new one for each test, races when xUnit runs test classes
    // side by side: one test's setup can find the render loop another test's thread made.
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestApp), AvaloniaTestIsolationLevel.PerAssembly);

    /// <summary>Avalonia finds the app here, as it does in Program. Windows draw with a stand-in, never pgmk.</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        // Not one of TestApp's own fields: this runs on the session's thread while TestApp is still being made, and
        // waiting for it would never end.
        Nuvo.Gui.Design.DesignRenderer.UseInstead(FakeRenderer.Shared.RenderAsync);
        // Windows keep their settings in this run's own folder, never the person's; a test that looks at them gives
        // its window a file of its own.
        MainWindow.SettingsLocation = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"nuvo-gui-tests-{Environment.ProcessId}", "settings.xml");
        return AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    /// <summary>Runs work on Avalonia's thread and waits for it.</summary>
    public static void Run(Action work) => Session.Dispatch(work, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>
    /// Runs asynchronous work on Avalonia's thread, letting the thread run while it waits, as the window does while
    /// a file is read or written.
    /// </summary>
    public static void Run(Func<Task> work) => Run(() =>
    {
        var task = work();
        RunUntil(() => task.IsCompleted, TimeSpan.FromSeconds(10));
        task.GetAwaiter().GetResult();
    });

    /// <summary>Lets the window's thread run, timers and all, until <paramref name="done"/> holds.</summary>
    public static void RunUntil(Func<bool> done, TimeSpan limit)
    {
        var clock = Stopwatch.StartNew();
        DispatcherFrame frame = new();
        DispatcherTimer poll = new(TimeSpan.FromMilliseconds(10), DispatcherPriority.Background, (_, _) =>
        {
            if (done() || clock.Elapsed > limit)
                frame.Continue = false;
        });
        poll.Start();
        try
        {
            if (!done())
                Dispatcher.UIThread.PushFrame(frame);
        }
        finally
        {
            poll.Stop();
        }

        if (!done())
            throw new TimeoutException($"Nothing happened within {limit.TotalSeconds} seconds.");
    }
}

/// <summary>A folder of a test's own, removed after it.</summary>
public sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"nuvo-tests-{Guid.NewGuid():N}");

    public TemporaryFolder() => Directory.CreateDirectory(Path);

    public string File(string name, string text)
    {
        var path = System.IO.Path.Combine(Path, name);
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    public string File(string name, byte[] bytes)
    {
        var path = System.IO.Path.Combine(Path, name);
        System.IO.File.WriteAllBytes(path, bytes);
        return path;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
