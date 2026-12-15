using System.Text.Json;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;
using Nuvo.Core.Styles;

namespace Nuvo.Core.Tests;

/// <summary>
/// <see cref="DesignPage"/> and <see cref="DrawnPage"/>: a page made ready for pgmk with what's beside it,
/// and found again in what it drew.
/// </summary>
public sealed class DesignPageTests
{
    private static int NodeNamed(PageTree tree, string name) =>
        tree.Nodes.Select((node, index) => (node, index)).First(pair => pair.node.Name == name).index;

    [Fact]
    public async Task StylesheetsAndImagesBesideThePageAreSent()
    {
        using TemporaryFolder folder = new();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "site.css"), "p { color: red }", TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(folder.Path, "logo.png"), [1, 2, 3], TestContext.Current.CancellationToken);
        var structure = PageStructure.Read(
            "<html><head><link rel=\"Stylesheet\" href=\"site.css\"><link rel=\"icon\" href=\"site.css\"></head>" +
            "<body><img src=\"logo.png\"><img src=\"missing.png\"></body></html>");

        var page = await DesignPage.PrepareAsync(structure, folder.Path, TestContext.Current.CancellationToken);

        var link = NodeNamed(page.Tree, "link");
        Assert.Equal(new Dictionary<int, string> { [link] = "p { color: red }" }, page.Stylesheets);
        var image = NodeNamed(page.Tree, "img");
        Assert.Equal(new Dictionary<int, string> { [image] = Path.Combine(folder.Path, "logo.png") }, page.Images);
    }

    [Fact]
    public async Task NothingIsTakenFromTheWebOrForAnUntitledPage()
    {
        var structure = PageStructure.Read(
            "<link rel=\"stylesheet\" href=\"http://example.com/a.css\"><img src=\"https://example.com/a.png\"><img src=\"a.png\">");

        var page = await DesignPage.PrepareAsync(structure, null, TestContext.Current.CancellationToken);

        Assert.Empty(page.Stylesheets);
        Assert.Empty(page.Images);
        Assert.Null(page.Request(800, 0, 600, "/tmp/x.png", 1, ColorScheme.Light).Images);
    }

    [Fact]
    public async Task ALinkedSheetsBackgroundImagesAreFoundBesideItAndWrittenAsFullPaths()
    {
        using TemporaryFolder folder = new();
        var css = Directory.CreateDirectory(Path.Combine(folder.Path, "css", "core")).FullName;
        var img = Directory.CreateDirectory(Path.Combine(folder.Path, "img")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(img, "logo.png"), [1, 2, 3], TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            Path.Combine(css, "site.css"),
            "#logo { background-image: url(\"../../img/logo.png\") } p { background: url(missing.png) } " +
            "q { background: url(http://example.com/a.png) }",
            TestContext.Current.CancellationToken);
        var structure = PageStructure.Read("<link rel=\"stylesheet\" href=\"css/core/site.css\"><p>Hi</p>");

        var page = await DesignPage.PrepareAsync(structure, folder.Path, TestContext.Current.CancellationToken);

        var logo = Path.Combine(img, "logo.png");
        var written = logo.Replace('\\', '/');
        Assert.Equal(
            $"#logo {{ background-image: url(\"{written}\") }} p {{ background: url(missing.png) }} " +
            "q { background: url(http://example.com/a.png) }",
            page.Stylesheets[NodeNamed(page.Tree, "link")]);
        Assert.Equal(new Dictionary<string, string> { [written] = logo }, page.BackgroundImages);
        Assert.Same(page.BackgroundImages, page.Request(800, 0, 600, "/tmp/x.png", 1, ColorScheme.Light).BackgroundImages);
    }

    [Fact]
    public async Task ThePagesOwnBackgroundImagesAreFoundBesideThePage()
    {
        using TemporaryFolder folder = new();
        await File.WriteAllBytesAsync(Path.Combine(folder.Path, "sky.png"), [1], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(folder.Path, "sea.png"), [1], TestContext.Current.CancellationToken);
        var structure = PageStructure.Read(
            "<style>body { background: url( 'sky.png' ) }</style><p style=\"background-image: URL(sea.png)\">Hi</p>" +
            "<p style=\"background: url(gone.png)\">Bye</p>");

        var page = await DesignPage.PrepareAsync(structure, folder.Path, TestContext.Current.CancellationToken);

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["sky.png"] = Path.Combine(folder.Path, "sky.png"),
                ["sea.png"] = Path.Combine(folder.Path, "sea.png"),
            },
            page.BackgroundImages);
    }

    [Fact]
    public async Task APageWithoutBackgroundImagesSendsNone()
    {
        var page = await DesignPage.PrepareAsync(
            PageStructure.Read("<p style=\"background: url(a.png)\">Hi</p>"), null, TestContext.Current.CancellationToken);

        Assert.Empty(page.BackgroundImages);
        Assert.Null(page.Request(800, 0, 600, "/tmp/x.png", 1, ColorScheme.Light).BackgroundImages);
    }

    [Fact]
    public async Task ARequestCarriesThePageAndThePartShown()
    {
        var page = await DesignPage.PrepareAsync(PageStructure.Read("<p>Hi</p>"), null, TestContext.Current.CancellationToken);

        var request = page.Request(640, 120, 480, "/tmp/x.png", 7, ColorScheme.Dark);

        Assert.Same(page.Tree.Nodes, request.Nodes);
        Assert.Equal((640f, 120f, 480f, 7), (request.Width, request.Top, request.Height, request.Ticket));
    }

    [Theory]
    [InlineData(ColorScheme.Light, "\"colorScheme\":\"light\"")]
    [InlineData(ColorScheme.Dark, "\"colorScheme\":\"dark\"")]
    public async Task ARequestSaysTheLookAsPgmkReadsIt(ColorScheme colorScheme, string written)
    {
        var page = await DesignPage.PrepareAsync(PageStructure.Read("<p>Hi</p>"), null, TestContext.Current.CancellationToken);

        var json = JsonSerializer.Serialize(page.Request(640, 0, 480, "/tmp/x.png", 1, colorScheme), RenderJson.Options);

        Assert.Contains(written, json, StringComparison.Ordinal);
    }

    // html(0) > head(1), body(2) > div(3) > b(4); body > p(5), drawn over the div. Nodes and elements differ by the text
    // in between, so the map's nodes are found from the tree.
    private static DrawnPage Drawn(params (string Name, float X, float Y, float Width, float Height)[] boxes)
    {
        var tree = PageTree.Make(PageStructure.Read("<html><head></head><body><div><b>x</b> y</div><p>z</p></body></html>"));
        var map = new PageMap(800, 600, [.. boxes.Select(box => new MapBox(NodeNamed(tree, box.Name), box.X, box.Y, box.Width, box.Height))], []);
        return new DrawnPage(tree, map);
    }

    [Fact]
    public void TheElementAtAPointIsTheInnermostOrTheOneDrawnOver()
    {
        var drawn = Drawn(("html", 0, 0, 100, 100), ("body", 0, 0, 100, 100), ("div", 0, 0, 100, 50), ("b", 10, 10, 20, 10), ("p", 0, 40, 100, 20));

        Assert.Equal(4, drawn.ElementAt(15, 15));
        Assert.Equal(3, drawn.ElementAt(80, 20));
        Assert.Equal(5, drawn.ElementAt(80, 45));
        Assert.Equal(2, drawn.ElementAt(80, 80));
        Assert.Null(drawn.ElementAt(500, 500));
    }

    [Fact]
    public void WhatsDrawnOverAnElementWrittenAfterItIsChosen()
    {
        // The div is written before the p but drawn after it, as a positioned box over the page is.
        var drawn = Drawn(("html", 0, 0, 100, 100), ("body", 0, 0, 100, 100), ("p", 0, 40, 100, 20), ("div", 0, 30, 100, 20));

        Assert.Equal(3, drawn.ElementAt(80, 45));
        Assert.Equal(5, drawn.ElementAt(80, 55));
    }

    [Fact]
    public void AnElementOnSeveralLinesIsAroundThemAll()
    {
        var drawn = Drawn(("b", 50, 0, 50, 20), ("b", 0, 20, 30, 20), ("div", 0, 0, 0, 0));

        Assert.Equal(new PageArea(0, 0, 100, 40), drawn.AreaOf(4));
        // An empty box isn't drawn, and neither is an element with none.
        Assert.Null(drawn.AreaOf(3));
        Assert.Null(drawn.AreaOf(1));
        Assert.Null(drawn.ElementAt(0, 0));
    }
}
