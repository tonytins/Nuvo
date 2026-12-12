using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

// Every Gui test runs on Avalonia's one thread, so running them side by side saves no time: one test only runs
// while another waits, and a window it shows can take the keyboard from the other's. One at a time, a test's
// checks see only what it did.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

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
        // The page is read again almost at once after an edit, rather than after the pause typing waits for; a test
        // of the pause makes its window with the real one.
        MainWindow.StructureDelay = TimeSpan.FromMilliseconds(1);
        return AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    // The windows open now, so each test's are closed when it ends; on Avalonia's thread only.
    private static readonly List<Window> Open = [];
    private static bool watching;

    /// <summary>
    /// Runs work on Avalonia's thread and waits for it, then closes the windows it left open, without asking about
    /// changes, so they don't hold on to what they started, as highlighting holds a thread pool thread.
    /// </summary>
    public static void Run(Action work) => Session.Dispatch(() =>
    {
        Watch();
        try
        {
            work();
        }
        finally
        {
            CloseOpen();
        }
    }, CancellationToken.None).GetAwaiter().GetResult();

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

    /// <summary>
    /// Makes windows with the real pause before typing is read again, rather than the short one tests use, for a test
    /// that needs the text to stay unread a while.
    /// </summary>
    public static T WithTypingPause<T>(Func<T> make)
    {
        ArgumentNullException.ThrowIfNull(make);
        var shortened = MainWindow.StructureDelay;
        MainWindow.StructureDelay = TimeSpan.FromMilliseconds(300);
        try
        {
            return make();
        }
        finally
        {
            MainWindow.StructureDelay = shortened;
        }
    }

    // Notes every window as it opens and closes, from the first test on.
    private static void Watch()
    {
        if (watching)
            return;
        watching = true;
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => Open.Add(window));
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) => Open.Remove(window));
    }

    private static void CloseOpen()
    {
        foreach (var window in Open.ToList())
        {
            if (window is MainWindow main)
                main.AskAboutChanges = _ => Task.FromResult(UnsavedChoice.DontSave);
            window.Close();
        }

        Open.Clear();
    }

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
