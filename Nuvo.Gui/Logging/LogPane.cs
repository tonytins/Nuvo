using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AvaloniaEdit;

namespace Nuvo.Gui.Logging;

/// <summary>
/// The Log tab: the log as text, the newest last, read-only, to read, select, copy, and search. It follows new entries
/// while it's scrolled to the end, and stays put while an older one is being read. A double-click, or Enter, on a
/// page's warning asks to go to its place, through <see cref="GoTo"/>.
/// </summary>
public sealed class LogPane : Border
{
    private readonly TextEditor view = new()
    {
        IsReadOnly = true,
        WordWrap = false,
        ShowLineNumbers = false,
        FontFamily = "Cascadia Code,Fira Code,JetBrains Mono,DejaVu Sans Mono,Menlo,Consolas,monospace",
        FontSize = Tokens.Mono,
        Padding = new Avalonia.Thickness(12, 4, 0, 0),
    };

    // The entries shown, oldest first, with how many lines each takes.
    private readonly List<(LogEntry Entry, int Lines)> shown = [];
    private LogBuffer? buffer;
    // The entries Attach showed, which may also come through Added if they were logged as it subscribed.
    private HashSet<LogEntry> attached = new(ReferenceEqualityComparer.Instance);

    public LogPane()
    {
        Child = view;
        view.TextArea.DoubleTapped += (_, _) => GoToCaretLine();
        // On the way down, before the editor's own keys, which can take Enter first.
        view.TextArea.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            GoToCaretLine();
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>Goes to a page's warning, as a double-click on it asks.</summary>
    internal Action<LogPlace>? GoTo { get; set; }

    /// <summary>The text shown.</summary>
    internal string Text => view.Text;

    /// <summary>The editor the log is shown in, for tests to move its caret.</summary>
    internal TextEditor View => view;

    /// <summary>Shows <paramref name="from"/>'s entries, and those it gets from now on, until <see cref="Detach"/>.</summary>
    internal void Attach(LogBuffer from)
    {
        ArgumentNullException.ThrowIfNull(from);
        Detach();
        buffer = from;
        // Subscribed first, so nothing logged meanwhile is missed; one that comes both ways is shown once.
        from.Added += OnAdded;
        var entries = from.Entries;
        attached = new HashSet<LogEntry>(entries, ReferenceEqualityComparer.Instance);
        foreach (var entry in entries)
            Append(entry);
    }

    /// <summary>Stops showing what's logged, as the window closes.</summary>
    internal void Detach()
    {
        if (buffer is not null)
            buffer.Added -= OnAdded;
        buffer = null;
    }

    /// <summary>The line <paramref name="entry"/> starts on, or <see langword="null"/> if it isn't shown.</summary>
    internal int? LineOf(LogEntry entry)
    {
        var line = 1;
        foreach (var (shownEntry, lines) in shown)
        {
            if (ReferenceEquals(shownEntry, entry))
                return line;
            line += lines;
        }

        return null;
    }

    private void OnAdded(LogEntry entry) => Dispatcher.UIThread.Post(() =>
    {
        if (buffer is not null && !attached.Contains(entry))
            Append(entry);
    });

    private void Append(LogEntry entry)
    {
        var atEnd = view.VerticalOffset + view.ViewportHeight >= view.ExtentHeight - 1;
        var document = view.Document;
        var text = entry.Text.ReplaceLineEndings("\n");
        document.Insert(document.TextLength, (document.TextLength == 0 ? "" : "\n") + text);
        shown.Add((entry, text.Count(c => c == '\n') + 1));
        // Only as many as the buffer keeps, so a long session doesn't grow the text without end.
        while (shown.Count > LogBuffer.Capacity)
        {
            var lines = shown[0].Lines;
            shown.RemoveAt(0);
            var cut = lines < document.LineCount ? document.GetLineByNumber(lines + 1).Offset : document.TextLength;
            document.Remove(0, cut);
        }

        if (atEnd)
            view.ScrollToEnd();
    }

    private void GoToCaretLine()
    {
        var line = view.TextArea.Caret.Line;
        foreach (var (entry, lines) in shown)
        {
            if (line <= lines)
            {
                if (entry.Place is { } place)
                    GoTo?.Invoke(place);
                return;
            }

            line -= lines;
        }
    }
}
