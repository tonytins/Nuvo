using OmniPage.Core.Design;
using OmniPage.Core.Structure;

namespace OmniPage.Core.Rendering;

/// <summary>
/// A page ready for omnipage-render: its tree, and the stylesheets and images it uses that are beside it. Nothing is
/// fetched from the web; a reference to anything that isn't a file beside the page is left out, and drawn without.
/// </summary>
public sealed class DesignPage
{
    private DesignPage(PageTree tree, IReadOnlyDictionary<int, string> stylesheets, IReadOnlyDictionary<int, string> images)
    {
        Tree = tree;
        Stylesheets = stylesheets;
        Images = images;
    }

    public PageTree Tree { get; }

    /// <summary>The text of each stylesheet a <c>&lt;link&gt;</c> names that could be read, by the link's node.</summary>
    public IReadOnlyDictionary<int, string> Stylesheets { get; }

    /// <summary>The full path of each image an <c>&lt;img&gt;</c> names that's there, by the image's node.</summary>
    public IReadOnlyDictionary<int, string> Images { get; }

    /// <summary>
    /// Makes <paramref name="structure"/>'s tree and reads what it links to in <paramref name="folder"/>, the page's
    /// folder, or <see langword="null"/> for an untitled page. It reads files and takes time on a long page, so call it
    /// off the window's thread.
    /// </summary>
    public static async Task<DesignPage> PrepareAsync(PageStructure structure, string? folder, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var tree = PageTree.Make(structure);
        Dictionary<int, string> stylesheets = [];
        Dictionary<int, string> images = [];
        // A stylesheet linked twice is read once.
        Dictionary<string, string?> read = new(StringComparer.Ordinal);
        for (var node = 0; node < tree.Nodes.Count; node++)
        {
            if (tree.Nodes[node] is not { Name: { } name, Attributes: { } attributes })
                continue;
            if (name.Equals("link", StringComparison.OrdinalIgnoreCase) && IsStylesheet(attributes)
                && PageResources.Find(folder, attributes.GetValueOrDefault("href")) is { } sheet)
            {
                if (!read.TryGetValue(sheet, out var css))
                    read[sheet] = css = await PageResources.ReadStylesheetAsync(sheet, cancellation).ConfigureAwait(false);
                if (css is not null)
                    stylesheets[node] = css;
            }
            else if (name.Equals("img", StringComparison.OrdinalIgnoreCase)
                && PageResources.Find(folder, attributes.GetValueOrDefault("src")) is { } image && File.Exists(image))
            {
                images[node] = image;
            }
        }

        return new DesignPage(tree, stylesheets, images);
    }

    /// <summary>A request for the part of the page <paramref name="top"/> pixels down, as big as the view.</summary>
    public RenderRequest Request(float width, float top, float height, string output, int ticket) => new()
    {
        Nodes = Tree.Nodes,
        Stylesheets = Stylesheets.Count > 0 ? Stylesheets : null,
        Images = Images.Count > 0 ? Images : null,
        Width = width,
        Top = top,
        Height = height,
        Output = output,
        Ticket = ticket,
    };

    private static bool IsStylesheet(IReadOnlyDictionary<string, string> attributes) =>
        attributes.GetValueOrDefault("rel") is { } rel
        && rel.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("stylesheet", StringComparer.OrdinalIgnoreCase);
}
