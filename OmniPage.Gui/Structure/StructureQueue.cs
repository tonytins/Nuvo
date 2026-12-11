using OmniPage.Core.Structure;

namespace OmniPage.Gui.Structure;

/// <summary>
/// Reads pages' structure off the window's thread, one at a time, always the newest text asked for: text asked for
/// while a read runs waits, replacing any that was already waiting. Reading can take seconds on pathological markup,
/// and can't be stopped, so this keeps the window responsive and the reads from piling up.
/// </summary>
/// <remarks>Ask, and hear back, on the window's thread.</remarks>
public sealed class StructureQueue(Func<string, PageStructure> read)
{
    private (string Text, int Version)? waiting;
    private bool reading;

    /// <summary>A read finished: the structure, and the version of the text it was asked for with.</summary>
    public event Action<PageStructure, int>? Read;

    /// <summary>A read failed; the next one is still made.</summary>
    public event Action<Exception>? Failed;

    /// <summary>Whether a read is running or waiting.</summary>
    public bool IsBusy => reading || waiting is not null;

    /// <summary>Asks for <paramref name="text"/> to be read, as <paramref name="version"/> of the page.</summary>
    public void Request(string text, int version)
    {
        ArgumentNullException.ThrowIfNull(text);
        waiting = (text, version);
        if (!reading)
            _ = RunAsync();
    }

    private async Task RunAsync()
    {
        reading = true;
        try
        {
            while (waiting is { } next)
            {
                waiting = null;
                try
                {
                    var structure = await Task.Run(() => read(next.Text));
                    Read?.Invoke(structure, next.Version);
                }
                catch (Exception exception)
                {
                    // The reader is another project's code reading text nobody controls, and the handlers are the
                    // window's; neither may stop the queue, so a failure is reported and the next read goes ahead.
                    Failed?.Invoke(exception);
                }
            }
        }
        finally
        {
            reading = false;
        }
    }
}
