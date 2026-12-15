using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Nuvo.Gui.Design;
using Nuvo.Gui.Logging;

namespace Nuvo.Gui;

/// <summary>Nuvo's application: its look, its main window, and its last resort against crashing.</summary>
public sealed partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // The theme's controls take their font and size from these; XAML can't name a static as a resource.
        Resources["ContentControlThemeFontFamily"] = Tokens.Font;
        Resources["ControlContentThemeFontSize"] = Tokens.Body;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainWindow window = new();
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => DesignRenderer.Close();
            // Nuvo [page.html]: opens the page named, and one that can't be opened says why; with none, starts on the
            // start page, unless it's not to be shown.
            if (StartupArguments.PagePath(desktop.Args ?? []) is { } path)
                window.BeginOpen(path);
            else
                window.BeginOnStartPage();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// The last resort the Never Crash rule allows: an exception nothing handled is written to standard error and the
    /// log, shown in the window's status bar, and kept from closing the window, so unsaved work survives it. Code handles its own
    /// failures where they happen; this only catches what slipped past.
    /// </summary>
    private void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Console.Error.WriteLine($"Nuvo: unhandled {e.Exception}");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window })
            window.ShowUnexpected(e.Exception);
        else
            NuvoLog.Unexpected(e.Exception, Words.Get(TextKeys.StatusUnexpected, e.Exception.Message));
        e.Handled = true;
    }
}
