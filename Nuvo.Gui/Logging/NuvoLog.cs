using NLog;
using NLog.Config;
using NLog.Targets;
using Nuvo.Core.Rendering;

namespace Nuvo.Gui.Logging;

/// <summary>
/// Nuvo's log, through NLog, set up in code as Roundhouse's is: a file a day in the person's own local application
/// data, kept for a week. It records pages opened and saved, every problem the status bar reports, every error that
/// escapes, and what pgmk says, so a problem leaves a trail to read or to attach to a report.
/// </summary>
/// <remarks>Until <see cref="Configure"/> runs, as in the tests, logging goes nowhere.</remarks>
public static class NuvoLog
{
    /// <summary>How long a day's log file is kept.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    /// <summary>What every line looks like: the time, the level, who wrote it, the message, and an error's whole account.</summary>
    public const string Layout = "${date:format=yyyy-MM-dd HH\\:mm\\:ss} ${level:uppercase=true:padding=-5} ${logger}: ${message}${onexception:${newline}${exception:format=tostring}}";

    // Nuvo's own messages, and pgmk's, which come from its standard error.
    private static readonly Logger Nuvo = LogManager.GetLogger("Nuvo");
    private static readonly Logger Pgmk = LogManager.GetLogger("pgmk");

    /// <summary>
    /// Where Nuvo keeps its log: <c>Nuvo/logs</c> in the person's local application data, such as
    /// <c>~/.local/share/Nuvo/logs</c> on Linux. Local rather than beside the settings, which may roam.
    /// </summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuvo", "logs");

    /// <summary>
    /// Starts the log in a file a day in <paramref name="folder"/>, after removing the files older than
    /// <see cref="KeptFor"/>.
    /// </summary>
    /// <returns>Why the log can't be kept there, in words, or <see langword="null"/>; Nuvo goes on without it.</returns>
    public static string? Configure(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        LoggingConfiguration configuration = new();
        try
        {
            Directory.CreateDirectory(folder);
            RemoveOld(folder, DateTime.Now - KeptFor);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogManager.Configuration = configuration;
            return Words.Get(TextKeys.LogCantKeep, folder, exception.Message);
        }

        FileTarget file = new("file")
        {
            FileName = Path.Combine(folder, "nuvo-${shortdate}.log"),
            Layout = Layout,
            KeepFileOpen = true,
        };
        configuration.AddRule(LogLevel.Info, LogLevel.Fatal, file);
        LogManager.Configuration = configuration;
        return null;
    }

    /// <summary>Writes out what's been logged and closes the file, before Nuvo ends.</summary>
    public static void Shutdown() => LogManager.Shutdown();

    /// <summary>Deletes the log files last written before <paramref name="before"/>; one in use is left for next time.</summary>
    /// <returns>How many it deleted.</returns>
    public static int RemoveOld(string folder, DateTime before)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "nuvo-*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(file) >= before)
                    continue;
                File.Delete(file);
                removed++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Left for next time.
            }
        }

        return removed;
    }

    /// <summary>Something Nuvo did, such as opening or saving a page.</summary>
    public static void Info(string message) => Nuvo.Info(message);

    /// <summary>A problem Nuvo reported, such as a page that couldn't be saved.</summary>
    public static void Problem(string message) => Nuvo.Warn(message);

    /// <summary>An error nothing handled where it happened, with its whole account.</summary>
    public static void Unexpected(Exception exception, string message) => Nuvo.Error(exception, message);

    /// <summary>A line pgmk said, at its level. It may come on any thread.</summary>
    public static void FromRenderer(RendererMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var level = message.Level switch
        {
            RendererLevel.Debug => LogLevel.Debug,
            RendererLevel.Warning => LogLevel.Warn,
            RendererLevel.Error => LogLevel.Error,
            _ => LogLevel.Info,
        };
        Pgmk.Log(level, message.Text);
    }
}
