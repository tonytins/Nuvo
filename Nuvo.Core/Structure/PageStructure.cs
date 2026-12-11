using HtmlAgilityPack;

namespace Nuvo.Core.Structure;

/// <summary>
/// A page's elements and warnings, read from its text with Html Agility Pack, which takes any markup without
/// throwing. Only where things are is taken from it; the text itself is never rewritten, since Html Agility Pack's
/// own output doesn't reproduce a page exactly.
/// </summary>
/// <remarks>
/// Reading can take seconds on pathological markup, such as thousands of unclosed elements, and can't be stopped,
/// so read off the window's thread.
/// </remarks>
public sealed class PageStructure
{
    /// <summary>The longest <see cref="PageWarning.Source"/>.</summary>
    public const int MaximumSourceLength = 80;

    private readonly Lazy<List<int>[]> children;

    private PageStructure(string text, IReadOnlyList<PageElement> elements, IReadOnlyList<PageText> texts, IReadOnlyList<PageWarning> warnings)
    {
        Text = text;
        Elements = elements;
        Texts = texts;
        Warnings = warnings;
        children = new(ListChildren);
    }

    /// <summary>An empty page's structure.</summary>
    public static PageStructure Empty { get; } = new("", [], [], []);

    /// <summary>The text this was read from; every place in it is an offset into this.</summary>
    public string Text { get; }

    /// <summary>The page's elements, in the order they start, each with its depth.</summary>
    public IReadOnlyList<PageElement> Elements { get; }

    /// <summary>The page's runs of text between tags, in the order they start.</summary>
    public IReadOnlyList<PageText> Texts { get; }

    /// <summary>
    /// The elements directly inside the element at <paramref name="parent"/>, or, for <see langword="null"/>, the ones
    /// inside none, in the order they start. An index the structure doesn't have has none.
    /// </summary>
    public IReadOnlyList<int> ChildrenOf(int? parent)
    {
        var lists = children.Value;
        return parent switch
        {
            null => lists[0],
            >= 0 and var index when index < Elements.Count => lists[index + 1],
            _ => [],
        };
    }

    /// <summary>
    /// The element at <paramref name="index"/> and the elements it's inside, outermost first, as the tag selector
    /// shows them; none for an index the structure doesn't have.
    /// </summary>
    public IReadOnlyList<int> AncestorsOf(int index)
    {
        if (index < 0 || index >= Elements.Count)
            return [];
        List<int> chain = [index];
        // Elements are in the order they start, so an element's parent is the nearest one before it that's shallower.
        var depth = Elements[index].Depth;
        for (var before = index - 1; before >= 0 && depth > 0; before--)
        {
            if (Elements[before].Depth >= depth)
                continue;
            chain.Add(before);
            depth = Elements[before].Depth;
        }

        chain.Reverse();
        return chain;
    }

    // Each element's children, at its index plus one; the elements inside none come first. Worked out the first time
    // they're asked for, from the depths, with a stack of the elements still open.
    private List<int>[] ListChildren()
    {
        var lists = new List<int>[Elements.Count + 1];
        for (var index = 0; index < lists.Length; index++)
            lists[index] = [];
        var open = new Stack<int>();
        for (var index = 0; index < Elements.Count; index++)
        {
            var depth = Elements[index].Depth;
            while (open.Count > depth)
                open.Pop();
            lists[open.Count == 0 ? 0 : open.Peek() + 1].Add(index);
            open.Push(index);
        }

        return lists;
    }

    /// <summary>What looks wrong, in the order it's found in the text.</summary>
    public IReadOnlyList<PageWarning> Warnings { get; }

    /// <summary>Reads a page's text.</summary>
    public static PageStructure Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        HtmlDocument document = new() { OptionCheckSyntax = true, OptionUseIdAttribute = false };
        document.LoadHtml(text);

        List<PageElement> elements = [];
        List<PageText> texts = [];
        // Walked with a stack, not recursion, so deeply nested markup can't overflow the call stack. Each node comes
        // with the element it's in and the furthest it can reach: where its next sibling starts, or where its
        // parent's content ends.
        Stack<(HtmlNode Node, int Depth, int? Parent, int Limit)> pending = new();
        PushChildren(document.DocumentNode, depth: 0, parentIndex: null, limit: text.Length);
        while (pending.TryPop(out var item))
        {
            var (node, depth, parent, limit) = item;
            if (node.NodeType == HtmlNodeType.Text)
            {
                if (TextAt(text, node, parent is { } index ? elements[index].StartTagEnd : 0, limit) is { } run)
                    texts.Add(run with { Parent = parent });
                continue;
            }

            if (node.NodeType != HtmlNodeType.Element || ElementAt(text, node, depth, limit) is not { } element)
                continue;
            elements.Add(element);
            var contentEnd = element.HasEndTag && node.EndNode is { } endNode ? endNode.StreamPosition : element.End;
            PushChildren(node, depth + 1, elements.Count - 1, contentEnd);
        }

