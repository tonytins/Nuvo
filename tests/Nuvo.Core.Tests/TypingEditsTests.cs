using Nuvo.Core.Editing;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary>
/// <see cref="TypingEdits"/>: typing, Backspace, Delete, and Enter in the design view, each one edit that keeps the
/// tags it doesn't have to change. Pages are written with the caret as <c>|</c>, or a selection as <c>[</c> to
/// <c>]</c>, and the result with the caret where the edit leaves it.
/// </summary>
public sealed class TypingEditsTests
{
    // The page without its marks, and the places they mark: the selection's start and end, the same for a caret.
    private static (string Text, int Start, int End) Marked(string marked)
    {
        if (marked.IndexOf('|', StringComparison.Ordinal) is var caret and >= 0)
            return (marked.Remove(caret, 1), caret, caret);
        var start = marked.IndexOf('[', StringComparison.Ordinal);
        var end = marked.IndexOf(']', StringComparison.Ordinal) - 1;
        return (marked.Remove(start, 1).Remove(end, 1), start, end);
    }

    private static string After(string marked, Func<PageStructure, int, int, TypingEdit> make)
    {
        var (text, start, end) = Marked(marked);
        var typed = make(PageStructure.Read(text), start, end);
        return typed.Edit.ApplyTo(text).Insert(typed.Caret, "|");
    }

    private static string Type(string marked, string typed) => After(marked, (structure, start, end) => TypingEdits.Type(structure, start, end, typed));

    private static string Backspace(string marked) => After(marked, (structure, start, _) => TypingEdits.DeleteBefore(structure, start));

    private static string Delete(string marked) => After(marked, (structure, start, _) => TypingEdits.DeleteAfter(structure, start));

    private static string Enter(string marked, bool lineBreak = false) =>
        After(marked, (structure, start, end) => TypingEdits.Split(structure, start, end, lineBreak));

    private static TypingEditProblem Refused(string marked, Func<PageStructure, int, int, TypingEdit> make)
    {
        var (text, start, end) = Marked(marked);
        return Assert.Throws<TypingEditException>(() => make(PageStructure.Read(text), start, end)).Problem;
    }

    [Fact]
    public void TypingGoesInAtTheCaret() => Assert.Equal("<p>abx|c</p>", Type("<p>ab|c</p>", "x"));

    [Fact]
    public void MarkupTypedIsWrittenAsText() => Assert.Equal("<p>a&lt;b&gt; &amp;|</p>", Type("<p>a|</p>", "<b> &"));

    [Fact]
    public void ASpaceAfterASpaceIsANoBreakSpace()
    {
        Assert.Equal("<p>a &nbsp; |</p>", Type("<p>a|</p>", "   "));
        Assert.Equal("<p>a &nbsp;|b</p>", Type("<p>a |b</p>", " "));
        // Before a space, a plain one: it's drawn, and the space after it is the one that collapses.
        Assert.Equal("<p>a | b</p>", Type("<p>a| b</p>", " "));
        Assert.Equal("<p>on quite | the</p>", Type("<p>on| the</p>", " quite "));
        // At a block's start.
        Assert.Equal("<p>&nbsp;|a</p>", Type("<p>|a</p>", " "));
    }

    [Fact]
    public void InPreSpacesAndNewLinesAreWrittenAsTheyAre() => Assert.Equal("<pre>a  \n&lt;|</pre>", Type("<pre>a|</pre>", "  \n<"));

    [Fact]
    public void ControlCharactersArentTyped() => Assert.Equal("<p>ax|</p>", Type("<p>a|</p>", "\u0001x\r\n"));

    [Fact]
    public void TypingOverASelectionKeepsTheTagsReachingOutsideIt()
    {
        Assert.Equal("<p>Sx|<b>ld</b></p>", Type("<p>S[ome <b>bo]ld</b></p>", "x"));
        // An element wholly selected goes with its text.
        Assert.Equal("<p>x|</p>", Type("<p>[a <i>b</i> c]</p>", "x"));
        // Selected backwards, the same.
        var (text, start, end) = Marked("<p>S[ome <b>bo]ld</b></p>");
        var typed = TypingEdits.Type(PageStructure.Read(text), end, start, "x");
        Assert.Equal("<p>Sx<b>ld</b></p>", typed.Edit.ApplyTo(text));
    }

    [Fact]
    public void TypingInAPlaceholderReplacesIt() =>
        Assert.Equal("<p>a</p><p>x|</p>", Type("<p>a</p><p>|&nbsp;</p>", "x"));

    [Fact]
    public void AnAuthorsNoBreakSpaceAmongTextStays() =>
        Assert.Equal("<p>a&nbsp;x|</p>", Type("<p>a&nbsp;|</p>", "x"));

    [Fact]
    public void TypingOutsideTextIsRefused()
    {
        Assert.Equal(TypingEditProblem.NotInText, Refused("<p|>a</p>", (structure, start, end) => TypingEdits.Type(structure, start, end, "x")));
        Assert.Equal(TypingEditProblem.NotInText, Refused("<script>a|</script>", (structure, start, end) => TypingEdits.Type(structure, start, end, "x")));
        Assert.Equal(TypingEditProblem.NotInText, Refused("<p>a</p>|", (structure, start, end) => TypingEdits.Split(structure, start, end, false)));
    }

