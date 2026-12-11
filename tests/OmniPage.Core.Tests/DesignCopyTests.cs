using OmniPage.Core.Design;
using OmniPage.Core.Structure;

namespace OmniPage.Core.Tests;

/// <summary><see cref="DesignCopy"/>: the page as drawn, with every element findable by an id.</summary>
public sealed class DesignCopyTests
{
    private static DesignCopy Copy(string text) => DesignCopy.Make(PageStructure.Read(text));

    [Fact]
    public void ElementsWithoutAnIdAreGivenOne()
    {
        var copy = Copy("<div><p class=a>x</p><br/></div>");

        Assert.Equal("<div id=\"omnipage-element-0\"><p id=\"omnipage-element-1\" class=a>x</p><br id=\"omnipage-element-2\"/></div>", copy.Html);
        Assert.Equal(["omnipage-element-0", "omnipage-element-1", "omnipage-element-2"], copy.Ids);
    }

    [Fact]
    public void AnElementKeepsItsOwnId()
    {
        var copy = Copy("<div ID=\"main\"><p>x</p></div>");

        Assert.Equal("<div ID=\"main\"><p id=\"omnipage-element-1\">x</p></div>", copy.Html);
        Assert.Equal(["main", "omnipage-element-1"], copy.Ids);
    }

    [Fact]
    public void ASharedOrEmptyIdFindsNothing()
    {
        var copy = Copy("<p id=a>1</p><p id=A>2</p><p id=\"\">3</p><p id>4</p>");

        Assert.Equal([null, null, null, null], copy.Ids);
        Assert.Equal(copy.Structure.Text, copy.Html);
    }

    [Fact]
    public void AnIdThePageUsesIsntGivenAgain()
    {
        var copy = Copy("<p>x</p><b id=\"omnipage-element-0\">y</b>");

        Assert.Equal([null, "omnipage-element-0"], copy.Ids);
        Assert.Equal(copy.Structure.Text, copy.Html);
    }

    [Fact]
    public void AnUnfinishedStartTagIsLeftAlone()
    {
        const string text = "<ul><tr>text<b x ";
        var copy = Copy(text);

        Assert.EndsWith("<b x ", copy.Html, StringComparison.Ordinal);
        Assert.Null(copy.Ids[^1]);
    }

    [Fact]
    public void TheCopyIsThePageWithOnlyIdsAdded()
    {
        const string text = "<!-- c --><DIV>Café <i>\"x\"</i>\r\n<table border=1><td>a</td><td>b</td></table><br/></DIV>";
        var copy = Copy(text);

        Assert.Equal(text, System.Text.RegularExpressions.Regex.Replace(copy.Html, " id=\"omnipage-element-\\d+\"", ""));
    }

    [Fact]
    public void AFramesSourceIsRenamedSoItIsntLoaded()
    {
        var copy = Copy("<iframe width=2 SRC=\"https://example.com/v\"></iframe><img src=a.png>");

        Assert.Equal("<iframe id=\"omnipage-element-0\" width=2 data-omnipage-src=\"https://example.com/v\"></iframe><img id=\"omnipage-element-1\" src=a.png>", copy.Html);
    }

    [Fact]
    public void LeftOutEndTagsAreWrittenWhereTheyFall()
    {
        var copy = Copy("<table><tr><td>a<td>b\n</table><ul><li>one<li>two</ul><p>end");
        var html = System.Text.RegularExpressions.Regex.Replace(copy.Html, " id=\"omnipage-element-\\d+\"", "");

        Assert.Equal("<table><tr><td>a</td><td>b</td></tr>\n</table><ul><li>one</li><li>two</li></ul><p>end</p>", html);
    }

    [Fact]
    public void AStartTagThatClosesItselfGetsNoEndTag()
    {
        var html = Copy("<div><span/>x</div>").Html;

        Assert.DoesNotContain("</span>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<div><p>x</p></div>", 2)]
    [InlineData("<p>a<p>b<p>c", 1)]                 // the copy ends each p where HAP does
    [InlineData("<ul><li>a<li>b</ul>", 2)]
    [InlineData("<div/><div/>", 2)]                  // left open, in case HtmlRenderer doesn't close them
    [InlineData("<div><br><img src=a><hr></div>", 1)]
    [InlineData("<b><i>x</b></i>", 2)]
    [InlineData("just words", 0)]
    public void NestingCountsWhatARendererCouldHaveOpen(string text, int nesting) =>
        Assert.Equal(nesting, Copy(text).Nesting);

    [Fact]
    public void DeepNestingIsCountedWithoutRecursion()
    {
        var text = string.Concat(Enumerable.Repeat("<div>", 20_000));

        Assert.Equal(20_000, Copy(text).Nesting);
    }
}
