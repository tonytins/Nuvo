using System.Globalization;
using System.Text.RegularExpressions;
using Nuvo.Core.Rendering;

namespace Nuvo.Gui.Tests;

/// <summary>
/// A stand-in for pgmk that needs no display, after Depot's: every element that isn't in the head is a box
/// of its own, one under the other, 20 pixels tall or as tall as a <c>height</c> in pixels in its <c>style</c> says,
/// and every run of text that isn't only whitespace is a line of its own, 20 pixels tall, from 8 pixels in, each
/// character 8 pixels wide. Each run looks as its parent's <c>style</c> says, by <c>color: #rrggbb</c> and
/// <c>font-size: Npx</c>, black and 16 pixels without, on white, when the request asks for looks. The picture is one white pixel. Answers come at once,
/// so a test's change is drawn before its next line.
/// </summary>
public sealed partial class FakeRenderer
{
    private static readonly HashSet<string> NotDrawn = ["head", "title", "style", "script", "link", "meta"];

    // A PNG of one white pixel.
    private static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8/5+hHgAHggJ/PchI7wAAAABJRU5ErkJggg==");

    /// <summary>How wide each character is drawn.</summary>
    public const float CharacterWidth = 8;

    /// <summary>How tall each line of text is, and each box without a height of its own.</summary>
    public const float LineHeight = 20;

    /// <summary>What every window a test makes draws with, unless it's given another.</summary>
    public static FakeRenderer Shared { get; } = new();

    /// <summary>Every request it was asked to draw, in order.</summary>
    public List<RenderRequest> Requests { get; } = [];

    /// <summary>Thrown by the next request in place of an answer, as when pgmk fails.</summary>
    public Exception? FailNext { get; set; }

    /// <summary>The error the next request is answered with, as when pgmk refuses a page.</summary>
    public string? RefuseNext { get; set; }

    public Task<RenderReply> RenderAsync(RenderRequest request)
    {
        Requests.Add(request);
        if (FailNext is { } failure)
        {
            FailNext = null;
            return Task.FromException<RenderReply>(failure);
        }

        if (RefuseNext is { } refusal)
        {
            RefuseNext = null;
            return Task.FromResult(new RenderReply(null, refusal));
        }

        var hidden = new bool[request.Nodes.Count];
        List<MapBox> boxes = [];
        List<MapPiece> pieces = [];
        List<MapLook> looks = [];
        float y = 0;
        for (var index = 0; index < request.Nodes.Count; index++)
        {
            var node = request.Nodes[index];
            if ((node.Parent is { } parent && hidden[parent]) || (node.Name is { } named && NotDrawn.Contains(named)))
            {
                hidden[index] = true;
                continue;
            }

            if (node.Text is { } text)
            {
                if (string.IsNullOrWhiteSpace(text))
                    continue;
                // As pgmk's map does, only a line in the picture says how far each character moves the pen.
                var shows = y + LineHeight > request.Top && y < request.Top + request.Height;
                pieces.Add(new MapPiece(index, 0, text.Length, 8, y, text.Length * CharacterWidth, LineHeight,
                    shows ? [.. Enumerable.Repeat(CharacterWidth, text.Length)] : []));
                var parentNode = node.Parent is { } at ? request.Nodes[at] : null;
                looks.Add(new MapLook(index, Match(ColorPattern(), parentNode) ?? "#000000", "#ffffff",
                    Match(SizePattern(), parentNode) is { } size ? float.Parse(size, CultureInfo.InvariantCulture) : 16, false));
                y += LineHeight;
                continue;
            }

            var height = HeightOf(node) ?? LineHeight;
            boxes.Add(new MapBox(index, 8, y, request.Width - 16, height));
            y += height;
        }

        File.WriteAllBytes(request.Output, Pixel);
        return Task.FromResult(new RenderReply(new PageMap(request.Width, y, boxes, pieces, request.Looks == true ? looks : null), null));
    }

    private static float? HeightOf(PageNode node) =>
        Match(HeightPattern(), node) is { } found ? float.Parse(found, CultureInfo.InvariantCulture) : null;

    // What the pattern's group finds in the node's style, if anything.
    private static string? Match(Regex pattern, PageNode? node) =>
        node?.Attributes?.GetValueOrDefault("style") is { } style && pattern.Match(style) is { Success: true } found
            ? found.Groups[1].Value
            : null;

    [GeneratedRegex(@"height:\s*(\d+)px")]
    private static partial Regex HeightPattern();

    [GeneratedRegex(@"(?<!-)color:\s*(#[0-9a-f]{6})")]
    private static partial Regex ColorPattern();

    [GeneratedRegex(@"font-size:\s*(\d+(?:\.\d+)?)px")]
    private static partial Regex SizePattern();
}
