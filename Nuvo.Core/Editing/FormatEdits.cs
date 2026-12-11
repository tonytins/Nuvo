using System.Text;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Editing;

/// <summary>A formatting edit, and the selection after it, over the same text.</summary>
public sealed record FormatEdit(TextEdit Edit, int Start, int End);

/// <summary>
/// The edits that mark text up in the design view: <c>&lt;strong&gt;</c>, <c>&lt;em&gt;</c>, and links, added to a
/// selection or taken away. They say what the text is, never only how it looks, as the WYSIWYM rule has it.
/// </summary>
/// <remarks>
/// A selection that crosses tags is marked up in pieces that each nest properly: inside an element it only partly
/// covers, and inside each block, never around one. The same kind of element wholly inside a piece is taken away, so
/// nothing is strong twice. Every other tag stays as it's written. The changes are made as one edit, from the first to
/// the last, so one Undo takes them back.
/// </remarks>
public static class FormatEdits
{
    /// <summary>The elements that make text strong: <c>strong</c>, and <c>b</c>, which older pages use for it.</summary>
    public static IReadOnlyCollection<string> Strong { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "strong", "b" };

    /// <summary>The elements that emphasize text: <c>em</c>, and <c>i</c>, which older pages use for it.</summary>
    public static IReadOnlyCollection<string> Emphasis { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "em", "i" };

    /// <summary>Links: <c>a</c>.</summary>
    public static IReadOnlyCollection<string> Links { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a" };

    /// <summary>
    /// Marks the selection from <paramref name="start"/> to <paramref name="end"/>, in either order, up as
    /// <paramref name="name"/>, such as <c>strong</c>; or, when one of <paramref name="alike"/> already holds all of
    /// it, takes that element away from the selection. With only a caret, takes away the element the caret is in.
    /// </summary>
    /// <exception cref="FormatEditException">
    /// The selection isn't in the page's text, or there's only a caret and no such element around it.
    /// </exception>
    public static FormatEdit Toggle(PageStructure structure, int start, int end, string name, IReadOnlyCollection<string> alike)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(alike);
        var (from, to) = Ordered(structure, start, end);
        if (Markup.RunIndexAt(structure, from) is null)
            throw new FormatEditException(FormatEditProblem.NotInText);
        if (Around(structure, from, to, alike) is { } formatted)
            return Unwrap(structure, from, to, formatted, whole: from == to);
        if (from == to)
            throw new FormatEditException(FormatEditProblem.NothingSelected);
        return Wrap(structure, from, to, $"<{name}>", name, alike);
    }

    /// <summary>
    /// Makes the selection a link with an empty <c>href</c>, for the Properties panel's Link to fill in. Links
    /// wholly inside it are taken away, since a link can't hold another.
    /// </summary>
    /// <exception cref="FormatEditException">The selection isn't in the page's text, or nothing is selected.</exception>
    public static FormatEdit Link(PageStructure structure, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var (from, to) = Ordered(structure, start, end);
        if (Markup.RunIndexAt(structure, from) is null)
            throw new FormatEditException(FormatEditProblem.NotInText);
        if (from == to)
            throw new FormatEditException(FormatEditProblem.NothingSelected);
        return Wrap(structure, from, to, "<a href=\"\">", "a", Links);
    }

    /// <summary>Takes away the whole link around the caret or the selection, keeping its text.</summary>
    /// <exception cref="FormatEditException">There's no link around it.</exception>
    public static FormatEdit Unlink(PageStructure structure, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var (from, to) = Ordered(structure, start, end);
        if (Around(structure, from, to, Links) is not { } link)
            throw new FormatEditException(FormatEditProblem.NotFormatted);
        return Unwrap(structure, from, to, link, whole: true);
    }

    /// <summary>
    /// The innermost element named one of <paramref name="names"/> whose content holds all of
    /// <paramref name="start"/> to <paramref name="end"/>, as its index, or <see langword="null"/>.
    /// </summary>
    public static int? Around(PageStructure structure, int start, int end, IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(names);
        var (from, to) = Ordered(structure, start, end);
        if (structure.ElementAround(from, to) is not { } inner)
            return null;
        var chain = structure.AncestorsOf(inner);
        for (var at = chain.Count - 1; at >= 0; at--)
        {
            var element = structure.Elements[chain[at]];
            if (names.Contains(element.Name) && element.StartTagEnd <= from && to <= Markup.ContentEnd(structure.Text, element))
                return chain[at];
        }

        return null;
    }

