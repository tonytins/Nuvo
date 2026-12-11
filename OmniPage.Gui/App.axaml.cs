using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using OmniPage.Gui.Design;

namespace OmniPage.Gui;

/// <summary>OmniPage's application: its look, its main window, and its last resort against crashing.</summary>
public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainWindow window = new();
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => DesignRenderer.Close();
            // OmniPage [page.html]: starts on a new page, then opens the one named; one that can't be opened says why.
            if (StartupArguments.PagePath(desktop.Args ?? []) is { } path)
                window.BeginOpen(path);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// The last resort the Never Crash rule allows: an exception nothing handled is written to standard error, shown in
    /// the window's status bar, and kept from closing the window, so unsaved work survives it. Code handles its own
    /// failures where they happen; this only catches what slipped past.
    /// </summary>
    private void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Console.Error.WriteLine($"OmniPage: unhandled {e.Exception}");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window })
            window.ShowUnexpected(e.Exception);
        e.Handled = true;
    }
}
