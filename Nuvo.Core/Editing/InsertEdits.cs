using Nuvo.Core.Structure;

namespace Nuvo.Core.Editing;

/// <summary>
/// A piece of HTML to put in a page, such as a table or a line break, and the part of it to leave selected, so what's
/// typed next replaces it.
/// </summary>
/// <param name="Html">The markup, written as it goes in the page.</param>
/// <param name="SelectStart">Where the selection starts in <paramref name="Html"/>.</param>
/// <param name="SelectLength">How long the selection is; none leaves the caret at <paramref name="SelectStart"/>.</param>
public sealed record HtmlPiece(string Html, int SelectStart, int SelectLength)
{
    private const string Open = "[[";
    private const string Close = "]]";

    /// <summary>
    /// A piece from markup with the part to select between <c>[[</c> and <c>]]</c>, such as
    /// <c>&lt;td&gt;[[&amp;nbsp;]]&lt;/td&gt;</c>. Without the marks, the caret goes after the whole piece.
    /// </summary>
    /// <exception cref="ArgumentException">The marks are unmatched, or there are more than one pair.</exception>
    public static HtmlPiece Marked(string marked)
    {
        ArgumentNullException.ThrowIfNull(marked);
        var open = marked.IndexOf(Open, StringComparison.Ordinal);
        var close = marked.IndexOf(Close, StringComparison.Ordinal);
        if (open < 0 && close < 0)
            return new HtmlPiece(marked, marked.Length, 0);
        if (open < 0 || close < open || marked.IndexOf(Open, open + 1, StringComparison.Ordinal) >= 0
            || marked.IndexOf(Close, close + 1, StringComparison.Ordinal) >= 0)
            throw new ArgumentException("A piece marks one selection, with [[ before it and ]] after.", nameof(marked));
        var selected = marked[(open + Open.Length)..close];
        var html = string.Concat(marked.AsSpan(0, open), selected, marked.AsSpan(close + Close.Length));
        return new HtmlPiece(html, open, selected.Length);
    }
}

/// <summary>
/// The edits that put new markup in a page from the design view, after Dreamweaver's Insert bar: inline pieces, such as
/// a line break or an image, at the caret, and blocks, such as a table, after the block the caret is in. Each is one
/// insertion: nothing already in the page changes, so every tag stays as it's written.
/// </summary>
public static class InsertEdits
{
    // Elements that hold blocks: one of these can take a new block among its children.
    private static readonly HashSet<string> HoldsBlocks = new(StringComparer.OrdinalIgnoreCase)
    {
        "article", "aside", "blockquote", "body", "dd", "details", "dialog", "div", "fieldset", "figure", "footer",
        "form", "header", "li", "main", "nav", "section", "td", "th",
    };

    // The page's own elements, which hold everything else.
    private static readonly HashSet<string> Page = new(StringComparer.OrdinalIgnoreCase) { "html", "head", "body" };

    /// <summary>
    /// Puts <paramref name="piece"/> at the caret, at <paramref name="caret"/>, leaving the selection's text alone; the
    /// <c>&amp;nbsp;</c> an empty block holds is replaced, as typing replaces it.
    /// </summary>
    /// <returns>The edit, with the piece's selection after it.</returns>
    /// <exception cref="TypingEditException">The caret isn't in the page's text.</exception>
    public static FormatEdit Inline(PageStructure structure, int caret, HtmlPiece piece)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(piece);
        caret = Math.Clamp(caret, 0, structure.Text.Length);
        if (Markup.RunIndexAt(structure, caret) is not { } index)
            throw new TypingEditException(TypingEditProblem.NotInText);
        var run = structure.Texts[index];
        var offset = caret;
        var length = 0;
        if (structure.Text.AsSpan(run.Start, run.End - run.Start).Trim().SequenceEqual("&nbsp;"))
        {
            offset = run.Start;
            length = run.End - run.Start;
        }

