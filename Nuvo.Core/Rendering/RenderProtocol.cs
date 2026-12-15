using System.Text.Json;
using System.Text.Json.Serialization;
using Nuvo.Core.Styles;

namespace Nuvo.Core.Rendering;

/// <summary>
/// One request to pgmk: a page's tree, how wide to lay it out, which part of it to draw, and where to write
/// the picture. Written as one line of JSON, as <c>pgmk --serve</c> reads.
/// </summary>
public sealed record RenderRequest
{
    /// <summary>The widest and tallest picture pgmk draws, in pixels.</summary>
    public const float MaximumSide = 8192;

    /// <summary>The page, as <see cref="PageTree.Nodes"/>.</summary>
    public required IReadOnlyList<PageNode> Nodes { get; init; }

    /// <summary>
    /// The text of each stylesheet a <c>&lt;link&gt;</c> names, by the link's place in <see cref="Nodes"/>. Nuvo
    /// reads them, since pgmk reads nothing but its requests; a link without one is left out.
    /// </summary>
    public IReadOnlyDictionary<int, string>? Stylesheets { get; init; }

    /// <summary>
    /// The full path of each image an <c>&lt;img&gt;</c> names that's beside the page, by the image's place in
    /// <see cref="Nodes"/>. pgmk reads only these files, and draws any other image as a placeholder.
    /// </summary>
    public IReadOnlyDictionary<int, string>? Images { get; init; }

    /// <summary>
    /// The full path of each image a stylesheet's <c>url()</c> names that's beside the page, by the address as pgmk
    /// reads it: what's between the parentheses, without its quotes. pgmk draws a background image only from these
    /// files.
    /// </summary>
    public IReadOnlyDictionary<string, string>? BackgroundImages { get; init; }

    /// <summary>How wide the page is laid out, in pixels.</summary>
    public required float Width { get; init; }

    /// <summary>How far down the page the picture starts, in pixels; how far it's scrolled.</summary>
    public float Top { get; init; }

    /// <summary>
    /// How much of the picture's top is covered, in pixels, as by the tabs, which boxes that stick to the top as the
    /// page is scrolled stop below.
    /// </summary>
    public float CoveredTop { get; init; }

    /// <summary>How tall the picture is, in pixels: the part of the page that shows.</summary>
    public required float Height { get; init; }

    /// <summary>Where to write the PNG.</summary>
    public required string Output { get; init; }

    /// <summary>
    /// Whether to answer with how the text looks (<see cref="PageMap.Looks"/>), for design warnings: asked once for
    /// each version of a page rather than at every scroll; <see langword="null"/>, and left out, when not.
    /// </summary>
    public bool? Looks { get; init; }

    /// <summary>The look the page is drawn in. A pgmk too old to know of it draws every look's styles.</summary>
    public ColorScheme ColorScheme { get; init; }

    /// <summary>
    /// Which drawing the request is for, so a picture that arrives after the page has changed isn't shown over it.
    /// Nuvo's own; pgmk never sees it.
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

/// <summary>How a run of text looks where it's drawn. A run drawn over different backgrounds has one for each.</summary>
/// <param name="Node">The run, by its place in <see cref="RenderRequest.Nodes"/>.</param>
/// <param name="Color">The text's color as it's seen, <c>#rrggbb</c>, mixed with what's behind it when it isn't opaque.</param>
/// <param name="Backdrop">
/// The solid color behind it, <c>#rrggbb</c>; <see langword="null"/> when a background image is behind it.
/// </param>
/// <param name="Size">The font's size, in pixels.</param>
/// <param name="Bold">Whether it's bold.</param>
public sealed record MapLook(int Node, string? Color, string? Backdrop, float Size, bool Bold);

/// <summary>
/// What pgmk draws together, over the layers before it: the page's flow is one, and each box placed apart, such as a
/// header that sticks to the top, is another.
/// </summary>
/// <param name="Boxes">The first of its boxes in <see cref="PageMap.Boxes"/>, and the place just past the last.</param>
/// <param name="Pieces">The same, in <see cref="PageMap.Pieces"/>.</param>
/// <param name="Sticky">How it sticks, when it's a box that sticks to the top as the page is scrolled.</param>
public sealed record MapLayer(IReadOnlyList<int>? Boxes, IReadOnlyList<int>? Pieces, MapSticky? Sticky = null);

/// <summary>A box that sticks to the top: where it would be if it didn't, and where it stops.</summary>
/// <param name="Y">Its top, where the page's flow has it.</param>
/// <param name="Top">How far below the top of what shows it stops.</param>
public sealed record MapSticky(float Y, float Top);

/// <summary>Where pgmk drew everything, in pixels from the page's top-left corner, as it reports it.</summary>
/// <param name="Width">How wide the page is laid out.</param>
/// <param name="Height">How tall the whole page is, drawn or not.</param>
/// <param name="Looks">
/// How its text looks, for design warnings, when the request asked; <see langword="null"/> when it didn't, or from a
/// pgmk too old to say.
/// </param>
/// <param name="Layers">
/// What's drawn over what, first to last; <see langword="null"/> for a page that's all one layer, or from a pgmk too
/// old to say.
/// </param>
public sealed record PageMap(float Width, float Height, IReadOnlyList<MapBox> Boxes, IReadOnlyList<MapPiece> Pieces,
    IReadOnlyList<MapLook>? Looks = null, IReadOnlyList<MapLayer>? Layers = null);

/// <summary>pgmk's answer to a request: where everything went, or why it couldn't draw.</summary>
public sealed record RenderReply(PageMap? Map, string? Error)
{
    /// <summary>Reads one line of pgmk's answers.</summary>
    /// <exception cref="RendererException">The line isn't an answer pgmk gives.</exception>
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

/// <summary>How Nuvo and pgmk write JSON to each other.</summary>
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

/// <summary>Why pgmk couldn't be used.</summary>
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

/// <summary>pgmk couldn't be started, stopped, or didn't answer as it should. The app turns <see cref="Problem"/> into words.</summary>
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

    /// <summary>More about it, such as what pgmk last said on standard error, or <see langword="null"/>.</summary>
    public string? Detail { get; }

    /// <summary>What pgmk said on standard error before it failed, or <see langword="null"/>.</summary>
    public string? Said { get; init; }
}
