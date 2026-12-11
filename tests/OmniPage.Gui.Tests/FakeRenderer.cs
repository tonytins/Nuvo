using System.Globalization;
using System.Text.RegularExpressions;
using OmniPage.Core.Rendering;

namespace OmniPage.Gui.Tests;

/// <summary>
/// A stand-in for omnipage-render that needs no display, after Depot's: every element that isn't in the head is a box
/// of its own, one under the other, 20 pixels tall or as tall as a <c>height</c> in pixels in its <c>style</c> says,
/// and the picture is one white pixel. Answers come at once, so a test's change is drawn before its next line.
/// </summary>
public sealed partial class FakeRenderer
{
    private static readonly HashSet<string> NotDrawn = ["head", "title", "style", "script", "link", "meta"];

    // A PNG of one white pixel.
    private static readonly byte[] Pixel = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8/5+hHgAHggJ/PchI7wAAAABJRU5ErkJggg==");

    /// <summary>What every window a test makes draws with, unless it's given another.</summary>
    public static FakeRenderer Shared { get; } = new();

    /// <summary>Every request it was asked to draw, in order.</summary>
    public List<RenderRequest> Requests { get; } = [];

    /// <summary>Thrown by the next request in place of an answer, as when omnipage-render fails.</summary>
    public Exception? FailNext { get; set; }

    /// <summary>The error the next request is answered with, as when omnipage-render refuses a page.</summary>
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
        float y = 0;
        for (var index = 0; index < request.Nodes.Count; index++)
        {
            var node = request.Nodes[index];
            if ((node.Parent is { } parent && hidden[parent]) || (node.Name is { } named && NotDrawn.Contains(named)))
            {
                hidden[index] = true;
                continue;
            }

            if (node.Name is null)
                continue;
            var height = HeightOf(node) ?? 20;
            boxes.Add(new MapBox(index, 8, y, request.Width - 16, height));
            y += height;
        }

        File.WriteAllBytes(request.Output, Pixel);
        return Task.FromResult(new RenderReply(new PageMap(request.Width, y, boxes, []), null));
    }

    private static float? HeightOf(PageNode node) =>
        node.Attributes?.GetValueOrDefault("style") is { } style && HeightPattern().Match(style) is { Success: true } found
            ? float.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture)
            : null;

    [GeneratedRegex(@"height:\s*(\d+)px")]
    private static partial Regex HeightPattern();
}
