using Nuvo.Core.Design;
using Nuvo.Core.Editing;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary>
/// <see cref="InsertEdits"/> and <see cref="Pieces"/>: markup put in from the Common bar and the Snippets group. Pages
/// are written with the caret as <c>|</c>, and the result with the selection after the edit as <c>[</c> to <c>]</c>,
/// or <c>|</c> when there's none.
/// </summary>
public sealed class InsertEditsTests
{
    private static string After(string marked, Func<PageStructure, int, FormatEdit> make)
    {
        var caret = marked.IndexOf('|', StringComparison.Ordinal);
        var text = marked.Remove(caret, 1);
        var made = make(PageStructure.Read(text), caret);
        var result = made.Edit.ApplyTo(text);
        return made.Start == made.End
            ? result.Insert(made.Start, "|")
            : result.Insert(made.End, "]").Insert(made.Start, "[");
    }

    private static string Inline(string marked, HtmlPiece piece) => After(marked, (structure, caret) => InsertEdits.Inline(structure, caret, piece));

    private static string Block(string marked, HtmlPiece piece) => After(marked, (structure, caret) => InsertEdits.Block(structure, caret, piece));

    [Fact]
    public void AMarkedPieceSelectsWhatsBetweenTheMarks()
    {
        var piece = HtmlPiece.Marked("<td>[[&nbsp;]]</td>");

        Assert.Equal("<td>&nbsp;</td>", piece.Html);
        Assert.Equal(4, piece.SelectStart);
        Assert.Equal(6, piece.SelectLength);
    }

    [Fact]
    public void APieceWithoutMarksLeavesTheCaretAfterIt()
    {
        var piece = HtmlPiece.Marked("<br>");

        Assert.Equal((4, 0), (piece.SelectStart, piece.SelectLength));
    }

    [Theory]
    [InlineData("]]x[[")]
    [InlineData("[[x")]
    [InlineData("[[a]] [[b]]")]
    public void UnmatchedMarksAreAMistake(string marked) =>
        Assert.Throws<ArgumentException>(() => HtmlPiece.Marked(marked));

    [Fact]
    public void ALineBreakGoesAtTheCaret() =>
        Assert.Equal("<p>one<br>| two</p>", Inline("<p>one| two</p>", Pieces.LineBreak));

    [Fact]
    public void AnInlinePieceReplacesTheSpaceAnEmptyBlockHolds() =>
        Assert.Equal("<p><br>|</p>", Inline("<p>&nbsp;|</p>", Pieces.LineBreak));

    [Fact]
    public void AnInlinePieceOutsideTextIsRefused()
    {
        var text = "<p>one</p><script>x</script>";
        var caret = text.IndexOf('x', StringComparison.Ordinal);

        var refusal = Assert.Throws<TypingEditException>(() => InsertEdits.Inline(PageStructure.Read(text), caret, Pieces.LineBreak));

        Assert.Equal(TypingEditProblem.NotInText, refusal.Problem);
    }

    [Fact]
    public void ALinkWithoutASelectionLeavesItsWordsSelected() =>
        Assert.Equal("<p>Go <a href=\"\">[a &amp; b]</a></p>", Inline("<p>Go |</p>", Pieces.Link("a & b")));

    [Fact]
    public void AnImageIsWrittenWithItsSourceQuotedAndAnEmptyAlt() =>
        Assert.Equal("<p>x<img src=\"a&quot;b&amp;c.png\" alt=\"\">|</p>", Inline("<p>x|</p>", Pieces.Image("a\"b&c.png")));

    [Fact]
    public void ABlockFollowsTheParagraphTheCaretIsInIndentedAsItIs()
    {
        var page = "<body>\n  <p>one| two</p>\n  <p>three</p>\n</body>";

        Assert.Equal(
            "<body>\n  <p>one two</p>\n  <div>\n    <p>[&nbsp;]</p>\n  </div>\n  <p>three</p>\n</body>",
            Block(page, Pieces.Division));
    }