    [Fact]
    public void DeletingASelectionKeepsTheTagsReachingOutsideIt()
    {
        Assert.Equal("<p>a|<b>d</b></p>", After("<p>a[b <b>c]d</b></p>", TypingEdits.Delete));
        // A block left with nothing in it keeps a placeholder, so it's drawn.
        Assert.Equal("<p>|&nbsp;</p>", After("<p>[abc]</p>", TypingEdits.Delete));
    }

    [Fact]
    public void BackspaceDeletesWhatsDrawnBeforeTheCaret()
    {
        Assert.Equal("<p>a|c</p>", Backspace("<p>ab|c</p>"));
        // A character reference, a surrogate pair, and whitespace drawn as one space are each one character.
        Assert.Equal("<p>a|b</p>", Backspace("<p>a&amp;|b</p>"));
        Assert.Equal("<p>a|b</p>", Backspace("<p>a😀|b</p>"));
        Assert.Equal("<p>a|b</p>", Backspace("<p>a \n  |b</p>"));
        Assert.Equal("<p>|&nbsp;</p>", Backspace("<p>a|</p>"));
    }

    [Fact]
    public void BackspaceReachesAcrossInlineTagsAndDeletesABreakWhole()
    {
        // The caret stays inside <b>.
        Assert.Equal("<p>a<b>|c</b></p>", Backspace("<p>ab<b>|c</b></p>"));
        Assert.Equal("<p>a|b</p>", Backspace("<p>a<br>|b</p>"));
        Assert.Equal("<p>a|b</p>", Backspace("<p>a<img src=\"x.png\">|b</p>"));
    }

    [Fact]
    public void BackspaceDoesntJoinBlocksYet()
    {
        Assert.Equal(TypingEditProblem.CrossesBlock, Refused("<p>a</p>\n<p>|b</p>", (structure, start, _) => TypingEdits.DeleteBefore(structure, start)));
        Assert.Equal(TypingEditProblem.AtEdge, Refused("<body>\n<p>|a</p></body>", (structure, start, _) => TypingEdits.DeleteBefore(structure, start)));
    }

    [Fact]
    public void DeleteDeletesWhatsDrawnAfterTheCaret()
    {
        Assert.Equal("<p>a|c</p>", Delete("<p>a|bc</p>"));
        Assert.Equal("<p><b>a|</b>c</p>", Delete("<p><b>a|</b>bc</p>"));
        Assert.Equal("<p>a|b</p>", Delete("<p>a|<br>b</p>"));
        Assert.Equal(TypingEditProblem.CrossesBlock, Refused("<p>a|</p><p>b</p>", (structure, start, _) => TypingEdits.DeleteAfter(structure, start)));
        Assert.Equal(TypingEditProblem.AtEdge, Refused("<body><p>a|</p>\n</body>", (structure, start, _) => TypingEdits.DeleteAfter(structure, start)));
    }

    [Fact]
    public void EnterSplitsTheParagraph()
    {
        Assert.Equal("<p>ab</p><p>|cd</p>", Enter("<p>ab|cd</p>"));
        Assert.Equal("<ul><li>a</li><li>|b</ul>", Enter("<ul><li>a|b</ul>"));
        Assert.Equal("<h2>a</h2><h2>|b</h2>", Enter("<h2>a|b</h2>"));
    }

    [Fact]
    public void EnterReopensTheElementsAroundTheCaretWithoutTheirIds() =>
        Assert.Equal("<p class=\"x\" id=\"y\">a<b>b</b></p><p class=\"x\"><b>|c</b></p>",
            Enter("<p class=\"x\" id=\"y\">a<b>b|c</b></p>"));

    [Fact]
    public void AnEmptyHalfGetsAPlaceholder()
    {
        Assert.Equal("<p>ab</p><p>|&nbsp;</p>", Enter("<p>ab|</p>"));
        Assert.Equal("<p>&nbsp;</p><p>|ab</p>", Enter("<p>|ab</p>"));
    }

    [Fact]
    public void EnterOverASelectionKeepsTheTagsReachingOutsideIt() =>
        Assert.Equal("<p>a</p><p>|<b>d</b></p>", Enter("<p>a[b<b>c]d</b></p>"));

    [Fact]
    public void ShiftEnterAndTextOutsideAParagraphBreakTheLine()
    {
        Assert.Equal("<p>a<br>|b</p>", Enter("<p>a|b</p>", lineBreak: true));
        Assert.Equal("<div>a<br>|b</div>", Enter("<div>a|b</div>"));
        // A new last line has something on it to be drawn.
        Assert.Equal("<div>a<br>|&nbsp;</div>", Enter("<div>a|</div>"));
    }

    [Fact]
    public void EnterInPreIsANewLine() => Assert.Equal("<pre>a\n|b</pre>", Enter("<pre>a|b</pre>"));
}