        return Placed(offset, length, piece.Html, 0, piece);
    }

    /// <summary>
    /// Puts <paramref name="piece"/>, a block such as a table, after the block the caret at <paramref name="caret"/> is
    /// in, on a line of its own, indented as that block is. A block can only follow another where it may stand: after a
    /// paragraph in a list item, say, not after the list item itself. In text with no such block around it, as directly
    /// in <c>&lt;body&gt;</c>, the piece goes at the caret.
    /// </summary>
    /// <returns>The edit, with the piece's selection after it.</returns>
    /// <exception cref="TypingEditException">The caret isn't in the page's text, nor between blocks.</exception>
    public static FormatEdit Block(PageStructure structure, int caret, HtmlPiece piece)
    {
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(piece);
        var text = structure.Text;
        caret = Math.Clamp(caret, 0, text.Length);
        if (Markup.RunIndexAt(structure, caret) is { } index)
        {
            var run = structure.Texts[index];
            var chain = run.Parent is { } parent ? structure.AncestorsOf(parent) : [];
            if (BlockToFollow(structure, chain) is { } block)
            {
                var element = structure.Elements[block];
                var indent = IndentOf(text, element.Start);
                var html = Indented(piece.Html, indent);
                var lead = indent is null ? "" : "\n" + indent;
                return Placed(element.End, 0, lead + html, lead.Length, piece with { Html = html, SelectStart = Reindexed(piece, indent) });
            }

            return Inline(structure, caret, piece);
        }

        // Between tags, as after a click between blocks: in an element that holds blocks, the piece goes where the caret is.
        if (structure.ElementAt(caret) is { } around && HoldsBlocks.Contains(structure.Elements[around].Name)
            && caret >= structure.Elements[around].StartTagEnd && caret <= Markup.ContentEnd(text, structure.Elements[around]))
            return Placed(caret, 0, piece.Html, 0, piece);
        throw new TypingEditException(TypingEditProblem.NotInText);
    }

    // The block a new one follows: walking out from the caret, the first block whose parent holds blocks, or that's at
    // the top of a page without a body. An element that holds blocks itself, such as a list item, a cell, or the
    // body, stops the walk, since the caret is directly in it and the new block can go there.
    private static int? BlockToFollow(PageStructure structure, IReadOnlyList<int> chain)
    {
        for (var at = chain.Count - 1; at >= 0; at--)
        {
            var name = structure.Elements[chain[at]].Name;
            if (HoldsBlocks.Contains(name) || Page.Contains(name))
                return null;
            if (!Markup.Blocks.Contains(name))
                continue;
            if (at == 0 || HoldsBlocks.Contains(structure.Elements[chain[at - 1]].Name))
                return chain[at];
        }

        return null;
    }

    // The whitespace an element's line starts with, when the element is the first thing on it; otherwise null, and the
    // piece follows the element on the same line.
    private static string? IndentOf(string text, int start)
    {
        var lineStart = start;
        while (lineStart > 0 && text[lineStart - 1] is not ('\n' or '\r'))
            lineStart--;
        for (var at = lineStart; at < start; at++)
        {
            if (text[at] is not (' ' or '\t'))
                return null;
        }

        return text[lineStart..start];
    }

    // The piece with each of its lines after the first indented as the block it follows.
    private static string Indented(string html, string? indent) =>
        string.IsNullOrEmpty(indent) ? html : html.Replace("\n", "\n" + indent, StringComparison.Ordinal);

    // Where the selection starts once the piece's lines before it are indented.
    private static int Reindexed(HtmlPiece piece, string? indent)
    {
        if (string.IsNullOrEmpty(indent))
            return piece.SelectStart;
        var lines = piece.Html.AsSpan(0, piece.SelectStart).Count('\n');
        return piece.SelectStart + lines * indent.Length;
    }

    // The edit putting written at offset over length characters, and the piece's selection, which starts at
    // pieceStart in written.
    private static FormatEdit Placed(int offset, int length, string written, int pieceStart, HtmlPiece piece)
    {
        var start = offset + pieceStart + piece.SelectStart;
        return new FormatEdit(new TextEdit(offset, length, written), start, start + piece.SelectLength);
    }
}