    [Fact]
    public void ABlockInAParagraphOfAListItemFollowsTheParagraphNotTheItem() =>
        Assert.Equal("<ul><li><p>a</p><hr>|</li></ul>", Block("<ul><li><p>a|</p></li></ul>", Pieces.Rule));

    [Fact]
    public void ABlockInAListItemsOwnTextGoesAtTheCaret() =>
        Assert.Equal("<ul><li>a<hr>|b</li></ul>", Block("<ul><li>a|b</li></ul>", Pieces.Rule));

    [Fact]
    public void ABlockInATableCellsParagraphStaysInTheCell() =>
        Assert.Equal("<table><tr><td><p>a</p><hr>|</td></tr></table>", Block("<table><tr><td><p>a|</p></td></tr></table>", Pieces.Rule));

    [Fact]
    public void ABlockInAHeadingInsideStrongFollowsTheHeading() =>
        Assert.Equal("<body><h1><strong>a</strong></h1><hr>|</body>", Block("<body><h1><strong>a|</strong></h1></body>", Pieces.Rule));

    [Fact]
    public void ABlockInAPageWithoutABodyFollowsTheTopBlock() =>
        Assert.Equal("<p>one</p>\n<hr>|<p>two</p>", Block("<p>o|ne</p><p>two</p>", Pieces.Rule));

    [Fact]
    public void ABlockOnABlankPagesBodyGoesAtTheCaret()
    {
        var page = "<body>\n|\n</body>";

        Assert.Equal("<body>\n<hr>|\n</body>", Block(page, Pieces.Rule));
    }

    [Fact]
    public void ATableLeavesTheCaretInItsFirstCell()
    {
        var made = Block("<body><p>a|</p></body>", Pieces.Table);

        Assert.StartsWith("<body><p>a</p><table>\n  <tr>\n    <td>[&nbsp;]</td>", made, StringComparison.Ordinal);
        Assert.Equal(4, made.Split("<td>").Length - 1);
    }

    [Fact]
    public void EveryPieceAndSnippetReadsBackAsWellFormedMarkup()
    {
        HtmlPiece[] pieces = [Pieces.LineBreak, Pieces.Rule, Pieces.Table, Pieces.Division, Pieces.Image("a.png"), Pieces.Link("x"), .. Pieces.Snippets.Select(snippet => snippet.Piece)];

        foreach (var piece in pieces)
        {
            var page = $"<body><div>{piece.Html}</div></body>";
            Assert.Empty(PageStructure.Read(page).Warnings);
            Assert.InRange(piece.SelectStart + piece.SelectLength, 0, piece.Html.Length);
        }
    }

    [Fact]
    public void SnippetsHaveKeysOfTheirOwn() =>
        Assert.Equal(Pieces.Snippets.Count, Pieces.Snippets.Select(snippet => snippet.Key).Distinct().Count());

    [Theory]
    [InlineData("img/logo.png", "img/logo.png")]
    [InlineData("my pictures/a b.png", "my%20pictures/a%20b.png")]
    [InlineData("../shared/x.png", "../shared/x.png")]
    public void AnImageBesideThePageIsNamedRelatively(string relative, string expected)
    {
        var folder = Path.Combine(Path.GetTempPath(), "site", "pages");
        var path = Path.GetFullPath(Path.Combine(folder, relative));

        var reference = PageResources.Reference(folder, path);

        Assert.Equal(expected, reference);
        Assert.Equal(path, PageResources.Find(folder, reference));
    }

    [Fact]
    public void AnUntitledPageNamesAnImageByItsFileAddress()
    {
        var path = Path.Combine(Path.GetTempPath(), "a b.png");

        var reference = PageResources.Reference(null, path);

        Assert.StartsWith("file:", reference, StringComparison.Ordinal);
        Assert.Equal(Path.GetFullPath(path), PageResources.Find(null, reference));
    }
}