    // Marks from to to up in pieces that each nest properly. Works through the elements the selection only partly
    // covers with a stack, since pages nest deep.
    private static FormatEdit Wrap(PageStructure structure, int from, int to, string startTag, string name, IReadOnlyCollection<string> alike)
    {
        var text = structure.Text;
        List<Change> changes = [];
        Stack<(int From, int To, int? Container)> work = new();
        work.Push((from, to, structure.ElementAround(from, to)));
        while (work.TryPop(out var piece))
        {
            var (start, end, container) = piece;
            if (end <= start)
                continue;
            // The selection's ends inside elements it only partly covers are marked up inside them; what's already
            // marked up that way is left as it is.
            var startChild = ChildHolding(structure, container, start);
            var endChild = ChildHolding(structure, container, end);
            if (startChild is { } only && startChild == endChild)
            {
                if (!alike.Contains(structure.Elements[only].Name))
                    work.Push((start, end, only));
                continue;
            }

            if (startChild is { } first)
            {
                var element = structure.Elements[first];
                if (!alike.Contains(element.Name))
                    work.Push((start, Markup.ContentEnd(text, element), first));
                start = element.End;
            }

            if (endChild is { } last)
            {
                var element = structure.Elements[last];
                if (!alike.Contains(element.Name))
                    work.Push((element.StartTagEnd, end, last));
                end = element.Start;
            }

            // Between them, the container's own text and the elements wholly inside, marked up together between
            // blocks; each block's content is marked up inside it.
            int? groupStart = null;
            var groupEnd = 0;
            foreach (var (itemStart, itemEnd, block) in Items(structure, container, start, end))
            {
                if (block is { } inside)
                {
                    Flush();
                    var element = structure.Elements[inside];
                    work.Push((element.StartTagEnd, Markup.ContentEnd(text, element), inside));
                    continue;
                }

                groupStart ??= itemStart;
                groupEnd = itemEnd;
            }

            Flush();

            void Flush()
            {
                if (groupStart is { } at && Markup.HasContent(structure, at, groupEnd))
                {
                    changes.Add(new Change(at, 0, startTag));
                    changes.Add(new Change(groupEnd, 0, $"</{name}>"));
                    foreach (var element in structure.Elements)
                    {
                        if (element.Start >= groupEnd)
                            break;
                        if (element.Start < at || element.End > groupEnd || !alike.Contains(element.Name))
                            continue;
                        changes.Add(new Change(element.Start, element.StartTagEnd - element.Start, ""));
                        if (Markup.EndTagStart(text, element) is { } endTag)
                            changes.Add(new Change(endTag, element.End - endTag, ""));
                    }
                }

                groupStart = null;
            }
        }

        return Made(text, changes, from, to);
    }

    // Takes the element at formatted away from from to to: wholly, or, for part of it, by closing it before the
    // part and opening it again after, with the elements inside it that the ends are in. An end with nothing of the
    // element's beyond it takes the element's own tag away instead.
    private static FormatEdit Unwrap(PageStructure structure, int from, int to, int formatted, bool whole)
    {
        var text = structure.Text;
        var element = structure.Elements[formatted];
        if (element.Start < 0 || element.StartTagEnd > text.Length || element.StartTagEnd <= element.Start
            || text[element.Start] != '<' || text[element.StartTagEnd - 1] != '>')
            throw new FormatEditException(FormatEditProblem.NotFormatted);

        var chainFrom = Inside(structure, formatted, from);
        var chainTo = Inside(structure, formatted, to);
        var keepsBefore = !whole && (chainFrom.Count > 0 || Markup.HasContent(structure, element.StartTagEnd, from));
        var keepsAfter = !whole && (chainTo.Count > 0 || Markup.HasContent(structure, to, Markup.ContentEnd(text, element)));
        List<Change> changes = [];
        if (keepsBefore)
            changes.Add(new Change(from, 0, Close(structure, chainFrom) + $"</{element.Name}>" + Open(structure, chainFrom)));
        else
            changes.Add(new Change(element.Start, element.StartTagEnd - element.Start, ""));
        if (keepsAfter)
            changes.Add(new Change(to, 0, Close(structure, chainTo) + Markup.StartTagWithoutId(text, element) + Open(structure, chainTo)));
        else if (Markup.EndTagStart(text, element) is { } endTag)
            changes.Add(new Change(endTag, element.End - endTag, ""));
        return Made(text, changes, from, to);
    }