        ReachPastDescendants(elements);

        List<PageWarning> warnings = [.. document.ParseErrors
            .Where(error => error.StreamPosition >= 0 && error.StreamPosition <= text.Length)
            .Select(error => new PageWarning(Kind(error.Code), error.StreamPosition, Source(text, error)))
            .OrderBy(warning => warning.Offset)];
        return new PageStructure(text, elements, texts, warnings);

        void PushChildren(HtmlNode parent, int depth, int? parentIndex, int limit)
        {
            // Pushed last first, so they come off the stack in order.
            var children = parent.ChildNodes;
            for (var index = children.Count - 1; index >= 0; index--)
            {
                var nextStart = index + 1 < children.Count ? children[index + 1].StreamPosition : limit;
                var childLimit = nextStart > children[index].StreamPosition && nextStart <= limit ? nextStart : limit;
                pending.Push((children[index], depth, parentIndex, childLimit));
            }
        }
    }

    /// <summary>
    /// The innermost element at <paramref name="offset"/>, as its index in <see cref="Elements"/>, or
    /// <see langword="null"/> when it's outside every element. Just past an element's end counts too when no element
    /// contains the place, so a caret after a closing tag at the end of a line still finds the element.
    /// </summary>
    public int? ElementAt(int offset)
    {
        int? inside = null;
        int? endingHere = null;
        for (var index = 0; index < Elements.Count; index++)
        {
            var element = Elements[index];
            if (element.Start > offset)
                break;
            // Later elements that contain it are nested deeper, since elements are in the order they start.
            if (element.Contains(offset))
                inside = index;
            else if (element.End == offset)
                endingHere = index;
        }

        return inside ?? endingHere;
    }

    /// <summary>
    /// The innermost element that holds the whole of <paramref name="start"/> to <paramref name="end"/>, such as a
    /// selection, or <see langword="null"/>. With nothing between them, it's <see cref="ElementAt"/>'s: a selection
    /// that's an element's whole text gives that element, where its end alone would give its parent.
    /// </summary>
    public int? ElementAround(int start, int end)
    {
        if (end <= start)
            return ElementAt(start);
        int? around = null;
        for (var index = 0; index < Elements.Count; index++)
        {
            var element = Elements[index];
            if (element.Start > start)
                break;
            // Later elements that hold it are nested deeper, since elements are in the order they start.
            if (end <= element.End)
                around = index;
        }

        return around;
    }

    // An element whose end was trimmed back to its content, or cut off by a tag that never closes, can end before one
    // of its own descendants. Each is stretched to cover them. Elements are in the order they start, so going
    // backwards, an element's descendants all come before it, and their furthest end is gathered one level deeper.
    private static void ReachPastDescendants(List<PageElement> elements)
    {
        if (elements.Count == 0)
            return;
        var furthest = new int[elements.Max(element => element.Depth) + 2];
        Array.Fill(furthest, -1);
        for (var index = elements.Count - 1; index >= 0; index--)
        {
            var element = elements[index];
            var below = furthest[element.Depth + 1];
            furthest[element.Depth + 1] = -1;
            if (below > element.End)
                elements[index] = element = element with { End = below };
            furthest[element.Depth] = Math.Max(furthest[element.Depth], element.End);
        }
    }

    private static PageElement? ElementAt(string text, HtmlNode node, int depth, int limit)
    {
        var start = node.OuterStartIndex;
        // Html Agility Pack's places are trusted only where they agree with the text.
        if (start < 0 || start >= text.Length || text[start] != '<' || limit > text.Length)
            return null;

        // Html Agility Pack's end of the start tag where it has one that agrees with the text; void elements have none.
        var inner = node.InnerStartIndex;
        var startTagEnd = inner > start && inner <= text.Length && text[inner - 1] == '>' ? inner : TagEnd(text, start);
        var end = Math.Max(startTagEnd, Math.Min(limit, text.Length));
        var hasEndTag = false;

        if (node.EndNode == node)
            end = startTagEnd;
        else if (node.EndNode is { StreamPosition: var endTag } && endTag >= startTagEnd && endTag < limit
                 && IsEndTagFor(text, endTag, node.Name))
        {
            hasEndTag = true;
            end = Math.Min(TagEnd(text, endTag), limit);
        }
        else
        {
            // The end tag is left out: the element ends with its content, not with the space after it.
            while (end > startTagEnd && char.IsWhiteSpace(text[end - 1]))
                end--;
        }

        List<PageAttribute> attributes = [];
        foreach (var attribute in node.Attributes)
        {
            if (AttributeAt(text, attribute, start, startTagEnd) is { } read)
                attributes.Add(read);
        }

        return new PageElement(node.Name, depth, start, startTagEnd, end, hasEndTag, attributes);
    }

    // A text node's run, where Html Agility Pack's place for it lies inside its parent's content; text the parent's end
    // cuts short is cut there too.
    private static PageText? TextAt(string text, HtmlNode node, int earliest, int limit)
    {
        var start = node.OuterStartIndex;
        var end = Math.Min(start + node.OuterLength, Math.Min(limit, text.Length));
        if (start < earliest || node.OuterLength <= 0 || end <= start)
            return null;
        return new PageText(null, start, end);
    }

    private static PageAttribute? AttributeAt(string text, HtmlAttribute attribute, int tagStart, int tagEnd)
    {
        var name = attribute.OriginalName;
        var nameStart = attribute.StreamPosition;
        if (string.IsNullOrEmpty(name) || nameStart <= tagStart || nameStart + name.Length > tagEnd
            || string.CompareOrdinal(text, nameStart, name, 0, name.Length) != 0)
            return null;

        var quote = attribute.QuoteType switch
        {
            AttributeValueQuote.DoubleQuote => AttributeQuote.Double,
            AttributeValueQuote.SingleQuote => AttributeQuote.Single,
            AttributeValueQuote.WithoutValue => AttributeQuote.NoValue,
            _ => AttributeQuote.None,
        };
        if (quote == AttributeQuote.NoValue)
            return new PageAttribute(name, "", nameStart, nameStart + name.Length, 0, quote);

        var valueStart = attribute.ValueStartIndex;
        var valueLength = attribute.ValueLength;
        if (valueStart < nameStart + name.Length || valueLength < 0 || valueStart + valueLength > tagEnd)
            return null;
        return new PageAttribute(name, text.Substring(valueStart, valueLength), nameStart, valueStart, valueLength, quote);
    }

    // Just past the '>' that closes the tag starting at start, skipping any inside quoted values; the text's end if
    // there's none.
    private static int TagEnd(string text, int start)
    {
        char? quote = null;
        var afterEquals = false;
        for (var index = start + 1; index < text.Length; index++)
        {
            var character = text[index];
            if (quote is { } open)
            {
                if (character == open)
                    quote = null;
                continue;
            }

            if (character == '>')
                return index + 1;
            if (character is '"' or '\'' && afterEquals)
                quote = character;
            // A quote opens a value only after '=', with any space between, as in a = "x".
            afterEquals = character == '=' || (afterEquals && char.IsWhiteSpace(character));
        }

        return text.Length;
    }

    private static bool IsEndTagFor(string text, int at, string name) =>
        at + 2 + name.Length <= text.Length
        && text[at] == '<' && text[at + 1] == '/'
        && string.Compare(text, at + 2, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0;

    private static PageWarningKind Kind(HtmlParseErrorCode code) => code switch
    {
        HtmlParseErrorCode.TagNotOpened => PageWarningKind.NoStartTag,
        HtmlParseErrorCode.TagNotClosed => PageWarningKind.NotClosed,
        HtmlParseErrorCode.EndTagNotRequired => PageWarningKind.EndTagNotNeeded,
        HtmlParseErrorCode.EndTagInvalidHere => PageWarningKind.EndTagNotAllowed,
        _ => PageWarningKind.Other,
    };

    // The markup a warning is about: what the reader quoted, or the tag at its place when it quoted nothing.
    private static string Source(string text, HtmlParseError error)
    {
        var source = string.IsNullOrWhiteSpace(error.SourceText) && error.StreamPosition < text.Length && text[error.StreamPosition] == '<'
            ? text[error.StreamPosition..TagEnd(text, error.StreamPosition)]
            : error.SourceText ?? "";
        return source.Length <= MaximumSourceLength ? source : source[..(MaximumSourceLength - 1)] + "…";
    }
}
