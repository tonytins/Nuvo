using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary>
/// <see cref="DrawnPage"/>'s caret: from a click to a place in the page's text, and back to where it's drawn, and how
/// it steps through what's drawn.
/// </summary>
public sealed class DrawnPageTests
{
    // <p>One <b>two</b> three four</p>, every character 10 pixels wide, wrapped after "three ":
    //   line 1, y 0:  "One " (x 0), "two" (x 40), " three " (x 70, its last space collapsed)
    //   line 2, y 20: "four" (x 0)
    // In the text, "One " is 3 to 7, "two" 10 to 13, and " three four" 17 to 28.
    private const string Page = "<p>One <b>two</b> three four</p>";

    private static DrawnPage Wrapped(bool inPicture = true)
    {
        var tree = PageTree.Make(PageStructure.Read(Page));
        List<float> Advances(params float[] each) => inPicture ? [.. each] : [];
        return new DrawnPage(tree, new PageMap(800, 40, [],
        [
            new MapPiece(1, 0, 4, 0, 0, 40, 20, Advances(10, 10, 10, 10)),
            new MapPiece(3, 0, 3, 40, 0, 30, 20, Advances(10, 10, 10)),
            new MapPiece(4, 0, 7, 70, 0, 60, 20, Advances(10, 10, 10, 10, 10, 10, 0)),
            new MapPiece(4, 7, 11, 0, 20, 40, 20, Advances(10, 10, 10, 10)),
        ]));
    }

    // One run, one piece at the page's top-left, with these advances.
    private static DrawnPage OneLine(string page, params float[] advances)
    {
        var tree = PageTree.Make(PageStructure.Read(page));
        var run = tree.Nodes.Select((node, index) => (node, index)).First(pair => pair.node.Text is not null).index;
        return new DrawnPage(tree, new PageMap(800, 20, [], [new MapPiece(run, 0, advances.Length, 0, 0, advances.Sum(), 20, advances)]));
    }

    [Fact]
    public void AClickPlacesTheCaretAtTheNearestBoundary()
    {
        var drawn = Wrapped();

        // Before the n of One: the click is short of the n's middle.
        Assert.Equal(4, drawn.PlaceAt(12, 10));
        // Inside <b>, before the t of two.
        Assert.Equal(10, drawn.PlaceAt(44, 10));
        // Past the line's end, before the collapsed space, which isn't drawn.
        Assert.Equal(23, drawn.PlaceAt(500, 10));
        Assert.Equal(24, drawn.PlaceAt(0, 30));
    }

    [Fact]
    public void AClickWhereNoLineIsDrawnPlacesNothing()
    {
        Assert.Null(Wrapped().PlaceAt(10, 55));
        // Off the picture, the map doesn't say where each character went.
        Assert.Null(Wrapped(inPicture: false).PlaceAt(12, 10));
    }

    [Fact]
    public void TheCaretIsDrawnWhereItsPlaceIs()
    {
        var drawn = Wrapped();

        Assert.Equal(new CaretPlace(10, 0, 20, Exact: true), drawn.CaretAt(4));
        Assert.Equal(new CaretPlace(40, 0, 20, Exact: true), drawn.CaretAt(10));
        // Where the line wraps, at the start of the next.
        Assert.Equal(new CaretPlace(0, 20, 20, Exact: true), drawn.CaretAt(24));
        Assert.Equal(new CaretPlace(40, 20, 20, Exact: true), drawn.CaretAt(28));
        // In a tag, it isn't drawn.
        Assert.Null(drawn.CaretAt(1));
        Assert.Null(drawn.CaretAt(15));
    }

    [Fact]
    public void OffThePictureOnlyTheCaretsLineIsKnown() =>
        Assert.Equal(new CaretPlace(40, 0, 20, Exact: false), Wrapped(inPicture: false).CaretAt(11));

