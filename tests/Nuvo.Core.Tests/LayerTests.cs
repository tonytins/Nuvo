using System.Text.Json;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary>A drawing with one layer over another, such as a header stuck over the page's text.</summary>
public sealed class LayerTests
{
    private const string Page = "<header>Menu</header><p>First</p><p>Second</p><p>Third</p>";

    // Each character is 10 wide, and each line 20 tall. The header, 400 wide and 30 tall, would be at 0; scrolled to 100,
    // it's stuck at 100 over the first paragraph, at 105. The second is at 140 and the third at 200.
    private static DrawnPage Stuck(IReadOnlyList<MapLayer>? layers)
    {
        var tree = PageTree.Make(PageStructure.Read(Page));
        MapBox Box(string text, float x, float y, float width, float height) => new(tree.Nodes[NodeOf(tree, text)].Parent ?? -1, x, y, width, height);
        MapPiece Piece(string text, float x, float y) =>
            new(NodeOf(tree, text), 0, text.Length, x, y, text.Length * 10, 20, [.. Enumerable.Repeat(10f, text.Length)]);
        return new DrawnPage(tree, new PageMap(800, 2000,
            [Box("First", 0, 105, 800, 20), Box("Second", 0, 140, 800, 20), Box("Third", 0, 200, 800, 20), Box("Menu", 0, 100, 400, 30)],
            [Piece("First", 200, 105), Piece("Second", 0, 140), Piece("Third", 0, 200), Piece("Menu", 0, 105)], null, layers));
    }

    private static DrawnPage Stuck(float top = 0) =>
        Stuck([new MapLayer([0, 3], [0, 3]), new MapLayer([3, 4], [3, 4], new MapSticky(0, top))]);

    private static int NodeOf(PageTree tree, string text) => Enumerable.Range(0, tree.Nodes.Count).First(node => tree.Nodes[node].Text == text);

    private static int In(string text) => Page.IndexOf(text, StringComparison.Ordinal);

    [Fact]
    public void AClickOnWhatsStuckNeverFindsTheTextUnderIt()
    {
        var drawn = Stuck();

        // Right on the first paragraph's hidden text.
        Assert.Equal(In("Menu") + 4, drawn.PlaceAt(220, 110));
        // Beside the header, where the first paragraph shows, the header's text isn't on its line.
        Assert.Equal(In("First") + 5, drawn.PlaceAt(500, 110));
        Assert.Null(drawn.PlaceAt(20, 102));
        // A map that doesn't say finds the nearest, as it did.
        Assert.Equal(In("First") + 2, Stuck(layers: null).PlaceAt(220, 110));
    }

    [Fact]
    public void UpAndDownKeepToTheCaretsLayer()
    {
        var drawn = Stuck();

        Assert.Equal(115, drawn.LineBeside(In("Second"), down: false));
        Assert.Equal(In("First"), drawn.PlaceBeside(In("Second"), 0, 115));
        Assert.Null(drawn.LineBeside(In("Menu"), down: true));
        // Both are drawn at one height, one after the other.
        Assert.Equal(In("First"), drawn.LineEdge(In("First") + 2, end: false));
        Assert.Equal(In("Menu") + 4, drawn.LineEdge(In("Menu"), end: true));
    }

    [Fact]
    public void WhatsScrolledToIsKeptClearOfWhatWouldBeStuckOverIt()
    {
        var drawn = Stuck(top: 5);
        var (page, header) = (drawn.LayerOfText(In("First")), drawn.LayerOfText(In("Menu")));

        Assert.Equal((0, 1), (page, header));
        Assert.Equal(1, drawn.LayerOfElement(0));
        Assert.Equal(0, drawn.LayerOfElement(1));
        Assert.Equal(35, drawn.StuckOver(page, 10, 900, most: 200));
        // Beside it, above where it starts, inside it, or under one too tall to be clear of.
        Assert.Equal(0, drawn.StuckOver(page, 500, 900, most: 200));
        Assert.Equal(0, drawn.StuckOver(page, 10, 0, most: 200));
        Assert.Equal(0, drawn.StuckOver(header, 10, 900, most: 200));
        Assert.Equal(0, drawn.StuckOver(page, 10, 900, most: 34));
    }

    [Fact]
    public void ASelectionIsntDrawnOverWhatsStuckOverIt()
    {
        var drawn = Stuck();

        Assert.Equal([140f, 200f, 105f], drawn.AreasBetween(0, Page.Length).Select(area => area.Y));
        Assert.Equal(0, drawn.AreasBetween(0, Page.Length)[^1].X);
        Assert.Empty(drawn.AreasBetween(In("First"), In("First") + 5));
        Assert.True(drawn.IsUnderStuck(0, new PageArea(220, 105, 0, 20)));
        Assert.False(drawn.IsUnderStuck(1, new PageArea(220, 105, 0, 20)));
        Assert.False(drawn.IsUnderStuck(0, new PageArea(500, 105, 0, 20)));
    }

    [Theory]
    [InlineData("""[{"boxes":[0,99],"pieces":[0,99],"sticky":{"y":0,"top":0}}]""")]
    [InlineData("""[null,{},{"boxes":[3],"pieces":[-1,2],"sticky":{"y":0,"top":0}}]""")]
    [InlineData("""[{"boxes":[2,1],"pieces":[2,1]},{"boxes":[4,4],"pieces":[4,4],"sticky":{"y":0,"top":0}}]""")]
    [InlineData("[]")]
    public void LayersThatMakeNoSenseArePassedOver(string json)
    {
        var drawn = Stuck(JsonSerializer.Deserialize<MapLayer[]>(json, RenderJson.Options));

        Assert.Equal(In("Second") + 1, drawn.PlaceAt(10, 150));
        Assert.Equal(0, drawn.StuckOver(0, 10, 900, most: 200));
        Assert.Equal(0, drawn.LayerOfElement(2));
        Assert.NotEmpty(drawn.AreasBetween(0, Page.Length));
    }

    [Fact]
    public void LayersAreReadAsPgmkWritesThem()
    {
        var reply = RenderReply.Parse("""
            {"map":{"width":800,"height":900,"boxes":[],"pieces":[],"layers":[{"boxes":[0,5],"pieces":[0,2]},{"boxes":[5,6],"pieces":[2,2],"sticky":{"y":28.5,"top":10}}]}}
            """.Trim());

        var layers = reply.Map?.Layers ?? [];
        Assert.Equal(2, layers.Count);
        Assert.Null(layers[0].Sticky);
        Assert.Equal([5, 6], layers[1].Boxes);
        Assert.Equal(new MapSticky(28.5f, 10), layers[1].Sticky);
    }
}
