using Nuvo.Core.Editing;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary>
/// <see cref="FormatEdits"/>: strong, emphasis, and links added to a selection or taken away, nesting properly and
/// keeping every other tag. Pages are written with the selection as <c>[</c> to <c>]</c>, or the caret as <c>|</c>,
/// and the result with the selection after the edit.
/// </summary>
public sealed class FormatEditsTests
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

    private static string Strong(string marked) =>
        After(marked, (structure, start, end) => FormatEdits.Toggle(structure, start, end, "strong", FormatEdits.Strong));

    private static FormatEditProblem Refused(string marked, Func<PageStructure, int, int, FormatEdit> make)
    {
        var (text, start, end) = Marked(marked);
        return Assert.Throws<FormatEditException>(() => make(PageStructure.Read(text), start, end)).Problem;
    }

    [Fact]
    public void TheSelectionIsMadeStrong() => Assert.Equal("<p>a<strong>[bc]</strong>d</p>", Strong("<p>a[bc]d</p>"));

    [Fact]
    public void AnElementPartlySelectedIsMarkedUpInside() =>
        Assert.Equal("<p>a<strong>[b</strong><i><strong>c]</strong>d</i></p>", Strong("<p>a[b<i>c]d</i></p>"));

    [Fact]
    public void BlocksAreMarkedUpInsideNeverAround()
    {
        Assert.Equal("<p>a<strong>[b</strong></p><p><strong>c]</strong>d</p>", Strong("<p>a[b</p><p>c]d</p>"));
        Assert.Equal("<p>a<strong>[b</strong></p><p><strong>mid</strong></p><p><strong>c]</strong>d</p>",
            Strong("<p>a[b</p><p>mid</p><p>c]d</p>"));
    }

    [Fact]
    public void StrongWhollyInsideIsTakenAwaySoNothingIsStrongTwice() =>
        Assert.Equal("<p><strong>[abc]</strong></p>", Strong("<p>[a<b>b</b>c]</p>"));

    [Fact]
    public void WhitespaceAloneIsntMarkedUp() =>
        Assert.Equal("<p>a[ <i><strong>b]</strong></i></p>", Strong("<p>a[ <i>b]</i></p>"));

    [Fact]
    public void ASelectionMadeBackwardsIsMadeStrongTheSame()
    {
        var (text, start, end) = Marked("<p>a[bc]d</p>");

        var made = FormatEdits.Toggle(PageStructure.Read(text), end, start, "strong", FormatEdits.Strong);

        Assert.Equal("<p>a<strong>bc</strong>d</p>", made.Edit.ApplyTo(text));
        Assert.Equal((start + "<strong>".Length, end + "<strong>".Length), (made.Start, made.End));
    }

    [Fact]
    public void AnImageLeftOutOfTheSelectionStaysStrong()
    {
        Assert.Equal("<p><strong><img src=x.png></strong>[ab]</p>", Strong("<p><strong><img src=x.png>[ab]</strong></p>"));
        Assert.Equal("<p><strong> <img src=x.png> </strong>[ab]</p>", Strong("<p><strong> <img src=x.png> [ab]</strong></p>"));
    }

    [Fact]
    public void ATagTakenAwayAtAnEdgeOfTheSelectionLeavesItOnTheSameText()
    {
        Assert.Equal("<p>a<strong>[bc]</strong></p>", Strong("<p>a[<strong>b</strong>c]</p>"));
        Assert.Equal("<p><strong>[ab]</strong>c</p>", Strong("<p>[a<strong>b</strong>]c</p>"));
    }

    [Fact]
    public void StrongAroundAllOfItIsTakenAway()
    {
        Assert.Equal("<p>[abc]</p>", Strong("<p><strong>[abc]</strong></p>"));
        // With only the caret in it, the whole element goes.
        Assert.Equal("<p>xa|b</p>", Strong("<p>x<b>a|b</b></p>"));
    }

    [Fact]
    public void TakingStrongFromPartOfItSplitsIt()
    {
        Assert.Equal("<p><strong>a</strong>[b]<strong>c</strong></p>", Strong("<p><strong>a[b]c</strong></p>"));
        // At its start, its own start tag goes.
        Assert.Equal("<p>[ab]<strong>c</strong></p>", Strong("<p><strong>[ab]c</strong></p>"));
        // Opened again with its attributes, but not its id.
        Assert.Equal("<p><b id=\"x\" class=\"y\">a</b>[b]<b class=\"y\">c</b></p>", Strong("<p><b id=\"x\" class=\"y\">a[b]c</b></p>"));
    }

    [Fact]
    public void TakingStrongAwayClosesAndOpensTheElementsInsideIt() =>
        Assert.Equal("<p><strong><i>a</i></strong><i>[b]</i><strong><i>c</i></strong></p>", Strong("<p><strong><i>a[b]c</i></strong></p>"));

    [Fact]
    public void ACaretOutsideStrongHasNothingToMarkUp() =>
        Assert.Equal(FormatEditProblem.NothingSelected,
            Refused("<p>a|b</p>", (structure, start, end) => FormatEdits.Toggle(structure, start, end, "strong", FormatEdits.Strong)));

    [Fact]
    public void ASelectionOutsideTextIsRefused() =>
        Assert.Equal(FormatEditProblem.NotInText,
            Refused("<p[>a]</p>", (structure, start, end) => FormatEdits.Toggle(structure, start, end, "strong", FormatEdits.Strong)));

    [Fact]
    public void EmphasisIsEm()
    {
        Assert.Equal("<p><em>[a]</em></p>", After("<p>[a]</p>", (structure, start, end) => FormatEdits.Toggle(structure, start, end, "em", FormatEdits.Emphasis)));
        Assert.Equal("<p>[a]</p>", After("<p><i>[a]</i></p>", (structure, start, end) => FormatEdits.Toggle(structure, start, end, "em", FormatEdits.Emphasis)));
    }

    [Fact]
    public void ALinkIsMadeWithAnEmptyAddress()
    {
        Assert.Equal("<p>a<a href=\"\">[b]</a>c</p>", After("<p>a[b]c</p>", FormatEdits.Link));
        // A link can't hold another.
        Assert.Equal("<p><a href=\"\">[abc]</a></p>", After("<p>[a<a href=\"x\">b</a>c]</p>", FormatEdits.Link));
        Assert.Equal(FormatEditProblem.NothingSelected, Refused("<p>a|b</p>", FormatEdits.Link));
    }

    [Fact]
    public void UnlinkTakesTheWholeLinkAway()
    {
        Assert.Equal("<p>a|b</p>", After("<p><a href=\"x\">a|b</a></p>", FormatEdits.Unlink));
        Assert.Equal("<p>a[b]c</p>", After("<p><a href=\"x\">a[b]c</a></p>", FormatEdits.Unlink));
        Assert.Equal(FormatEditProblem.NotFormatted, Refused("<p>a|b</p>", FormatEdits.Unlink));
    }

    [Fact]
    public void TheElementAroundASelectionIsFound()
    {
        var (text, start, end) = Marked("<p><a href=\"x\"><b>a[b]</b></a></p>");
        var structure = PageStructure.Read(text);

        Assert.Equal("a", structure.Elements[FormatEdits.Around(structure, start, end, FormatEdits.Links) ?? -1].Name);
        Assert.Equal("b", structure.Elements[FormatEdits.Around(structure, start, end, FormatEdits.Strong) ?? -1].Name);
        Assert.Null(FormatEdits.Around(structure, start, end, FormatEdits.Emphasis));
    }
}
