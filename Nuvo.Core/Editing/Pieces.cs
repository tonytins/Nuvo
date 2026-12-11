namespace Nuvo.Core.Editing;

/// <summary>A ready-made block in the Snippets group: its key, which names it in the words table, and its markup.</summary>
public sealed record Snippet(string Key, HtmlPiece Piece);

/// <summary>
/// The markup the design view inserts: the Common bar's pieces, after Dreamweaver's Insert bar, and the Snippets
/// group's blocks. Each says what its content is (a table, a figure, a quotation), never only how it looks. Empty
/// content is <c>&amp;nbsp;</c>, left selected, so the block is drawn and what's typed next replaces it; there are no
/// placeholder words to delete, or to translate.
/// </summary>
public static class Pieces
{
    /// <summary>A line break, the caret after it.</summary>
    public static HtmlPiece LineBreak { get; } = HtmlPiece.Marked("<br>");

    /// <summary>A horizontal rule: HTML's thematic break, between sections.</summary>
    public static HtmlPiece Rule { get; } = HtmlPiece.Marked("<hr>");

    /// <summary>A table of two rows and two columns, the caret in the first cell.</summary>
    public static HtmlPiece Table { get; } = HtmlPiece.Marked(
        "<table>\n  <tr>\n    <td>[[&nbsp;]]</td>\n    <td>&nbsp;</td>\n  </tr>\n  <tr>\n    <td>&nbsp;</td>\n    <td>&nbsp;</td>\n  </tr>\n</table>");

    /// <summary>A division holding a paragraph, so Enter makes the next one.</summary>
    public static HtmlPiece Division { get; } = HtmlPiece.Marked("<div>\n  <p>[[&nbsp;]]</p>\n</div>");

    /// <summary>The Snippets group's blocks, in the order it lists them.</summary>
    public static IReadOnlyList<Snippet> Snippets { get; } =
    [
        new("snippet section", HtmlPiece.Marked("<section>\n  <h2>[[&nbsp;]]</h2>\n  <p>&nbsp;</p>\n</section>")),
        new("snippet navigation", HtmlPiece.Marked("<nav>\n  <ul>\n    <li><a href=\"\">[[&nbsp;]]</a></li>\n    <li><a href=\"\">&nbsp;</a></li>\n  </ul>\n</nav>")),
        new("snippet figure", HtmlPiece.Marked("<figure>\n  <img src=\"\" alt=\"\">\n  <figcaption>[[&nbsp;]]</figcaption>\n</figure>")),
        new("snippet quotation", HtmlPiece.Marked("<blockquote>\n  <p>[[&nbsp;]]</p>\n</blockquote>")),
        new("snippet definitions", HtmlPiece.Marked("<dl>\n  <dt>[[&nbsp;]]</dt>\n  <dd>&nbsp;</dd>\n</dl>")),
        new("snippet address", HtmlPiece.Marked("<address>[[&nbsp;]]</address>")),
    ];

    /// <summary>An image of <paramref name="source"/>, with an empty <c>alt</c> for the Inspector to fill in.</summary>
    public static HtmlPiece Image(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var html = $"<img src=\"{Attribute(source)}\" alt=\"\">";
        return new HtmlPiece(html, html.Length, 0);
    }

    /// <summary>
    /// A link whose text is <paramref name="words"/>, left selected so what's typed replaces it, with an empty
    /// <c>href</c> for the Properties panel's Link to fill in, as Make Link leaves one.
    /// </summary>
    public static HtmlPiece Link(string words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var text = Text(words);
        const string start = "<a href=\"\">";
        return new HtmlPiece(start + text + "</a>", start.Length, text.Length);
    }

    // A value as it's written between double quotes.
    private static string Attribute(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    // Words as they're written in text.
    private static string Text(string words) =>
        words.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
}
