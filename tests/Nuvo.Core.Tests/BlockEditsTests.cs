using Nuvo.Core.Editing;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary>
/// <see cref="BlockEdits"/>: Format, alignment, and lists for the blocks a selection is in. Pages are written with the
/// selection as <c>[</c> to <c>]</c>, or the caret as <c>|</c>, and the result with the selection after the edit.
/// </summary>
public sealed class BlockEditsTests
{
    private static (string Text, int Start, int End) Marked(string marked)
    {
        if (marked.IndexOf('|', StringComparison.Ordinal) is var caret and >= 0)
            return (marked.Remove(caret, 1), caret, caret);
        var start = marked.IndexOf('[', StringComparison.Ordinal);
        var end = marked.IndexOf(']', StringComparison.Ordinal) - 1;
        return (marked.Remove(start, 1).Remove(end, 1), start, end);
    }

    private static string After(string marked, Func<PageStructure, int, int, FormatEdit> make)
    {
        var (text, start, end) = Marked(marked);
        var made = make(PageStructure.Read(text), start, end);
        var result = made.Edit.ApplyTo(text);
        return made.Start == made.End ? result.Insert(made.Start, "|") : result.Insert(made.End, "]").Insert(made.Start, "[");
    }

    private static string Align(string marked, string? alignment) =>
        After(marked, (structure, start, end) => BlockEdits.Align(structure, start, end, alignment));

    private static string List(string marked, string kind) =>
        After(marked, (structure, start, end) => BlockEdits.List(structure, start, end, kind));

    private static TextProperties Properties(string marked)
    {
        var (text, start, end) = Marked(marked);
        return BlockEdits.PropertiesOf(PageStructure.Read(text), start, end);
    }

    [Theory]
    [InlineData("<p class=x>on|e <b>two</b></p>", "<h2 class=x>on|e <b>two</b></h2>")]
    [InlineData("<P>o<em>n|</em>e</P>", "<H2>o<em>n|</em>e</H2>")]
    public void FormatRenamesTheBlockTheCaretIsIn(string marked, string expected) =>
        Assert.Equal(expected, After(marked, (structure, start, end) => BlockEdits.Rename(structure, start, end, "h2")));

    [Fact]
    public void FormatKeepsASelectionOfTheWholeBlock() =>
        Assert.Equal("[<pre>x</pre>]", After("[<p>x</p>]", (structure, start, end) => BlockEdits.Rename(structure, start, end, "pre")));

    [Fact]
    public void FormatOutsideAParagraphIsRefused()
    {
        var (text, start, end) = Marked("<div>o|ne</div>");
        Assert.Equal(FormatEditProblem.NoBlock,
            Assert.Throws<FormatEditException>(() => BlockEdits.Rename(PageStructure.Read(text), start, end, "h1")).Problem);
    }

    [Theory]
    [InlineData("<p>o|ne</p>", "center", "<p style=\"text-align: center\">o|ne</p>")]
    [InlineData("<p style='color: red'>o|ne</p>", "right", "<p style='color: red; text-align: right'>o|ne</p>")]
    [InlineData("<p style='color: red;'>o|ne</p>", "right", "<p style='color: red; text-align: right'>o|ne</p>")]
    [InlineData("<p style='text-align:left;color:red'>o|ne</p>", "justify", "<p style='text-align:justify;color:red'>o|ne</p>")]
    [InlineData("<p style='color: red; text-align: left'>o|ne</p>", null, "<p style='color: red'>o|ne</p>")]
    [InlineData("<p style='text-align: left; color: red'>o|ne</p>", null, "<p style='color: red'>o|ne</p>")]
    [InlineData("<p class=a style=\"text-align: left\">o|ne</p>", null, "<p class=a>o|ne</p>")]
    [InlineData("<p align=left>o|ne</p>", "center", "<p align=center>o|ne</p>")]
    [InlineData("<p align=left>o|ne</p>", null, "<p>o|ne</p>")]
    [InlineData("<ul><li>o|ne</li></ul>", "right", "<ul><li style=\"text-align: right\">o|ne</li></ul>")]
    public void AlignmentGoesInTheBlocksStyle(string marked, string? alignment, string expected) =>
        Assert.Equal(expected, Align(marked, alignment));

