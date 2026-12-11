using OmniPage.Core.Structure;

namespace OmniPage.Core.Rendering;

/// <summary>
/// A page as omnipage-render reads it: its elements and runs of text as one list in the order they're written, each
/// naming its parent by its place in the list, so the renderer never reads HTML and never has to recurse. Each node
/// leads back to the page: an element to its index in the structure, a run of text to its characters' places.
/// </summary>
public sealed class PageTree
{
    // The elements whose text is taken as it's written, without working out character references.
    private static readonly HashSet<string> RawTextElements = new(StringComparer.OrdinalIgnoreCase) { "script", "style" };

    private readonly int?[] elements;
    private readonly DrawnText?[] texts;

    private PageTree(PageStructure structure, IReadOnlyList<PageNode> nodes, int?[] elements, DrawnText?[] texts)
    {
        Structure = structure;
        Nodes = nodes;
        this.elements = elements;
        this.texts = texts;
    }

    /// <summary>The structure the tree was made from.</summary>
    public PageStructure Structure { get; }

    /// <summary>The nodes, in the order they're written; a parent always comes before what's in it.</summary>
    public IReadOnlyList<PageNode> Nodes { get; }

    /// <summary>The element a node is, as its index in the structure's elements, or <see langword="null"/> for text or a node the tree hasn't.</summary>
    public int? ElementOf(int node) => node >= 0 && node < elements.Length ? elements[node] : null;

    /// <summary>The run of text a node is, or <see langword="null"/> for an element or a node the tree hasn't.</summary>
    public DrawnText? TextOf(int node) => node >= 0 && node < texts.Length ? texts[node] : null;

    /// <summary>Makes the tree of <paramref name="structure"/>'s page.</summary>
    public static PageTree Make(PageStructure structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var page = structure.Text;
        var count = structure.Elements.Count + structure.Texts.Count;
        var nodes = new List<PageNode>(count);
        var elements = new int?[count];
        var texts = new DrawnText?[count];
        // Each element's node, so what's inside it can name it.
        var nodeOfElement = new int[structure.Elements.Count];
        // The elements still open, by index, as the structure's children are worked out.
        var open = new Stack<int>();

        // Elements and runs are each in the order they start, and none starts where another does, so merging them
        // gives the order they're written.
        var nextElement = 0;
        var nextText = 0;
        while (nextElement < structure.Elements.Count || nextText < structure.Texts.Count)
        {
            var takeElement = nextText >= structure.Texts.Count
                || (nextElement < structure.Elements.Count && structure.Elements[nextElement].Start < structure.Texts[nextText].Start);
            if (takeElement)
            {
                var element = structure.Elements[nextElement];
                elements[nodes.Count] = nextElement;
                nodeOfElement[nextElement] = nodes.Count;
                nodes.Add(new PageNode(element.Name, null, ParentOf(element), AttributesOf(element)));
                nextElement++;
            }
            else
            {
                var run = structure.Texts[nextText];
                var raw = run.Parent is { } parent && RawTextElements.Contains(structure.Elements[parent].Name);
                var text = DrawnText.Read(page, run, raw);
                texts[nodes.Count] = text;
                nodes.Add(new PageNode(null, text.Text, run.Parent is { } inside ? nodeOfElement[inside] : null));
                nextText++;
            }
        }

        return new PageTree(structure, nodes, elements, texts);

        // An element's attributes by name, in lower case, the first of two with one name winning, as browsers have it,
        // with their character references worked out; none when it has none.
        static IReadOnlyDictionary<string, string>? AttributesOf(PageElement element)
        {
            if (element.Attributes.Count == 0)
                return null;
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var attribute in element.Attributes)
                attributes.TryAdd(attribute.Name.ToLowerInvariant(), DrawnText.Read(attribute.Value, new PageText(null, 0, attribute.Value.Length)).Text);
            return attributes;
        }

        // An element's parent is the nearest element before it that's one level shallower.
        int? ParentOf(PageElement element)
        {
            while (open.Count > element.Depth)
                open.Pop();
            var parent = open.Count == 0 ? (int?)null : nodeOfElement[open.Peek()];
            open.Push(nextElement);
            return parent;
        }
    }
}

/// <summary>
/// One node of a <see cref="PageTree"/>: an element, with its <see cref="Name"/> and <see cref="Attributes"/>, or a run
/// of text, with its <see cref="Text"/> as it's drawn.
/// </summary>
/// <param name="Parent">The node it's in, by its place in the list, or <see langword="null"/> for none.</param>
/// <param name="Attributes">
/// An element's attributes by name, in lower case, with their character references worked out, the first of two with
/// one name winning; <see langword="null"/> for an element without any, and for text.
/// </param>
public sealed record PageNode(string? Name, string? Text, int? Parent, IReadOnlyDictionary<string, string>? Attributes = null);
