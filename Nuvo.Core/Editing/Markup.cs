using Nuvo.Core.Structure;

namespace Nuvo.Core.Editing;

/// <summary>What the design view's edits know of HTML's elements, and where an element's tags are in the text.</summary>
internal static class Markup
{
    // Elements that start a block of their own: Backspace and Delete don't cross their tags yet, and formatting such
    // as <strong> goes inside them, never around them.
    internal static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "body", "caption", "center", "dd", "details", "dialog", "div",
        "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "head",
        "header", "hgroup", "hr", "html", "li", "main", "menu", "nav", "ol", "p", "pre", "section", "summary", "table",
        "tbody", "td", "tfoot", "th", "thead", "tr", "ul",
    };

    // Elements drawn as one thing, with no text inside, which Backspace and Delete remove whole.
    internal static readonly HashSet<string> Objects = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "img", "wbr", "input", "iframe", "video", "audio", "object", "embed", "canvas", "select", "textarea",
    };

    // Text that's never typed in: it isn't drawn, or it's drawn as a field.
    internal static readonly HashSet<string> NotTyped = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "textarea", "title",
    };

    // Whether anything is drawn from start to end: text that isn't only whitespace, or an object.
    internal static bool HasContent(PageStructure structure, int start, int end)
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

    internal static bool IsNotTyped(PageStructure structure, PageText run) =>
        run.Parent is { } parent && structure.AncestorsOf(parent).Any(element => NotTyped.Contains(structure.Elements[element].Name));

    // The run of text place is in or at an edge of, if it's one that's typed in.
    internal static int? RunIndexAt(PageStructure structure, int place)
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

    // Where an element's end tag starts, when it has one of its own.
    internal static int? EndTagStart(string text, PageElement element)
    {
        if (!element.HasEndTag || element.End > text.Length || element.End - element.StartTagEnd < 3)
            return null;
        var at = text.LastIndexOf("</", element.End - 1, element.End - element.StartTagEnd, StringComparison.Ordinal);
        return at >= element.StartTagEnd ? at : null;
    }

    // Where an element's content ends: at its end tag, or its end when it has none.
    internal static int ContentEnd(string text, PageElement element) => EndTagStart(text, element) ?? element.End;

    // An element's start tag as it's written, without its id, which can't be on two elements; or a plain one, when
    // the text there isn't its start tag.
    internal static string StartTagWithoutId(string text, PageElement element)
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