    [Fact]
    public void AlignmentCoversEveryBlockTheSelectionIsIn() =>
        Assert.Equal(
            "<p style=\"text-align: center\">o[ne</p>\n<h2 style=\"text-align: center\">two</h2>\n<p style=\"text-align: center\">th]ree</p>",
            Align("<p>o[ne</p>\n<h2>two</h2>\n<p>th]ree</p>", "center"));

    [Fact]
    public void AlignmentOutsideABlockIsRefused()
    {
        var (text, start, end) = Marked("<span>o|ne</span>");
        Assert.Equal(FormatEditProblem.NoBlock,
            Assert.Throws<FormatEditException>(() => BlockEdits.Align(PageStructure.Read(text), start, end, "left")).Problem);
    }

    [Theory]
    [InlineData("<p>o|ne</p>", "ul", "<ul><li>o|ne</li></ul>")]
    [InlineData("<P>o|ne</P>", "ol", "<ol><LI>o|ne</LI></ol>")]
    [InlineData("<h2>o|ne</h2>", "ul", "<ul><li><h2>o|ne</h2></li></ul>")]
    [InlineData("<p>o|ne<h2>two</h2>", "ul", "<ul><li>o|ne</li></ul><h2>two</h2>")]
    public void AListIsMadeFromTheBlock(string marked, string kind, string expected) =>
        Assert.Equal(expected, List(marked, kind));

    [Fact]
    public void AListIsMadeFromEveryBlockTheSelectionIsIn() =>
        Assert.Equal("<ul><li class=a>o[ne</li>\n<li>tw]o</li></ul>\n<p>three</p>", List("<p class=a>o[ne</p>\n<p>tw]o</p>\n<p>three</p>", "ul"));

    [Theory]
    [InlineData("<ul>\n<li>o|ne</li>\n<li>two</li>\n</ul>", "\n<p>o|ne</p>\n<p>two</p>\n")]
    [InlineData("<ul><li>o|ne<li>two</ul>", "<p>o|ne</p><p>two</p>")]
    [InlineData("<ul><li><h2>o|ne</h2></li></ul>", "<h2>o|ne</h2>")]
    public void TheSameKindOfListAgainTakesTheListAway(string marked, string expected) =>
        Assert.Equal(expected, List(marked, "ul"));

    [Fact]
    public void TheOtherKindOfListChangesItsKind() =>
        Assert.Equal("<ol class=x><li>o|ne</li><li>two</li></ol>", List("<ul class=x><li>o|ne</li><li>two</li></ul>", "ol"));

    [Fact]
    public void AListOutsideABlockIsRefused()
    {
        var (text, start, end) = Marked("<table><tr><td>o|ne</td></tr></table>");
        Assert.Equal(FormatEditProblem.NoBlock,
            Assert.Throws<FormatEditException>(() => BlockEdits.List(PageStructure.Read(text), start, end, "ul")).Problem);
    }

    [Fact]
    public void PropertiesComeFromWhatTheSelectionIsIn()
    {
        var shown = Properties("<ol><li style='text-align: Right'><a href=x><strong>o|ne</strong></a></li></ol>");

        Assert.Null(shown.Format);
        Assert.Equal(2, shown.Link);
        Assert.True(shown.Strong);
        Assert.False(shown.Emphasis);
        Assert.True(shown.CanAlign);
        Assert.Equal("right", shown.Alignment);
        Assert.True(shown.CanList);
        Assert.Equal("ol", shown.List);
    }

    [Fact]
    public void AParagraphsPropertiesNameIt()
    {
        var shown = Properties("<body><p align=center><i>o|ne</i></p></body>");

        Assert.Equal(1, shown.Format);
        Assert.Null(shown.Link);
        Assert.True(shown.Emphasis);
        Assert.Equal("center", shown.Alignment);
        Assert.True(shown.CanList);
        Assert.Null(shown.List);
    }

    [Fact]
    public void ATableCellCanBeAlignedButNotListed()
    {
        var shown = Properties("<table><tr><td>o|ne</td></tr></table>");

        Assert.True(shown.CanAlign);
        Assert.False(shown.CanList);
        Assert.Null(shown.Format);
    }
}
