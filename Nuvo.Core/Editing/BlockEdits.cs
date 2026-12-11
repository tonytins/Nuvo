using Nuvo.Core.Structure;

namespace Nuvo.Core.Editing;

/// <summary>
/// The edits the Properties panel makes to the blocks a selection is in: a paragraph's format, such as a heading;
/// its alignment; and lists. Like <see cref="FormatEdits"/>, each says what the text is, keeps every tag it needn't
/// change, and comes as one edit with the selection over the same text afterwards.
/// </summary>
public static class BlockEdits
{
    /// <summary>The alignments a block can be given, as CSS's <c>text-align</c> names them.</summary>
    public static IReadOnlyList<string> Alignments { get; } = ["left", "center", "right", "justify"];

    // Blocks Format changes between.
    internal static readonly HashSet<string> Formatted = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "h1", "h2", "h3", "h4", "h5", "h6", "pre",
    };

    // Blocks that can be aligned.
    internal static readonly HashSet<string> Aligned = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "h1", "h2", "h3", "h4", "h5", "h6", "pre", "div", "blockquote", "address", "li", "dd", "dt", "td", "th",
        "caption", "figcaption",
    };

    // Blocks that can be made into a list's items. A paragraph becomes one; the others go inside one.
    internal static readonly HashSet<string> Listable = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "h1", "h2", "h3", "h4", "h5", "h6", "pre", "div", "blockquote", "address",
    };

    internal static readonly HashSet<string> Lists = new(StringComparer.OrdinalIgnoreCase) { "ul", "ol" };

    /// <summary>
    /// Renames the paragraph, heading, or preformatted block that holds the selection, such as a paragraph into a
    /// heading, with <see cref="TagEdits.Rename"/>.
    /// </summary>
    /// <exception cref="FormatEditException">No such block holds the selection.</exception>
    /// <exception cref="TagEditException">The name isn't a tag's, or the block has no end tag of its own.</exception>
    public static FormatEdit Rename(PageStructure structure, int start, int end, string name)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(name);
        var (from, to) = Markup.Ordered(structure, start, end);
        if (Innermost(structure, Chain(structure, from, to), Formatted) is not { } block)
            throw new FormatEditException(FormatEditProblem.NoBlock);
        return Renamed(structure, structure.Elements[block], name, from, to);
    }

    /// <summary>
    /// Aligns the blocks the selection is in, with CSS's <c>text-align</c> in their <c>style</c>; with
    /// <paramref name="alignment"/> <see langword="null"/>, takes their alignment away. A block aligned with the
    /// older <c>align</c> attribute keeps it, changed or taken away, rather than having two.
    /// </summary>
    /// <exception cref="FormatEditException">The selection isn't in a block that can be aligned.</exception>
    public static FormatEdit Align(PageStructure structure, int start, int end, string? alignment)
    {
        ArgumentNullException.ThrowIfNull(structure);
        if (alignment is not null && !Alignments.Contains(alignment))
            throw new ArgumentException($"{alignment} isn't one of {nameof(Alignments)}.", nameof(alignment));
        var (from, to) = Markup.Ordered(structure, start, end);
        var blocks = Selected(structure, from, to, Aligned);
        if (blocks.Count == 0)
            throw new FormatEditException(FormatEditProblem.NoBlock);
        var text = structure.Text;
        List<Markup.Change> changes = [];
        foreach (var block in blocks)
        {
            if (Aligning(text, structure.Elements[block], alignment) is { IsEmpty: false } edit)
                changes.Add(new Markup.Change(edit.Offset, edit.Length, edit.Text));
        }

        return Markup.Made(text, changes, from, to);
    }

    /// <summary>
    /// Makes the blocks the selection is in a list of <paramref name="kind"/>, <c>ul</c> or <c>ol</c>; in such a
    /// list already, takes the list away, its items becoming paragraphs; in the other kind, changes its kind.
    /// </summary>
    /// <exception cref="FormatEditException">The selection isn't in a list or a block that can become one.</exception>
    /// <exception cref="TagEditException">The list's kind can't change because it has no end tag of its own.</exception>
    public static FormatEdit List(PageStructure structure, int start, int end, string kind)
    {
        ArgumentNullException.ThrowIfNull(structure);
        if (kind is not ("ul" or "ol"))
            throw new ArgumentException($"{kind} isn't ul or ol.", nameof(kind));
        var (from, to) = Markup.Ordered(structure, start, end);
        if (Innermost(structure, Chain(structure, from, to), Lists) is { } list)
        {
            var element = structure.Elements[list];
            return string.Equals(element.Name, kind, StringComparison.OrdinalIgnoreCase)
                ? Unlisted(structure, list, from, to)
                : Renamed(structure, element, kind, from, to);
        }

        var blocks = Selected(structure, from, to, Listable);
        if (blocks.Count == 0)
            throw new FormatEditException(FormatEditProblem.NoBlock);
        var text = structure.Text;
        Changes changes = new();
        var first = structure.Elements[blocks[0]];
        changes.Insert(first.Start, $"<{kind}>");
        var after = 0;
        foreach (var index in blocks)
        {
            var block = structure.Elements[index];
            if (string.Equals(block.Name, "p", StringComparison.OrdinalIgnoreCase) && AttributeEdits.StartTagIsAt(text, block))
            {
                changes.Add(block.Start + 1, 1, Cased(text, block.Start + 1, "li"));
                if (Markup.EndTagStart(text, block) is { } endTag)
                {
                    changes.Add(endTag + 2, 1, Cased(text, endTag + 2, "li"));
                    after = block.End;
                }
                else
                {
                    after = TrimmedEnd(text, block);
                    changes.Insert(after, "</li>");
                }
            }
            else
            {
                changes.Insert(block.Start, "<li>");
                changes.Insert(block.End, "</li>");
                after = block.End;
            }
        }

        changes.Insert(after, $"</{kind}>");
        return Markup.Made(text, changes.All, from, to);
    }

    /// <summary>
    /// What the Properties panel shows for the selection from <paramref name="start"/> to <paramref name="end"/>:
    /// the block Format names, the link, whether it's strong or emphasized, its alignment, and its list.
    /// </summary>
    public static TextProperties PropertiesOf(PageStructure structure, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var (from, to) = Markup.Ordered(structure, start, end);
        var chain = Chain(structure, from, to);
        var aligned = Selected(structure, from, to, Aligned);
        var list = Innermost(structure, chain, Lists);
        return new TextProperties(
            Innermost(structure, chain, Formatted),
            Innermost(structure, chain, FormatEdits.Links),
            chain.Any(index => FormatEdits.Strong.Contains(structure.Elements[index].Name)),
            chain.Any(index => FormatEdits.Emphasis.Contains(structure.Elements[index].Name)),
            aligned.Count > 0,
            aligned.Count > 0 ? AlignmentOf(structure.Elements[aligned[0]]) : null,
            list is not null || Selected(structure, from, to, Listable).Count > 0,
            list is { } shown ? structure.Elements[shown].Name : null);
    }

    /// <summary>
    /// How <paramref name="element"/> is aligned, in lower case: its <c>style</c>'s <c>text-align</c>, or its
    /// <c>align</c> attribute; <see langword="null"/> when it has neither.
    /// </summary>
    public static string? AlignmentOf(PageElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Attribute("style") is { } style && Declaration(style, "text-align") is { } declared)
            return declared.Trim().ToLowerInvariant();
        return element.Attribute("align")?.Trim().ToLowerInvariant();
    }

    // The element the selection is in, and those it's inside, outermost first.
    private static IReadOnlyList<int> Chain(PageStructure structure, int from, int to) =>
        structure.ElementAround(from, to) is { } inner ? structure.AncestorsOf(inner) : [];

    private static int? Innermost(PageStructure structure, IReadOnlyList<int> chain, IReadOnlyCollection<string> names)
    {
        for (var at = chain.Count - 1; at >= 0; at--)
        {
            if (names.Contains(structure.Elements[chain[at]].Name))
                return chain[at];
        }

        return null;
    }

    // The blocks named one of names that the selection is in: the one around its start, the one around its end, and
    // those beside them in between, where the two are in the same parent or lifted to it.
    private static List<int> Selected(PageStructure structure, int from, int to, IReadOnlyCollection<string> names)
    {
        var first = Innermost(structure, Chain(structure, from, from), names);
        var last = Innermost(structure, Chain(structure, to > from ? to - 1 : to, to > from ? to - 1 : to), names);
        if (first is not { } a || last is not { } b)
            return Innermost(structure, Chain(structure, from, to), names) is { } around ? [around] : [];
        if (a == b)
            return [a];

        var chainA = structure.AncestorsOf(a);
        var chainB = structure.AncestorsOf(b);
        var shared = 0;
        while (shared < chainA.Count && shared < chainB.Count && chainA[shared] == chainB[shared])
            shared++;
        // One holds the other: the outer one is the block.
        if (shared == chainA.Count)
            return [a];
        if (shared == chainB.Count)
            return [b];

        var top = chainA[shared];
        var bottom = chainB[shared];
        var depth = structure.Elements[top].Depth;
        List<int> blocks = [];
        for (var index = top; index <= bottom && index < structure.Elements.Count; index++)
        {
            var element = structure.Elements[index];
            if (element.Depth == depth && names.Contains(element.Name))
                blocks.Add(index);
        }

        return blocks;
    }

    // Renames an element, and maps the selection: past its start tag's name, it moves with the name's change in
    // length; past its end tag's name, with both.
    private static FormatEdit Renamed(PageStructure structure, PageElement element, string name, int from, int to)
    {
        var edit = TagEdits.Rename(structure.Text, element, name);
        if (edit.IsEmpty)
            return new FormatEdit(edit, from, to);
        var grows = name.Length - element.Name.Length;
        var endName = edit.Offset + edit.Length - element.Name.Length;
        int Map(int place) => place <= element.Start + 1 ? place : place <= endName ? place + grows : place + 2 * grows;
        return new FormatEdit(edit, Map(from), Map(to));
    }

    // Takes a list away: its tags go, and each of its items becomes a paragraph, or, when it holds blocks of its own,
    // loses its tags.
    private static FormatEdit Unlisted(PageStructure structure, int list, int from, int to)
    {
        var text = structure.Text;
        var element = structure.Elements[list];
        if (!AttributeEdits.StartTagIsAt(text, element))
            throw new TagEditException(TagEditProblem.TagNotFound, element.Name, element.Name);
        Changes changes = new();
        changes.Add(element.Start, element.StartTagEnd - element.Start, "");
        if (Markup.EndTagStart(text, element) is { } listEnd)
            changes.Add(listEnd, element.End - listEnd, "");

        for (var index = list + 1; index < structure.Elements.Count; index++)
        {
            var item = structure.Elements[index];
            if (item.Start >= element.End)
                break;
            if (item.Depth != element.Depth + 1 || !string.Equals(item.Name, "li", StringComparison.OrdinalIgnoreCase)
                || !AttributeEdits.StartTagIsAt(text, item))
                continue;
            var endTag = Markup.EndTagStart(text, item);
            if (HoldsBlocks(structure, index))
            {
                changes.Add(item.Start, item.StartTagEnd - item.Start, "");
                if (endTag is { } at)
                    changes.Add(at, item.End - at, "");
                continue;
            }

            changes.Add(item.Start + 1, 2, Cased(text, item.Start + 1, "p"));
            if (endTag is { } closing)
                changes.Add(closing + 2, 2, Cased(text, closing + 2, "p"));
            else
                changes.Insert(TrimmedEnd(text, item), "</p>");
        }

        return Markup.Made(text, changes.All, from, to);
    }

    private static bool HoldsBlocks(PageStructure structure, int index)
    {
        var item = structure.Elements[index];
        for (var inside = index + 1; inside < structure.Elements.Count; inside++)
        {
            var element = structure.Elements[inside];
            if (element.Start >= item.End)
                break;
            if (element.Depth == item.Depth + 1 && Markup.Blocks.Contains(element.Name))
                return true;
        }

        return false;
    }

    // The edit that aligns one block, or null when there's nothing to change.
    private static TextEdit? Aligning(string text, PageElement element, string? alignment)
    {
        var style = Find(element, "style");
        var align = Find(element, "align");
        if (align is not null && (style is null || Declaration(style.Value, "text-align") is null))
            return alignment is null ? AttributeEdits.Remove(text, element, align) : AttributeEdits.SetValue(text, element, align, alignment);
        if (style is null)
            return alignment is null ? null : AttributeEdits.Add(text, element, "style", $"text-align: {alignment}");
        var written = WithDeclaration(style.Value, "text-align", alignment);
        return string.IsNullOrWhiteSpace(written) ? AttributeEdits.Remove(text, element, style) : AttributeEdits.SetValue(text, element, style, written);
    }

    private static PageAttribute? Find(PageElement element, string name) =>
        element.Attributes.FirstOrDefault(attribute => string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase));

    // A declaration's value in a style attribute, or null. Declarations are told apart by ';', which is near enough:
    // one inside a url() or a string can only make a declaration go unfound, never change another.
    internal static string? Declaration(string style, string property)
    {
        foreach (var piece in style.Split(';'))
        {
            var colon = piece.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && piece[..colon].Trim().Equals(property, StringComparison.OrdinalIgnoreCase))
                return piece[(colon + 1)..];
        }

        return null;
    }

    // The style with property's value changed, added at the end, or, when value is null, taken away; everything else
    // in it stays as written.
    internal static string WithDeclaration(string style, string property, string? value)
    {
        var pieces = style.Split(';').ToList();
        var found = pieces.FindIndex(piece => piece.IndexOf(':', StringComparison.Ordinal) is var colon and > 0
            && piece[..colon].Trim().Equals(property, StringComparison.OrdinalIgnoreCase));
        if (found < 0)
        {
            if (value is null)
                return style;
            var kept = style.TrimEnd();
            var separator = kept.Length == 0 ? "" : kept.EndsWith(';') ? " " : "; ";
            return $"{kept}{separator}{property}: {value}";
        }

        if (value is null)
        {
            pieces.RemoveAt(found);
            var joined = string.Join(';', pieces);
            return found == 0 ? joined.TrimStart() : joined;
        }

        var declaration = pieces[found];
        var at = declaration.IndexOf(':', StringComparison.Ordinal) + 1;
        var old = declaration[at..];
        var lead = old.Length - old.TrimStart().Length;
        var trail = old.Length - old.TrimEnd().Length;
        pieces[found] = string.Concat(declaration.AsSpan(0, at), old.AsSpan(0, lead), value, old.AsSpan(old.Length - trail));
        return string.Join(';', pieces);
    }

    // A tag name written in the case of the one it replaces.
    private static string Cased(string text, int at, string name) =>
        at < text.Length && char.IsAsciiLetterUpper(text[at]) ? name.ToUpperInvariant() : name;

    // An element without an end tag of its own ends where its content does, less the whitespace before what follows.
    private static int TrimmedEnd(string text, PageElement element)
    {
        var end = Math.Min(element.End, text.Length);
        while (end > element.StartTagEnd && char.IsWhiteSpace(text[end - 1]))
            end--;
        return end;
    }

    // Changes for Markup.Made, where what's put in at one place is kept in the order it's put in.
    private sealed class Changes
    {
        public List<Markup.Change> All { get; } = [];

        public void Add(int offset, int length, string text) => All.Add(new Markup.Change(offset, length, text));

        public void Insert(int offset, string text)
        {
            var at = All.FindIndex(change => change.Offset == offset && change.Length == 0);
            if (at < 0)
                All.Add(new Markup.Change(offset, 0, text));
            else
                All[at] = All[at] with { Text = All[at].Text + text };
        }
    }
}

/// <summary>What the Properties panel shows for a selection, from <see cref="BlockEdits.PropertiesOf"/>.</summary>
/// <param name="Format">The paragraph, heading, or preformatted block it's in, as an element's index.</param>
/// <param name="Link">The link it's in, as an element's index.</param>
/// <param name="Strong">Whether it's inside a <c>strong</c> or <c>b</c>.</param>
/// <param name="Emphasis">Whether it's inside an <c>em</c> or <c>i</c>.</param>
/// <param name="CanAlign">Whether it's in a block that can be aligned.</param>
/// <param name="Alignment">The first such block's alignment, as <see cref="BlockEdits.AlignmentOf"/> gives it.</param>
/// <param name="CanList">Whether it's in a list, or in blocks that can become one.</param>
/// <param name="List">The kind of list it's in, <c>ul</c> or <c>ol</c>, or <see langword="null"/>.</param>
public sealed record TextProperties(
    int? Format,
    int? Link,
    bool Strong,
    bool Emphasis,
    bool CanAlign,
    string? Alignment,
    bool CanList,
    string? List);
