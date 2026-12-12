namespace Nuvo.Core.Rendering;

/// <summary>How much a line pgmk said on standard error matters.</summary>
public enum RendererLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>
/// A line pgmk said on standard error, which it writes as <c>level: message</c>, with swift-log's level names. A line
/// without a level it knows, such as one from a pgmk older than the levels, is an <see cref="RendererLevel.Info"/>
/// message as it stands.
/// </summary>
public sealed record RendererMessage(RendererLevel Level, string Text)
{
    /// <summary>Reads a line pgmk said.</summary>
    public static RendererMessage Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var colon = line.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0 && LevelNamed(line[..colon]) is { } level)
            return new RendererMessage(level, line[(colon + 2)..]);
        return new RendererMessage(RendererLevel.Info, line);
    }

    private static RendererLevel? LevelNamed(string name) => name switch
    {
        "trace" or "debug" => RendererLevel.Debug,
        "info" or "notice" => RendererLevel.Info,
        "warning" => RendererLevel.Warning,
        "error" or "critical" => RendererLevel.Error,
        _ => null,
    };
}