    [Fact]
    public void ASelectionIsDrawnOverTheTextBetweenTags()
    {
        var drawn = Wrapped();

        Assert.Equal([new PageArea(20, 0, 20, 20), new PageArea(40, 0, 20, 20)], drawn.AreasBetween(5, 12));
        // The whole paragraph, tags and all, on both lines; the collapsed space adds nothing.
        Assert.Equal(
            [new PageArea(0, 0, 40, 20), new PageArea(40, 0, 30, 20), new PageArea(70, 0, 60, 20), new PageArea(0, 20, 40, 20)],
            drawn.AreasBetween(0, Page.Length));
        Assert.Empty(drawn.AreasBetween(12, 12));
        Assert.Empty(drawn.AreasBetween(13, 17));
    }

    [Fact]
    public void TheCaretStepsThroughWhatsDrawn()
    {
        var drawn = Wrapped();

        Assert.Equal(5, drawn.Step(4, forward: true));
        // On either side of <b>, so text can go inside it or outside.
        Assert.Equal(10, drawn.Step(7, forward: true));
        Assert.Equal(7, drawn.Step(10, forward: false));
        // Past the collapsed space at the line's end, to the next line.
        Assert.Equal(24, drawn.Step(23, forward: true));
        Assert.Equal(23, drawn.Step(24, forward: false));
        // From a tag, to the nearest text.
        Assert.Equal(3, drawn.Step(1, forward: true));
        Assert.Null(drawn.Step(28, forward: true));
        Assert.Null(drawn.Step(3, forward: false));
    }

    [Fact]
    public void HomeAndEndGoToTheLinesEdges()
    {
        var drawn = Wrapped();

        Assert.Equal(3, drawn.LineEdge(11, end: false));
        Assert.Equal(23, drawn.LineEdge(11, end: true));
        Assert.Equal(24, drawn.LineEdge(26, end: false));
        Assert.Equal(28, drawn.LineEdge(26, end: true));
        Assert.Null(drawn.LineEdge(1, end: true));
    }

    [Fact]
    public void UpAndDownFindTheLineBeside()
    {
        var drawn = Wrapped();

        Assert.Equal(30, drawn.LineBeside(11, down: true));
        Assert.Equal(10, drawn.LineBeside(26, down: false));
        Assert.Null(drawn.LineBeside(26, down: true));
        Assert.Null(drawn.LineBeside(11, down: false));
        // Off the picture too, so the view can scroll to it.
        Assert.Equal(30, Wrapped(inPicture: false).LineBeside(11, down: true));
    }

    [Fact]
    public void ACharacterReferenceIsOneStop()
    {
        // a&amp;b draws as a&b: a at 3, &amp; at 4 to 9, b at 9.
        var drawn = OneLine("<p>a&amp;b</p>", 10, 10, 10);

        Assert.Equal(4, drawn.PlaceAt(14, 10));
        Assert.Equal(9, drawn.PlaceAt(24, 10));
        Assert.Equal(9, drawn.Step(4, forward: true));
        // A place inside the reference is drawn after it.
        Assert.Equal(new CaretPlace(20, 0, 20, Exact: true), drawn.CaretAt(6));
    }

    [Fact]
    public void TheCaretNeverStandsInsideASurrogatePair()
    {
        // The emoji's second half moves the pen by nothing.
        var drawn = OneLine("<p>a😀b</p>", 10, 10, 0, 10);

        Assert.Equal(6, drawn.Step(4, forward: true));
        Assert.Equal(4, drawn.Step(6, forward: false));
        Assert.Equal(6, drawn.PlaceAt(22, 10));
    }

    [Fact]
    public void APieceThatDoesntFitItsRunIsPassedOver()
    {
        var tree = PageTree.Make(PageStructure.Read("<p>ab</p>"));
        var drawn = new DrawnPage(tree, new PageMap(800, 20, [],
        [
            new MapPiece(1, 0, 9, 0, 0, 90, 20, [10, 10, 10, 10, 10, 10, 10, 10, 10]),
            new MapPiece(1, -1, 1, 0, 0, 20, 20, [10, 10]),
            new MapPiece(0, 0, 1, 0, 0, 10, 20, [10]),
            new MapPiece(7, 0, 1, 0, 0, 10, 20, [10]),
        ]));

        Assert.Null(drawn.PlaceAt(5, 10));
        Assert.Null(drawn.CaretAt(3));
        Assert.Null(drawn.Step(3, forward: true));
        Assert.Empty(drawn.AreasBetween(0, 9));
    }
}
