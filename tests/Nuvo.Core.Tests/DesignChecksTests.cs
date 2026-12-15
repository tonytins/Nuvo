using System.Text.Json;
using Nuvo.Core.Rendering;
using Nuvo.Core.Structure;
using Nuvo.Core.Styles;

namespace Nuvo.Core.Tests;

/// <summary>
/// <see cref="DesignChecks"/>: low contrast and small text, from the looks in pgmk's map, and the map's looks as Nuvo
/// reads them.
/// </summary>
public sealed class DesignChecksTests
{
    private const string Page = "<p>One</p>\n<p>Two <small>three</small></p>";

    // The page drawn with each run's look given, by its text.
    private static DrawnPage Drawn(params (string Text, string? Color, string? Backdrop, float Size, bool Bold)[] looks)
    {
        var tree = PageTree.Make(PageStructure.Read(Page));
        List<MapLook> found = [];
        foreach (var (text, color, backdrop, size, bold) in looks)
        {
            var node = tree.Nodes.Select((each, index) => (each, index)).First(pair => pair.each.Text == text).index;
            found.Add(new MapLook(node, color, backdrop, size, bold));
        }

        return new DrawnPage(tree, new PageMap(800, 100, [], [], found));
    }

    [Fact]
    public void ContrastIsWcagsRatio()
    {
        Assert.Equal(21, DesignChecks.Contrast((0, 0, 0), (255, 255, 255)), 2);
        Assert.Equal(1, DesignChecks.Contrast((119, 119, 119), (119, 119, 119)), 2);
        // #777 on white, the classic near miss.
        Assert.Equal(4.48, DesignChecks.Contrast((119, 119, 119), (255, 255, 255)), 2);
    }

    [Fact]
    public void ReadableTextHasNoWarning()
    {
        Assert.Empty(DesignChecks.Find(Drawn(("One", "#000000", "#ffffff", 16, false), ("Two ", "#595959", "#ffffff", 16, false))));
    }

    [Fact]
    public void LowContrastIsWarnedAtItsElement()
    {
        var warning = Assert.Single(DesignChecks.Find(Drawn(("Two ", "#777777", "#ffffff", 16, false))));

        Assert.Equal(PageWarningKind.LowContrast, warning.Kind);
        Assert.Equal(Page.IndexOf("<p>Two", StringComparison.Ordinal), warning.Offset);
        Assert.Equal("<p>", warning.Source);
        Assert.Equal(4.48, warning.Amount ?? 0, 2);
    }

    [Theory]
    [InlineData(24, false)]
    [InlineData(19, true)]
    public void LargeTextNeedsLess(float size, bool bold)
    {
        // About 3.5: too little for text, enough for large text.
        Assert.Empty(DesignChecks.Find(Drawn(("One", "#888888", "#ffffff", size, bold))));
        Assert.Single(DesignChecks.Find(Drawn(("One", "#888888", "#ffffff", 18, false))));
    }

    [Fact]
    public void TextOverAnImageIsntCheckedForContrast()
    {
        Assert.Empty(DesignChecks.Find(Drawn(("One", "#ffffff", null, 16, false))));
    }

    [Fact]
    public void SmallTextIsWarnedWithItsSize()
    {
        var warning = Assert.Single(DesignChecks.Find(Drawn(("three", "#000000", "#ffffff", 10, false))));

        Assert.Equal(PageWarningKind.SmallText, warning.Kind);
        Assert.Equal("<small>", warning.Source);
        Assert.Equal(10, warning.Amount);
        Assert.Empty(DesignChecks.Find(Drawn(("three", "#000000", "#ffffff", DesignChecks.SmallestSize, false))));
    }

    [Fact]
    public void AnElementIsWarnedOnceWithItsWorst()
    {
        // The same run over two backgrounds, as across a stripe.
        var warning = Assert.Single(DesignChecks.Find(Drawn(("One", "#777777", "#ffffff", 16, false), ("One", "#777777", "#eeeeee", 16, false))));

        Assert.Equal(DesignChecks.Contrast((119, 119, 119), (238, 238, 238)), warning.Amount ?? 0, 3);
    }

    [Fact]
    public void WarningsComeInTheOrderTheElementsAreWritten()
    {
        var found = DesignChecks.Find(Drawn(("three", "#cccccc", "#ffffff", 10, false), ("One", "#cccccc", "#ffffff", 16, false)));

        Assert.Equal(["<p>", "<small>", "<small>"], found.Select(warning => warning.Source));
        Assert.Equal([PageWarningKind.LowContrast, PageWarningKind.LowContrast, PageWarningKind.SmallText], found.Select(warning => warning.Kind));
    }

    [Fact]
    public void WhatTheMapCantMeanIsPassedOver()
    {
        var tree = PageTree.Make(PageStructure.Read(Page));
        var element = tree.Nodes.Select((each, index) => (each, index)).First(pair => pair.each.Name == "p").index;
        var run = tree.Nodes.Select((each, index) => (each, index)).First(pair => pair.each.Text == "One").index;
        DrawnPage drawn = new(tree, new PageMap(800, 100, [], [],
        [
            new MapLook(-1, "#ffffff", "#ffffff", 16, false),
            new MapLook(999, "#ffffff", "#ffffff", 16, false),
            new MapLook(element, "#ffffff", "#ffffff", 16, false),
            new MapLook(run, "white", "#ffffff", 16, false),
            new MapLook(run, "#ffffff", "#fffff", 16, false),
            new MapLook(run, "#000000", "#ffffff", float.NaN, false),
            new MapLook(run, "#000000", "#ffffff", -4, false),
        ]));

        Assert.Empty(DesignChecks.Find(drawn));
    }

    [Fact]
    public void AMapFromAnOlderPgmkHasNoLooksAndNoWarnings()
    {
        var reply = RenderReply.Parse("""{"map":{"width":800,"height":20,"boxes":[],"pieces":[]}}""");
        var map = reply.Map ?? throw new InvalidOperationException("No map.");

        Assert.Null(map.Looks);
        Assert.Empty(DesignChecks.Find(new DrawnPage(PageTree.Make(PageStructure.Read(Page)), map)));
    }

    [Fact]
    public async Task ARequestAsksForLooksOnlyWhenTold()
    {
        var page = await DesignPage.PrepareAsync(PageStructure.Read(Page), null, TestContext.Current.CancellationToken);

        var asking = JsonSerializer.Serialize(page.Request(800, 0, 600, "/tmp/x.png", 1, ColorScheme.Light, looks: true), RenderJson.Options);
        var plain = JsonSerializer.Serialize(page.Request(800, 0, 600, "/tmp/x.png", 2, ColorScheme.Light), RenderJson.Options);

        Assert.Contains("\"looks\":true", asking, StringComparison.Ordinal);
        Assert.DoesNotContain("looks", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMapsLooksAreRead()
    {
        var reply = RenderReply.Parse("""{"map":{"width":800,"height":20,"boxes":[],"pieces":[],"looks":[{"node":1,"color":"#333333","backdrop":"#ffffff","size":11.5,"bold":true}],"later":1}}""");

        var look = Assert.Single(reply.Map?.Looks ?? []);
        Assert.Equal(new MapLook(1, "#333333", "#ffffff", 11.5f, true), look);
    }
}
