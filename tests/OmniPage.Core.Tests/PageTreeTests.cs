using OmniPage.Core.Rendering;
using OmniPage.Core.Structure;

namespace OmniPage.Core.Tests;

/// <summary>
/// <see cref="PageTree"/> and <see cref="DrawnText"/>: a page as omnipage-render reads it, and the way back from what's
/// drawn to the page's text.
/// </summary>
public sealed class PageTreeTests
{
    private static PageTree Tree(string text) => PageTree.Make(PageStructure.Read(text));

    // Each node as name or "text", with its parent's place, for comparing whole trees.
    private static string[] Shape(PageTree tree) =>
        [.. tree.Nodes.Select(node => $"{node.Name ?? $"'{node.Text}'"}<{node.Parent?.ToString() ?? "-"}")];

    [Fact]
    public void TheStructureHasTheRunsOfTextBetweenTags()
    {
        const string text = "<p>One <b>two</b> three<!-- no --></p>";
        var structure = PageStructure.Read(text);

        Assert.Equal(["One ", "two", " three"], structure.Texts.Select(run => text[run.Start..run.End]));
        Assert.Equal([0, 1, 0], structure.Texts.Select(run => run.Parent));
    }

    [Fact]
    public void AStrayEndTagIsntText()
    {
        const string text = "<p>a</i>b</p>";
        var structure = PageStructure.Read(text);

        Assert.Equal(["a", "b"], structure.Texts.Select(run => text[run.Start..run.End]));
    }

    [Fact]
    public void NodesComeInTheOrderTheyreWrittenWithTheirParents()
    {
        var tree = Tree("<html><body><p>One <b>two</b> three</p>\n<td>a<td>b</body></html>");

        Assert.Equal(
            ["html<-", "body<0", "p<1", "'One '<2", "b<2", "'two'<4", "' three'<2", "'\n'<1", "td<1", "'a'<8", "td<1", "'b'<10"],
            Shape(tree));
    }

    [Fact]
    public void EachNodeLeadsBackToThePage()
    {
        var tree = Tree("<p>Hi <b>there</b></p>");

        Assert.Equal(0, tree.ElementOf(0));
        Assert.Equal(1, tree.ElementOf(2));
        Assert.Null(tree.ElementOf(1));
        Assert.Equal("there", tree.TextOf(3)?.Text);
        Assert.Null(tree.TextOf(0));
        Assert.Null(tree.TextOf(99));
        Assert.Null(tree.ElementOf(-1));
    }

    [Fact]
    public void ElementsCarryTheirAttributesWithReferencesWorkedOut()
    {
        var tree = Tree("<p CLASS=\"a &amp; b\" class=second id='x' hidden title=\"&#9731;&bogus;\">t</p><br>");

        var attributes = Assert.IsType<IReadOnlyDictionary<string, string>>(tree.Nodes[0].Attributes, exactMatch: false);
        Assert.Equal("a & b", attributes["class"]);
        Assert.Equal("x", attributes["id"]);
        Assert.Equal("", attributes["hidden"]);
        Assert.Equal("☃&bogus;", attributes["title"]);
        Assert.Null(tree.Nodes[1].Attributes);
        Assert.Null(tree.Nodes[2].Attributes);
    }

    [Fact]
    public void TextOutsideEveryElementHasNoParent()
    {
        var tree = Tree("Loose <b>bold</b>");

        Assert.Equal(["'Loose '<-", "b<-", "'bold'<1"], Shape(tree));
    }

    [Fact]
    public void ReferencesAreWorkedOutAndLeadBackToWhereTheyreWritten()
    {
        const string page = "<p>Caf&eacute; &amp; &#233;&#xE9;!</p>";
        var text = Assert.IsType<DrawnText>(Tree(page).TextOf(1));

        Assert.Equal("Café & éé!", text.Text);
        Assert.Equal(page.IndexOf("&eacute;"), text.SourceOf(3));
        Assert.Equal(page.IndexOf("&eacute;") + 8, text.SourceOf(4));
        Assert.Equal(page.IndexOf("&#xE9;"), text.SourceOf(8));
        Assert.Equal(page.IndexOf('!'), text.SourceOf(9));
        Assert.Equal(page.IndexOf("</p>"), text.SourceOf(10));
    }

    [Theory]
    [InlineData("&nosuch;")]
    [InlineData("&amp")]
    [InlineData("& ;")]
    [InlineData("&#;")]
    [InlineData("&#xZZ;")]
    [InlineData("&#99999999999;")]
    [InlineData("&")]
    public void WhatIsntAReferenceStaysAsWritten(string written)
    {
        var text = Assert.IsType<DrawnText>(Tree($"<p>{written}</p>").TextOf(1));

        Assert.Equal(written, text.Text);
        Assert.Equal(3 + written.Length, text.SourceOf(written.Length));
    }

    [Theory]
    [InlineData("&#0;")]
    [InlineData("&#xD800;")]
    [InlineData("&#x110000;")]
    public void ANumberThatIsntACharacterIsTheReplacementCharacter(string written)
    {
        Assert.Equal("�", Tree($"<p>{written}</p>").TextOf(1)?.Text);
    }

    [Fact]
    public void ACharacterBeyondTheBasicPlaneIsTwoHalvesFromOnePlace()
    {
        var text = Assert.IsType<DrawnText>(Tree("<p>&#x1F600;x</p>").TextOf(1));

        Assert.Equal("😀x", text.Text);
        Assert.Equal(3, text.SourceOf(0));
        Assert.Equal(3, text.SourceOf(1));
        Assert.Equal(12, text.SourceOf(2));
    }

    [Fact]
    public void ScriptsAndStylesAreTakenAsWritten()
    {
        var tree = Tree("<style>a::after { content: '&amp;' }</style><script>x = '&lt;'</script>");

        Assert.Equal("a::after { content: '&amp;' }", tree.TextOf(1)?.Text);
        Assert.Equal("x = '&lt;'", tree.TextOf(3)?.Text);
    }

    [Fact]
    public void AnIndexOutsideTheRunIsHeldToIt()
    {
        var text = Assert.IsType<DrawnText>(Tree("<p>ab</p>").TextOf(1));

        Assert.Equal(3, text.SourceOf(-5));
        Assert.Equal(5, text.SourceOf(50));
    }

    [Fact]
    public void BrokenMarkupMakesATreeWhoseParentsComeFirst()
    {
        var tree = Tree("<div><p>a<span>b</div></p>c<td>\0\u0001<<>>&#;</b></i><table><tr><td>x");

        Assert.All(tree.Nodes.Select((node, index) => (node, index)), item =>
        {
            Assert.True(item.node.Parent is null || item.node.Parent < item.index);
            Assert.True((item.node.Name is null) != (item.node.Text is null));
            Assert.True(item.node.Parent is not { } parent || tree.Nodes[parent].Name is not null);
        });
    }

    [Fact]
    public void APageNestedThousandsDeepMakesATree()
    {
        var tree = Tree(string.Concat(Enumerable.Repeat("<div>", 20_000)) + "deep");

        Assert.Equal(20_001, tree.Nodes.Count);
        Assert.Equal(19_999, tree.Nodes[^1].Parent);
    }
}
