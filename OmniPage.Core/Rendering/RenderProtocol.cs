using System.Text.Json;
using System.Text.Json.Serialization;

namespace OmniPage.Core.Rendering;

/// <summary>
/// One request to omnipage-render: a page's tree, how wide to lay it out, which part of it to draw, and where to write
/// the picture. Written as one line of JSON, as <c>omnipage-render --serve</c> reads.
/// </summary>
public sealed record RenderRequest
{
    /// <summary>The widest and tallest picture omnipage-render draws, in pixels.</summary>
    public const float MaximumSide = 8192;

    /// <summary>The page, as <see cref="PageTree.Nodes"/>.</summary>
    public required IReadOnlyList<PageNode> Nodes { get; init; }

    /// <summary>
    /// The text of each stylesheet a <c>&lt;link&gt;</c> names, by the link's place in <see cref="Nodes"/>. OmniPage
    /// reads them, since omnipage-render reads nothing but its requests; a link without one is left out.
    /// </summary>
    public IReadOnlyDictionary<int, string>? Stylesheets { get; init; }

    /// <summary>
    /// The full path of each image an <c>&lt;img&gt;</c> names that's beside the page, by the image's place in
    /// <see cref="Nodes"/>. omnipage-render reads only these files, and draws any other image as a placeholder.
    /// </summary>
    public IReadOnlyDictionary<int, string>? Images { get; init; }

    /// <summary>How wide the page is laid out, in pixels.</summary>
    public required float Width { get; init; }

    /// <summary>How far down the page the picture starts, in pixels; how far it's scrolled.</summary>
    public float Top { get; init; }

    /// <summary>How tall the picture is, in pixels: the part of the page that shows.</summary>
    public required float Height { get; init; }

    /// <summary>Where to write the PNG.</summary>
    public required string Output { get; init; }

    /// <summary>
    /// Which drawing the request is for, so a picture that arrives after the page has changed isn't shown over it.
    /// OmniPage's own; omnipage-render never sees it.
    /// </summary>
    [JsonIgnore]
    public int Ticket { get; init; }
}

/// <summary>Where an element is drawn, in pixels from the page's top-left corner. An inline element that breaks across lines has a box on each.</summary>
/// <param name="Node">The element, by its place in <see cref="RenderRequest.Nodes"/>.</param>
public sealed record MapBox(int Node, float X, float Y, float Width, float Height);

/// <summary>
/// A piece of a run of text drawn on one line: the run's characters from <see cref="Start"/> to <see cref="End"/>,
/// counted as .NET counts them (UTF-16), and how far each moves the pen. A character that isn't drawn, such as
/// whitespace collapsed into the space before it, moves it by nothing.
/// </summary>
/// <param name="Node">The run, by its place in <see cref="RenderRequest.Nodes"/>.</param>
/// <param name="Advances">
/// One for each character from <see cref="Start"/> to <see cref="End"/> for a piece in the picture; none for one
/// outside it, since only what shows can be clicked, and they're most of a long page's map.
/// </param>
public sealed record MapPiece(int Node, int Start, int End, float X, float Y, float Width, float Height, IReadOnlyList<float> Advances);

/// <summary>Where omnipage-render drew everything, in pixels from the page's top-left corner, as it reports it.</summary>
/// <param name="Width">How wide the page is laid out.</param>
/// <param name="Height">How tall the whole page is, drawn or not.</param>
public sealed record PageMap(float Width, float Height, IReadOnlyList<MapBox> Boxes, IReadOnlyList<MapPiece> Pieces);

/// <summary>omnipage-render's answer to a request: where everything went, or why it couldn't draw.</summary>
public sealed record RenderReply(PageMap? Map, string? Error)
{
    /// <summary>Reads one line of omnipage-render's answers.</summary>
    /// <exception cref="RendererException">The line isn't an answer omnipage-render gives.</exception>
    public static RenderReply Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        RenderReply? reply;
        try
        {
            reply = JsonSerializer.Deserialize<RenderReply>(line, RenderJson.Options);
        }
        catch (JsonException exception)
        {
            throw new RendererException(RendererProblem.UnreadableAnswer, Shorten(line), exception);
        }

        if (reply is null || (reply.Map is null) == (reply.Error is null))
            throw new RendererException(RendererProblem.UnreadableAnswer, Shorten(line));
        return reply;
    }

    private static string Shorten(string line) => line.Length <= 200 ? line : line[..200] + "…";
}

/// <summary>How OmniPage and omnipage-render write JSON to each other.</summary>
public static class RenderJson
{
    /// <summary>Camel-cased names, and no empty fields, so a request carries only what it says.</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // A page nests as deep as it likes; the tree is flat, so this only guards against a runaway answer.
        MaxDepth = 16,
    };
}

/// <summary>Why omnipage-render couldn't be used.</summary>
public enum RendererProblem
{
    /// <summary>It couldn't be started; <see cref="RendererException.Detail"/> says why.</summary>
    CantStart,

    /// <summary>It didn't answer in time.</summary>
    TimedOut,

    /// <summary>It stopped, or the pipe to it broke.</summary>
    Lost,

    /// <summary>It answered with something that isn't an answer; <see cref="RendererException.Detail"/> is the line.</summary>
    UnreadableAnswer,

    /// <summary>The session failed before, and can't be used again.</summary>
    FailedBefore,
}

/// <summary>omnipage-render couldn't be started, stopped, or didn't answer as it should. The app turns <see cref="Problem"/> into words.</summary>
public sealed class RendererException : Exception
{
    public RendererException(RendererProblem problem, string? detail = null, Exception? inner = null)
        : base(detail is null ? problem.ToString() : $"{problem}: {detail}", inner)
    {
        Problem = problem;
        Detail = detail;
    }

    /// <summary>What went wrong.</summary>
    public RendererProblem Problem { get; }

    /// <summary>More about it, such as what omnipage-render last said on standard error, or <see langword="null"/>.</summary>
    public string? Detail { get; }

    /// <summary>What omnipage-render said on standard error before it failed, or <see langword="null"/>.</summary>
    public string? Said { get; init; }
}
