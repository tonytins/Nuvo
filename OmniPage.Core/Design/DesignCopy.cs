using System.Globalization;
using System.Text;
using OmniPage.Core.Editing;
using OmniPage.Core.Structure;

namespace OmniPage.Core.Design;

/// <summary>
/// The copy of a page that the design view draws. It's the page's text with three kinds of change, none of which
/// is ever saved or shown as text:
/// <list type="bullet">
/// <item>an <c>id</c> for each element that has none, so the drawing can say where each element is;</item>
/// <item>the end tags the page leaves out, where Html Agility Pack works them out, since HtmlRenderer never does,
/// and would otherwise draw <c>&lt;td&gt;a&lt;td&gt;b</c> as one cell inside another;</item>
/// <item>frames' sources renamed, since HtmlRenderer fetches what a frame shows from the web itself.</item>
/// </list>
/// </summary>
/// <remarks>
/// An element keeps an <c>id</c> of its own, so the page's own style rules for it still apply; one whose <c>id</c>
/// is shared with another element can't be told apart from it, so it has none in <see cref="Ids"/>.
/// </remarks>
public sealed class DesignCopy
{
    /// <summary>How the <c>id</c>s the copy gives elements begin; the element's index follows.</summary>
    public const string IdPrefix = "omnipage-element-";

    /// <summary>What a frame's <c>src</c> is renamed to in the copy, so it isn't loaded.</summary>
    public const string UnloadedSource = "data-omnipage-src";

    // The elements HtmlRenderer treats as having no content, and so never as open, and never gives an end tag.
    private static readonly HashSet<string> EmptyElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "basefont", "br", "col", "frame", "hr", "img", "input", "isindex", "link", "meta", "param",
    };

    private DesignCopy(PageStructure structure, string html, string?[] ids, int nesting)
    {
        Structure = structure;
        Html = html;
        Ids = ids;
        Nesting = nesting;
    }

    /// <summary>The structure the copy was made from; <see cref="Ids"/> follows its elements.</summary>
    public PageStructure Structure { get; }

    /// <summary>The text to draw.</summary>
    public string Html { get; }

    /// <summary>
    /// The <c>id</c> each element has in <see cref="Html"/>, by its index in the structure, or <see langword="null"/>
    /// for one that can't be found by it: one whose start tag is unfinished, or whose own <c>id</c> is shared or empty.
    /// </summary>
    public IReadOnlyList<string?> Ids { get; }

    /// <summary>
    /// The most elements HtmlRenderer can have open at once drawing <see cref="Html"/>, at most; it errs high. An
    /// element still without an end tag, such as one written <c>&lt;div/&gt;</c>, is counted as never closing.
    /// </summary>
    public int Nesting { get; }

    /// <summary>Makes the copy of <paramref name="structure"/>'s page.</summary>
    public static DesignCopy Make(PageStructure structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var text = structure.Text;
        var elements = structure.Elements;

        // How many elements have each id of their own, so a shared one, or one the copy would give, isn't used.
        var ownIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in elements)
        {
            if (OwnId(element) is { Length: > 0 } own)
                ownIds[own] = ownIds.GetValueOrDefault(own) + 1;
        }

        var ids = new string?[elements.Count];
        var closed = new bool[elements.Count];
        // Each change: where, how much it replaces, what with, and, for end tags at one place, inner ones first.
        var changes = new List<(int Offset, int Length, string Text, int Order)>();
        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            var finished = AttributeEdits.StartTagIsAt(text, element) && text[element.StartTagEnd - 1] == '>';
            if (OwnId(element) is { } own)
            {
                ids[index] = own.Length > 0 && ownIds[own] == 1 ? own : null;
            }
            else
            {
                var id = IdPrefix + index.ToString(CultureInfo.InvariantCulture);
                if (!ownIds.ContainsKey(id) && finished)
                {
                    changes.Add((element.Start + 1 + element.Name.Length, 0, $" id=\"{id}\"", 0));
                    ids[index] = id;
                }
            }

            if (element.Name is "iframe" or "frame")
            {
                foreach (var source in element.Attributes.Where(attribute => string.Equals(attribute.Name, "src", StringComparison.OrdinalIgnoreCase)))
                    changes.Add((source.NameStart, source.Name.Length, UnloadedSource, 0));
            }

            closed[index] = element.HasEndTag;
            // A start tag that closes itself, as in <div/>, gets none: if HtmlRenderer closes it too, the end tag
            // would close an element around it.
            if (!element.HasEndTag && finished && !EmptyElements.Contains(element.Name)
                && !(element.StartTagEnd >= 2 && text[element.StartTagEnd - 2] == '/'))
            {
                changes.Add((element.End, 0, $"</{element.Name}>", -element.Depth));
                closed[index] = true;
            }
        }

        // A start tag that never finishes runs to the end of the text; anything added after it would be inside it.
        var unfinished = elements.Where(element => AttributeEdits.StartTagIsAt(text, element) && text[element.StartTagEnd - 1] != '>')
            .Select(element => element.Start).DefaultIfEmpty(text.Length).Min();
        changes.RemoveAll(change => change.Offset > unfinished);
        changes.Sort((first, second) => first.Offset != second.Offset ? first.Offset.CompareTo(second.Offset) : first.Order.CompareTo(second.Order));
        var html = new StringBuilder(text.Length + changes.Sum(change => change.Text.Length));
        var copied = 0;
        foreach (var (offset, length, replacement, _) in changes)
        {
            // Changes never overlap; one that would, from places the text doesn't bear out, is left out.
            if (offset < copied || offset + length > text.Length)
                continue;
            html.Append(text, copied, offset - copied).Append(replacement);
            copied = offset + length;
        }

        html.Append(text, copied, text.Length - copied);
        return new DesignCopy(structure, html.ToString(), ids, MostOpen(elements, closed));
    }

    private static string? OwnId(PageElement element) =>
        element.Attributes.FirstOrDefault(attribute => string.Equals(attribute.Name, "id", StringComparison.OrdinalIgnoreCase))?.Value;

    // Goes through the start and end tags in order, opening each element that can have content and closing one at
    // its end tag, back to the innermost open element of that name, as HtmlRenderer does.
    private static int MostOpen(IReadOnlyList<PageElement> elements, bool[] closed)
    {
        var tags = new List<(int Offset, int Order, string Name)>(elements.Count * 2);
        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            if (EmptyElements.Contains(element.Name))
                continue;
            tags.Add((element.Start, 1, element.Name));
            // Ends at one place close inner elements first.
            if (closed[index])
                tags.Add((element.End, -element.Depth - 1, element.Name));
        }

        // An end tag that ends where the next tag starts comes first.
        tags.Sort((first, second) => first.Offset != second.Offset ? first.Offset.CompareTo(second.Offset) : first.Order.CompareTo(second.Order));

        var open = new List<string>();
        var openByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var most = 0;
        foreach (var (_, order, name) in tags)
        {
            if (order > 0)
            {
                open.Add(name);
                openByName[name] = openByName.GetValueOrDefault(name) + 1;
                most = Math.Max(most, open.Count);
                continue;
            }

            if (openByName.GetValueOrDefault(name) == 0)
                continue;
            string closing;
            do
            {
                closing = open[^1];
                open.RemoveAt(open.Count - 1);
                openByName[closing]--;
            }
            while (!string.Equals(closing, name, StringComparison.OrdinalIgnoreCase));
        }

        return most;
    }
}
