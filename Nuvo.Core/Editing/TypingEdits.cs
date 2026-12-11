using System.Text;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Editing;

/// <summary>A change typed in the design view, and where the caret goes after it.</summary>
public sealed record TypingEdit(TextEdit Edit, int Caret);

/// <summary>
/// The text edits that typing in the design view makes: characters typed at the caret or over a selection, Backspace
/// and Delete, and Enter. Each is one edit to the page's text that keeps every tag it doesn't have to change, so the
/// markup stays well formed.
/// </summary>
/// <remarks>
/// Places are the caret's: places in the page's text, inside a run of text. A selection that crosses tags loses its
/// text and the elements wholly inside it; the tags of elements that reach outside it stay. A block left with no text,
/// or a new one, gets <c>&amp;nbsp;</c>, so it's drawn and the caret has a line to go to; typing there replaces it.
/// </remarks>
public static class TypingEdits
{
    private const string Placeholder = "&nbsp;";

    // Elements that start a block of their own, whose tags Backspace and Delete don't cross yet.
    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "body", "caption", "center", "dd", "details", "dialog", "div",
        "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "head",
        "header", "hgroup", "hr", "html", "li", "main", "menu", "nav", "ol", "p", "pre", "section", "summary", "table",
        "tbody", "td", "tfoot", "th", "thead", "tr", "ul",
    };

    // The blocks Enter splits in two; elsewhere, it breaks the line.
    private static readonly HashSet<string> Splittable = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "h1", "h2", "h3", "h4", "h5", "h6", "li", "dt", "dd",
    };

    // Elements drawn as one thing, with no text inside, which Backspace and Delete remove whole.
    private static readonly HashSet<string> Objects = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "img", "wbr", "input", "iframe", "video", "audio", "object", "embed", "canvas", "select", "textarea",
    };

    // Text that's never typed in: it isn't drawn, or it's drawn as a field.
    private static readonly HashSet<string> NotTyped = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "textarea", "title",
    };

    /// <summary>
    /// Types <paramref name="typed"/> at the caret, or over the selection from <paramref name="start"/> to
    /// <paramref name="end"/>, in either order. <c>&amp;</c>, <c>&lt;</c>, and <c>&gt;</c> are written as references,
    /// and a space after a space as <c>&amp;nbsp;</c>, so it isn't collapsed into the one before; in <c>pre</c>,
    /// spaces and new lines are written as they are. Other control characters are left out.
    /// </summary>
    /// <exception cref="TypingEditException">The caret isn't in the page's text.</exception>
    public static TypingEdit Type(PageStructure structure, int start, int end, string typed)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(typed);
        var (from, to) = Ordered(structure, start, end);
        var run = RunAt(structure, from) ?? throw new TypingEditException(TypingEditProblem.NotInText);
        var kept = Kept(structure, from, to);
        var offset = from;
        var length = to - from;
        if (length == 0 && IsPlaceholder(structure, run))
        {
            offset = run.Start;
            length = run.End - run.Start;
        }

        var written = Escape(structure, run, typed, offset);
        return new TypingEdit(new TextEdit(offset, length, written + kept), offset + written.Length);
    }

    /// <summary>
    /// Deletes the selection from <paramref name="start"/> to <paramref name="end"/>, in either order: its text and the
    /// elements wholly inside it.
    /// </summary>
    /// <exception cref="TypingEditException">The selection doesn't start in the page's text.</exception>
    public static TypingEdit Delete(PageStructure structure, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var (from, to) = Ordered(structure, start, end);
        if (RunAt(structure, from) is null)
            throw new TypingEditException(TypingEditProblem.NotInText);
        return Remove(structure, from, to, from);
    }

    /// <summary>
    /// Backspace: deletes what's drawn just before the caret at <paramref name="place"/>, one character, a character
    /// reference, or a run of whitespace drawn as one space; across inline tags, the character beyond them, and a
    /// <c>&lt;br&gt;</c> or image whole.
    /// </summary>
    /// <exception cref="TypingEditException">
    /// The caret isn't in text, it's at a block's start, which would join two blocks, or there's nothing before it.
    /// </exception>
    public static TypingEdit DeleteBefore(PageStructure structure, int place)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var index = RunIndexAt(structure, place) ?? throw new TypingEditException(TypingEditProblem.NotInText);
        var run = structure.Texts[index];
        if (place > run.Start)
        {
            var drawn = DrawnText.Read(structure.Text, run);
            var at = drawn.IndexOf(place) - 1;
            if (at > 0 && char.IsLowSurrogate(drawn.Text[at]) && char.IsHighSurrogate(drawn.Text[at - 1]))
                at--;
            if (!InPre(structure, run) && IsCollapsible(drawn.Text[at]))
            {
                while (at > 0 && IsCollapsible(drawn.Text[at - 1]))
                    at--;
            }

            return Remove(structure, drawn.SourceOf(at), place, drawn.SourceOf(at));
        }

        // Before the page's first text, only the page's own tags, and whitespace that isn't drawn.
        if (!HasContent(structure, 0, place) || PreviousRun(structure, index) is not { } stepBack)
            throw new TypingEditException(TypingEditProblem.AtEdge);
        if (Between(structure, structure.Texts[stepBack].End, place, nearestLast: true) is { } found)
            return found;
        // Across inline tags only, so the caret stays on its side of them.
        var beyond = DeleteBefore(structure, structure.Texts[stepBack].End);
        return beyond with { Caret = place - beyond.Edit.Length + beyond.Edit.Text.Length };
    }

    /// <summary>Delete: as <see cref="DeleteBefore"/>, but what's drawn just after the caret.</summary>
    /// <exception cref="TypingEditException">
    /// The caret isn't in text, it's at a block's end, which would join two blocks, or there's nothing after it.
    /// </exception>
    public static TypingEdit DeleteAfter(PageStructure structure, int place)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var index = RunIndexAt(structure, place) ?? throw new TypingEditException(TypingEditProblem.NotInText);
        var run = structure.Texts[index];
        if (place < run.End)
        {
            var drawn = DrawnText.Read(structure.Text, run);
            var at = drawn.IndexOf(place);
            var next = at + 1;
            if (next < drawn.Text.Length && char.IsHighSurrogate(drawn.Text[at]) && char.IsLowSurrogate(drawn.Text[next]))
                next++;
            if (!InPre(structure, run) && IsCollapsible(drawn.Text[at]))
            {
                while (next < drawn.Text.Length && IsCollapsible(drawn.Text[next]))
                    next++;
            }

            return Remove(structure, place, drawn.SourceOf(next), place);
        }

        if (!HasContent(structure, place, structure.Text.Length) || NextRun(structure, index) is not { } stepOn)
            throw new TypingEditException(TypingEditProblem.AtEdge);
        if (Between(structure, place, structure.Texts[stepOn].Start, nearestLast: false) is { } found)
            return found with { Caret = place };
        return DeleteAfter(structure, structure.Texts[stepOn].Start) with { Caret = place };
    }

    /// <summary>
    /// Enter, or with <paramref name="lineBreak"/>, Shift+Enter, at the caret or over the selection from
    /// <paramref name="start"/> to <paramref name="end"/>. Enter splits the paragraph, heading, or list item the caret is
    /// in, closing the elements around the caret and opening them again, each with its attributes but its <c>id</c>.
    /// In <c>pre</c> it's a new line; elsewhere, and with <paramref name="lineBreak"/>, a <c>&lt;br&gt;</c>.
    /// </summary>
    /// <exception cref="TypingEditException">The caret isn't in the page's text.</exception>
    public static TypingEdit Split(PageStructure structure, int start, int end, bool lineBreak)
    {
        ArgumentNullException.ThrowIfNull(structure);
        var (from, to) = Ordered(structure, start, end);
        var run = RunAt(structure, from) ?? throw new TypingEditException(TypingEditProblem.NotInText);
        var chain = run.Parent is { } parent ? structure.AncestorsOf(parent) : [];
        if (!lineBreak && InPre(structure, run))
            return Type(structure, from, to, "\n");

        var text = structure.Text;
        var kept = Kept(structure, from, to);
        var split = -1;
        for (var at = chain.Count - 1; at >= 0 && !lineBreak; at--)
        {
            if (Splittable.Contains(structure.Elements[chain[at]].Name))
            {
                split = at;
                break;
            }
        }

        if (split < 0)
        {
            // With nothing after it in its block, a new line needs something on it to be drawn.
            var block = BlockOf(structure, chain);
            var blockEnd = block is { } inside ? ContentEnd(text, structure.Elements[inside]) : text.Length;
            var lineEnd = HasContent(structure, to, blockEnd) ? "<br>" : "<br>" + Placeholder;
            return new TypingEdit(new TextEdit(from, to - from, lineEnd + kept), from + 4);
        }

        var splitting = structure.Elements[chain[split]];
        var closing = new StringBuilder();
        if (!HasContent(structure, splitting.StartTagEnd, from))
            closing.Append(Placeholder);
        for (var at = chain.Count - 1; at >= split; at--)
            closing.Append("</").Append(structure.Elements[chain[at]].Name).Append('>');
        var opening = new StringBuilder();
        for (var at = split; at < chain.Count; at++)
            opening.Append(StartTagWithoutId(text, structure.Elements[chain[at]]));
        var caret = from + closing.Length + opening.Length;
        if (!HasContent(structure, to, ContentEnd(text, splitting)))
            opening.Append(Placeholder);
        return new TypingEdit(new TextEdit(from, to - from, closing.ToString() + opening + kept), caret);
    }

    // Removes from to to, keeping the tags of elements that reach outside it; a block left with nothing drawn in it
    // gets a placeholder, before which the caret goes.
    private static TypingEdit Remove(PageStructure structure, int from, int to, int caret)
    {
        var kept = Kept(structure, from, to);
        var chain = RunAt(structure, from) is { Parent: { } parent } ? structure.AncestorsOf(parent) : [];
        if (BlockOf(structure, chain) is { } block)
        {
            var element = structure.Elements[block];
            if (!HasContent(structure, element.StartTagEnd, from) && !HasContent(structure, to, ContentEnd(structure.Text, element)))
                kept = Placeholder + kept;
        }

        return new TypingEdit(new TextEdit(from, to - from, kept), caret);
    }

    // At a run's edge: the tags between it and the next run, from start to end. One of a block means the key would
    // join blocks; an object, such as <br> or an image, is deleted whole, the one nearest the caret.
    private static TypingEdit? Between(PageStructure structure, int start, int end, bool nearestLast)
    {
        var text = structure.Text;
        PageElement? nearest = null;
        foreach (var element in structure.Elements)
        {
            if (element.Start >= end)
                break;
            var startTagInside = element.Start >= start && element.StartTagEnd <= end;
            var endTagInside = EndTagStart(text, element) is { } endTag && endTag >= start && element.End <= end;
            if (!startTagInside && !endTagInside)
                continue;
            if (Blocks.Contains(element.Name))
                throw new TypingEditException(TypingEditProblem.CrossesBlock);
            if (startTagInside && Objects.Contains(element.Name) && element.End <= end
                && (nearest is null || nearestLast))
                nearest = element;
        }

        return nearest is null ? null : new TypingEdit(new TextEdit(nearest.Start, nearest.End - nearest.Start, ""), nearest.Start);
    }

    // The tags from from to to that belong to elements reaching outside it, in order, which a deletion keeps.
    private static string Kept(PageStructure structure, int from, int to)
    {
        if (to <= from)
            return "";
        var text = structure.Text;
        List<(int Start, int End)> tags = [];
        foreach (var element in structure.Elements)
        {
            if (element.Start >= to)
                break;
            if (element.End <= from || (element.Start >= from && element.End <= to))
                continue;
            if (element.Start >= from && element.StartTagEnd <= to)
                tags.Add((element.Start, element.StartTagEnd));
            if (EndTagStart(text, element) is { } endTag && endTag >= from && element.End <= to)
                tags.Add((endTag, element.End));
        }

        tags.Sort();
        var kept = new StringBuilder();
        foreach (var (tagStart, tagEnd) in tags)
            kept.Append(text, tagStart, tagEnd - tagStart);
        return kept.ToString();
    }

    // What's typed, as it's written in the page, typed at before in run.
    private static string Escape(PageStructure structure, PageText run, string typed, int before)
    {
        var text = structure.Text;
        var written = new StringBuilder(typed.Length);
        if (InPre(structure, run))
        {
            foreach (var character in typed)
            {
                if (Reference(character) is { } reference)
                    written.Append(reference);
                else if (character is '\n' or '\t' || !char.IsControl(character))
                    written.Append(character);
            }

            return written.ToString();
        }

        // Whether a space typed now would be collapsed into whitespace before it, or into a block's start.
        var afterSpace = before > run.Start ? IsCollapsible(text[before - 1]) : SpaceBeforeRun(structure, run);
        foreach (var character in typed)
        {
            if (character is ' ' or '\t')
            {
                written.Append(afterSpace ? Placeholder : " ");
                afterSpace = !afterSpace;
                continue;
            }

            if (char.IsControl(character))
                continue;
            written.Append(Reference(character) ?? character.ToString());
            afterSpace = false;
        }

        // A space typed just before whitespace needn't be one: it's drawn, and the whitespace after it collapses.
        return written.ToString();
    }

    // How a typed character that can't be written as itself in text is written.
    private static string? Reference(char character) => character switch
    {
        '&' => "&amp;",
        '<' => "&lt;",
        '>' => "&gt;",
        '\u00A0' => Placeholder,
        _ => null,
    };

    // Whether the text drawn just before run ends with whitespace, or there's none before it in its block.
    private static bool SpaceBeforeRun(PageStructure structure, PageText run)
    {
        var index = RunIndexAt(structure, run.Start);
        if (index is not { } at || PreviousRun(structure, at) is not { } previous)
            return true;
        var before = structure.Texts[previous];
        try
        {
            Between(structure, before.End, run.Start, nearestLast: true);
        }
        catch (TypingEditException)
        {
            return true;
        }

        return IsCollapsible(structure.Text[before.End - 1]);
    }

    // Whether a run is the placeholder a block with no text of its own was given.
    private static bool IsPlaceholder(PageStructure structure, PageText run)
    {
        var text = structure.Text;
        if (!text.AsSpan(run.Start, run.End - run.Start).Trim().SequenceEqual(Placeholder))
            return false;
        var chain = run.Parent is { } parent ? structure.AncestorsOf(parent) : [];
        if (BlockOf(structure, chain) is not { } block)
            return false;
        var element = structure.Elements[block];
        return !HasContent(structure, element.StartTagEnd, run.Start) && !HasContent(structure, run.End, ContentEnd(text, element));
    }

    // Whether anything is drawn from start to end: text that isn't only whitespace, or an object.
    private static bool HasContent(PageStructure structure, int start, int end)
    {
        if (end <= start)
            return false;
        var text = structure.Text;
        foreach (var run in structure.Texts)
        {
            if (run.Start >= end)
                break;
            var from = Math.Max(run.Start, start);
            var to = Math.Min(run.End, end);
            if (to > from && !IsNotTyped(structure, run) && !text.AsSpan(from, to - from).IsWhiteSpace())
                return true;
        }

        return structure.Elements.Any(element => element.Start >= start && element.End <= end && Objects.Contains(element.Name));
    }

    // The innermost block in an element's chain, outermost first, or none.
    private static int? BlockOf(PageStructure structure, IReadOnlyList<int> chain)
    {
        for (var at = chain.Count - 1; at >= 0; at--)
        {
            if (Blocks.Contains(structure.Elements[chain[at]].Name))
                return chain[at];
        }

        return null;
    }

    private static bool InPre(PageStructure structure, PageText run) =>
        run.Parent is { } parent && structure.AncestorsOf(parent).Any(element => structure.Elements[element].Name.Equals("pre", StringComparison.OrdinalIgnoreCase));

    private static bool IsNotTyped(PageStructure structure, PageText run) =>
        run.Parent is { } parent && structure.AncestorsOf(parent).Any(element => NotTyped.Contains(structure.Elements[element].Name));

    // Space, tab, and line breaks, which HTML draws as one space; not the no-break space.
    private static bool IsCollapsible(char character) => character is ' ' or '\t' or '\n' or '\r' or '\f';

    private static (int From, int To) Ordered(PageStructure structure, int start, int end)
    {
        var length = structure.Text.Length;
        start = Math.Clamp(start, 0, length);
        end = Math.Clamp(end, 0, length);
        return start <= end ? (start, end) : (end, start);
    }

    private static PageText? RunAt(PageStructure structure, int place) =>
        RunIndexAt(structure, place) is { } index ? structure.Texts[index] : null;

    // The run of text place is in or at an edge of, if it's one that's typed in.
    private static int? RunIndexAt(PageStructure structure, int place)
    {
        for (var index = 0; index < structure.Texts.Count; index++)
        {
            var run = structure.Texts[index];
            if (run.Start > place)
                break;
            if (place <= run.End && !IsNotTyped(structure, run))
                return index;
        }

        return null;
    }

    private static int? PreviousRun(PageStructure structure, int index)
    {
        for (var at = index - 1; at >= 0; at--)
        {
            if (!IsNotTyped(structure, structure.Texts[at]))
                return at;
        }

        return null;
    }

    private static int? NextRun(PageStructure structure, int index)
    {
        for (var at = index + 1; at < structure.Texts.Count; at++)
        {
            if (!IsNotTyped(structure, structure.Texts[at]))
                return at;
        }

        return null;
    }

    // Where an element's end tag starts, when it has one of its own.
    private static int? EndTagStart(string text, PageElement element)
    {
        if (!element.HasEndTag || element.End > text.Length || element.End - element.StartTagEnd < 3)
            return null;
        var at = text.LastIndexOf("</", element.End - 1, element.End - element.StartTagEnd, StringComparison.Ordinal);
        return at >= element.StartTagEnd ? at : null;
    }

    // Where an element's content ends: at its end tag, or its end when it has none.
    private static int ContentEnd(string text, PageElement element) => EndTagStart(text, element) ?? element.End;

    // An element's start tag as it's written, without its id, which can't be on two elements; or a plain one, when
    // the text there isn't its start tag.
    private static string StartTagWithoutId(string text, PageElement element)
    {
        var plain = $"<{element.Name}>";
        if (element.Start < 0 || element.StartTagEnd > text.Length || element.StartTagEnd <= element.Start || text[element.Start] != '<'
            || text[element.StartTagEnd - 1] != '>')
            return plain;
        var tag = text[element.Start..element.StartTagEnd];
        if (element.Attributes.FirstOrDefault(attribute => attribute.Name.Equals("id", StringComparison.OrdinalIgnoreCase)) is not { } id)
            return tag;
        try
        {
            var removal = AttributeEdits.Remove(text, element, id);
            var at = removal.Offset - element.Start;
            if (at < 0 || at + removal.Length > tag.Length)
                return plain;
            return string.Concat(tag.AsSpan(0, at), removal.Text, tag.AsSpan(at + removal.Length));
        }
        catch (AttributeEditException)
        {
            return plain;
        }
    }
}
