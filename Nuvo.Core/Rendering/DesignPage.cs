using System.Text.RegularExpressions;
using Nuvo.Core.Design;
using Nuvo.Core.Structure;
using Nuvo.Core.Styles;

namespace Nuvo.Core.Rendering;

/// <summary>
/// A page ready for pgmk: its tree, and the stylesheets and images it uses that are beside it. Nothing is
/// fetched from the web; a reference to anything that isn't a file beside the page is left out, and drawn without.
/// </summary>
public sealed partial class DesignPage
{
    private DesignPage(
        PageTree tree, IReadOnlyDictionary<int, string> stylesheets, IReadOnlyDictionary<int, string> images,
        IReadOnlyDictionary<string, string> backgroundImages)
    {
        Tree = tree;
        Stylesheets = stylesheets;
        Images = images;
        BackgroundImages = backgroundImages;
    }

    public PageTree Tree { get; }

    /// <summary>The text of each stylesheet a <c>&lt;link&gt;</c> names that could be read, by the link's node.</summary>
    public IReadOnlyDictionary<int, string> Stylesheets { get; }

    /// <summary>The full path of each image an <c>&lt;img&gt;</c> names that's there, by the image's node.</summary>
    public IReadOnlyDictionary<int, string> Images { get; }

    /// <summary>
    /// The full path of each file a <c>url()</c> in the page's styles names that's there, by the address as written:
    /// a full path in a linked stylesheet, whose <c>url()</c>s are relative to it and so are rewritten in
    /// <see cref="Stylesheets"/>, and as the page writes it in a <c>&lt;style&gt;</c> or <c>style</c> attribute.
    /// </summary>
    public IReadOnlyDictionary<string, string> BackgroundImages { get; }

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
        Dictionary<string, string> backgrounds = new(StringComparer.Ordinal);
        for (var node = 0; node < tree.Nodes.Count; node++)
        {
            // A <style>'s text, whose url()s are the page's own.
            if (tree.Nodes[node] is { Text: { } text, Parent: { } parent }
                && tree.Nodes[parent].Name?.Equals("style", StringComparison.OrdinalIgnoreCase) == true)
                FindUrls(text, folder, backgrounds);
            if (tree.Nodes[node] is not { Name: { } name, Attributes: { } attributes })
                continue;
            if (attributes.GetValueOrDefault("style") is { } own && !name.Equals("link", StringComparison.OrdinalIgnoreCase))
                FindUrls(own, folder, backgrounds);
            if (name.Equals("link", StringComparison.OrdinalIgnoreCase) && IsStylesheet(attributes)
                && PageResources.Find(folder, attributes.GetValueOrDefault("href")) is { } sheet)
            {
                if (!read.TryGetValue(sheet, out var css))
                    read[sheet] = css = await PageResources.ReadStylesheetAsync(sheet, cancellation).ConfigureAwait(false);
                if (css is not null)
                    stylesheets[node] = WithFullUrls(css, Path.GetDirectoryName(sheet), backgrounds);
            }
            else if (name.Equals("img", StringComparison.OrdinalIgnoreCase)
                && PageResources.Find(folder, attributes.GetValueOrDefault("src")) is { } image && File.Exists(image))
            {
                images[node] = image;
            }
        }

        return new DesignPage(tree, stylesheets, images, backgrounds);
    }

    /// <summary>
    /// A request for the part of the page <paramref name="top"/> pixels down, as big as the view, in
    /// <paramref name="colorScheme"/>, its top <paramref name="coveredTop"/> pixels covered; with
    /// <paramref name="looks"/>, asking how its text looks too.
    /// </summary>
    public RenderRequest Request(float width, float top, float height, string output, int ticket, ColorScheme colorScheme,
        bool looks = false, float coveredTop = 0) => new()
    {
        Nodes = Tree.Nodes,
        Stylesheets = Stylesheets.Count > 0 ? Stylesheets : null,
        Images = Images.Count > 0 ? Images : null,
        BackgroundImages = BackgroundImages.Count > 0 ? BackgroundImages : null,
        Width = width,
        Top = top,
        CoveredTop = coveredTop,
        Height = height,
        Output = output,
        Ticket = ticket,
        Looks = looks ? true : null,
        ColorScheme = colorScheme,
    };

    private static bool IsStylesheet(IReadOnlyDictionary<string, string> attributes) =>
        attributes.GetValueOrDefault("rel") is { } rel
        && rel.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("stylesheet", StringComparer.OrdinalIgnoreCase);

    // A url(), with its address in quotes or without; what's between the parentheses is the address, as pgmk reads it.
    [GeneratedRegex("""url\(\s*(?:"(?<address>[^"]*)"|'(?<address>[^']*)'|(?<address>[^)\s'"]*))\s*\)""", RegexOptions.IgnoreCase)]
    private static partial Regex Url();

    // Notes each url() in css that names a file beside folder, by its address as written.
    private static void FindUrls(string css, string? folder, Dictionary<string, string> found)
    {
        foreach (Match match in Url().Matches(css))
        {
            var address = match.Groups["address"].Value.Trim();
            if (address.Length > 0 && PageResources.Find(folder, address) is { } path && File.Exists(path))
                found.TryAdd(address, path);
        }
    }

    // A linked stylesheet's url()s are relative to it, not the page, so each that names a file is written as its full
    // path, in quotes, and noted by it. This changes only the copy pgmk draws from, never the file.
    private static string WithFullUrls(string css, string? sheetFolder, Dictionary<string, string> found) =>
        Url().Replace(css, match =>
        {
            var address = match.Groups["address"].Value.Trim();
            if (address.Length == 0 || PageResources.Find(sheetFolder, address) is not { } path || !File.Exists(path)
                || path.Contains('"', StringComparison.Ordinal))
                return match.Value;
            // CSS reads a backslash as an escape, so a Windows path is written with slashes, which Windows takes too.
            var written = path.Replace('\\', '/');
            found.TryAdd(written, path);
            return $"url(\"{written}\")";
        });
}