    // The elements inside formatted that place is in, outermost first.
    private static List<int> Inside(PageStructure structure, int formatted, int place)
    {
        if (Markup.RunIndexAt(structure, place) is not { } index || structure.Texts[index].Parent is not { } parent)
            return [];
        var chain = structure.AncestorsOf(parent);
        var at = -1;
        for (var step = 0; step < chain.Count; step++)
        {
            if (chain[step] == formatted)
                at = step;
        }

        return at < 0 ? [] : [.. chain.Skip(at + 1)];
    }

    private static string Close(PageStructure structure, List<int> chain)
    {
        var closing = new StringBuilder();
        for (var at = chain.Count - 1; at >= 0; at--)
            closing.Append("</").Append(structure.Elements[chain[at]].Name).Append('>');
        return closing.ToString();
    }

    private static string Open(PageStructure structure, List<int> chain) =>
        string.Concat(chain.Select(element => Markup.StartTagWithoutId(structure.Text, structure.Elements[element])));

    // The element directly inside container whose content place is strictly inside, if any.
    private static int? ChildHolding(PageStructure structure, int? container, int place)
    {
        foreach (var child in structure.ChildrenOf(container))
        {
            var element = structure.Elements[child];
            if (element.Start < place && place < element.End)
                return child;
        }

        return null;
    }

    // From start to end in container, which holds only the container's own text and whole elements: each run's part
    // and each element, in order, with the element's index when it's a block.
    private static List<(int Start, int End, int? Block)> Items(PageStructure structure, int? container, int start, int end)
    {
        List<(int Start, int End, int? Block)> items = [];
        foreach (var run in structure.Texts)
        {
            if (run.Start >= end)
                break;
            if (run.Parent == container && run.End > start)
                items.Add((Math.Max(run.Start, start), Math.Min(run.End, end), null));
        }

        foreach (var child in structure.ChildrenOf(container))
        {
            var element = structure.Elements[child];
            if (element.Start >= start && element.End <= end)
                items.Add((element.Start, element.End, Markup.Blocks.Contains(element.Name) ? child : null));
        }

        items.Sort((one, other) => one.Start.CompareTo(other.Start));
        return items;
    }

    // The changes as one edit, from the first to the last, and the selection over the same text: its start after
    // what's put in where it starts, so inside a new element, and its end before what's put in where it ends.
    private static FormatEdit Made(string text, List<Change> changes, int from, int to)
    {
        if (changes.Count == 0)
            return new FormatEdit(new TextEdit(from, 0, ""), from, to);
        changes.Sort((one, other) => one.Offset != other.Offset ? one.Offset.CompareTo(other.Offset) : one.Length.CompareTo(other.Length));
        var first = changes[0].Offset;
        var last = changes.Max(change => change.Offset + change.Length);
        var written = new StringBuilder();
        var at = first;
        var start = from;
        var end = to;
        foreach (var change in changes)
        {
            // Changes never overlap; one that did would be a mistake here, and is left out rather than garbling the page.
            if (change.Offset < at)
                continue;
            written.Append(text, at, change.Offset - at).Append(change.Text);
            at = change.Offset + change.Length;
            var grows = change.Text.Length - change.Length;
            if (change.Offset < from || (change.Offset == from && change.Length == 0))
                start += grows;
            if (change.Offset + change.Length <= to && !(change.Length == 0 && change.Offset == to))
                end += grows;
        }

        written.Append(text, at, last - at);
        return new FormatEdit(new TextEdit(first, last - first, written.ToString()), start, Math.Max(start, end));
    }

    private static (int From, int To) Ordered(PageStructure structure, int start, int end)
    {
        var length = structure.Text.Length;
        start = Math.Clamp(start, 0, length);
        end = Math.Clamp(end, 0, length);
        return start <= end ? (start, end) : (end, start);
    }

    private readonly record struct Change(int Offset, int Length, string Text);
}
