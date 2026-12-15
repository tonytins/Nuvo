using NLog;
using NLog.Config;
using NLog.Targets;
using Nuvo.Core.Rendering;
using Nuvo.Gui.Tabs;

namespace Nuvo.Gui.Logging;

/// <summary>
/// Nuvo's log, through NLog, set up in code as Roundhouse's is: <see cref="Buffer"/>, which the Log tab shows, and,
/// once <see cref="Configure"/> is given a folder, a file a day in the person's own local application data, kept for
/// a week. It records pages opened and saved, the page's warnings as they first appear, every problem the status bar
/// reports, every error that escapes, and what pgmk says, so a problem leaves a trail to read or to attach to a report.
/// </summary>
/// <remarks>Until <see cref="Configure"/> runs with a folder, as in the tests, the log is only kept in memory.</remarks>
public static class NuvoLog
{
    /// <summary>How long a day's log file is kept.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    /// <summary>What every line looks like: the time, the level, who wrote it, the message, and an error's whole account.</summary>
    public const string Layout = "${date:format=yyyy-MM-dd HH\\:mm\\:ss} ${level:uppercase=true:padding=-5} ${logger}: ${message}${onexception:${newline}${exception:format=tostring}}";

    /// <summary>The same, with only the time of day, for the Log tab, which only holds this run's.</summary>
    public const string ShortLayout = "${date:format=HH\\:mm\\:ss} ${level:uppercase=true:padding=-5} ${logger}: ${message}${onexception:${newline}${exception:format=tostring}}";

    // The name of the event property that carries a warning's place in its page.
    internal const string PlaceProperty = "place";

    // Nuvo's own messages, and pgmk's, which come from its standard error.
    private static readonly Logger Nuvo = LogManager.GetLogger("Nuvo");
    private static readonly Logger Pgmk = LogManager.GetLogger("pgmk");

    // Until Configure, the log is kept in memory only.
    static NuvoLog() => Configure(null);

    /// <summary>The entries the Log tab shows, the newest last.</summary>
    internal static LogBuffer Buffer { get; } = new() { Layout = ShortLayout };

    /// <summary>
    /// Where Nuvo keeps its log: <c>Nuvo/logs</c> in the person's local application data, such as
    /// <c>~/.local/share/Nuvo/logs</c> on Linux. Local rather than beside the settings, which may roam.
    /// </summary>
    /// <remarks>
    /// Not verified, as <see cref="Nuvo.Core.Settings.NuvoSettings.DefaultPath"/> isn't: a folder that isn't there yet
    /// would come back empty. <see cref="Configure"/> makes it.
    /// </remarks>
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Nuvo", "logs");

    /// <summary>
    /// Starts the log: always to <see cref="Buffer"/>, and to a file a day in <paramref name="folder"/> when one is
    /// given, after removing the files older than <see cref="KeptFor"/>.
    /// </summary>
    /// <returns>Why the log can't be kept there, in words, or <see langword="null"/>; Nuvo goes on without the file.</returns>
    public static string? Configure(string? folder)
    {
        LoggingConfiguration configuration = new();
        configuration.AddRule(LogLevel.Info, LogLevel.Fatal, Buffer);
        if (folder is null)
        {
            LogManager.Configuration = configuration;
            return null;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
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

    /// <summary>A warning about a page, with where it is, so the Log tab can go there.</summary>
    internal static void PageWarning(string message, PageTab page, int line)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(page);
        LogEventInfo warning = new(LogLevel.Warn, Nuvo.Name, message);
        warning.Properties[PlaceProperty] = new LogPlace(page, line);
        Nuvo.Log(warning);
    }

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

/// <summary>Where a page's warning is: the tab it's in, and its line when it was logged.</summary>
internal sealed record LogPlace(PageTab Page, int Line);

/// <summary>A message as the Log tab shows it: its line, or lines for an error's account, and its place, if any.</summary>
internal sealed record LogEntry(string Text, LogPlace? Place);

/// <summary>
/// The log's newest entries, at most <see cref="Capacity"/>, for the Log tab. NLog writes to it from whichever thread
/// logs, so it keeps its entries under a lock, and <see cref="Added"/> comes on that thread too. From Roundhouse.
/// </summary>
internal sealed class LogBuffer : TargetWithLayout
{
    /// <summary>How many entries are kept; older ones go first.</summary>
    public const int Capacity = 2000;

    private readonly Queue<LogEntry> entries = new();
    private readonly Lock gate = new();

    public LogBuffer() => Name = "buffer";

    /// <summary>An entry was logged. It may come on any thread.</summary>
    public event Action<LogEntry>? Added;

    /// <summary>The entries kept, oldest first.</summary>
    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (gate)
                return [.. entries];
        }
    }

    protected override void Write(LogEventInfo logEvent)
    {
        LogEntry entry = new(
            RenderLogEvent(Layout, logEvent),
            logEvent.HasProperties && logEvent.Properties.TryGetValue(NuvoLog.PlaceProperty, out var place) ? place as LogPlace : null);
        lock (gate)
        {
            entries.Enqueue(entry);
            while (entries.Count > Capacity)
                entries.Dequeue();
        }

        Added?.Invoke(entry);
    }
}
