using Nuvo.Core.Structure;

namespace Nuvo.Core.Tests;

/// <summary><see cref="PageStructure"/>: a page's elements, where each is, and what looks wrong.</summary>
public sealed class PageStructureTests
{
    // The element's whole text, from its start tag to its end.
    private static string Whole(PageStructure structure, PageElement element) => structure.Text[element.Start..element.End];

    private static string StartTag(PageStructure structure, PageElement element) => structure.Text[element.Start..element.StartTagEnd];

    private static PageElement Only(PageStructure structure, string name) => Assert.Single(structure.Elements, element => element.Name == name);

    [Fact]
    public void ElementsComeInOrderWithTheirDepthAndWholeText()
    {
        var structure = PageStructure.Read("<html>\r\n<body>\r\n<h1>Hi</h1>\r\n<p>One <b>two</b></p>\r\n</body>\r\n</html>");

        Assert.Equal(["html", "body", "h1", "p", "b"], structure.Elements.Select(element => element.Name));
        Assert.Equal([0, 1, 2, 2, 3], structure.Elements.Select(element => element.Depth));
        Assert.Equal("<h1>Hi</h1>", Whole(structure, Only(structure, "h1")));
        Assert.Equal("<p>One <b>two</b></p>", Whole(structure, Only(structure, "p")));
        Assert.Equal("<body>\r\n<h1>Hi</h1>\r\n<p>One <b>two</b></p>\r\n</body>", Whole(structure, Only(structure, "body")));
        Assert.All(structure.Elements, element => Assert.True(element.HasEndTag));
    }

    [Fact]
    public void ListItemsWithoutEndTagsEndWhereTheNextBegins()
    {
        var structure = PageStructure.Read("<ul><li>One\n<li><a href=\"t.html\">Two</a>\n</ul>");
        var items = structure.Elements.Where(element => element.Name == "li").ToList();

        Assert.Equal(["<li>One", "<li><a href=\"t.html\">Two</a>"], items.Select(item => Whole(structure, item)));
        Assert.All(items, item => Assert.False(item.HasEndTag));
        Assert.Equal("<ul><li>One\n<li><a href=\"t.html\">Two</a>\n</ul>", Whole(structure, Only(structure, "ul")));
    }

    [Fact]
    public void TableCellsWithoutEndTagsEndWithTheirContent()
    {
        var structure = PageStructure.Read("<table border=1><tr><td>A<td>B</table>\n<p>after");

        Assert.Equal(["<td>A", "<td>B"], structure.Elements.Where(element => element.Name == "td").Select(cell => Whole(structure, cell)));
        Assert.Equal("<tr><td>A<td>B", Whole(structure, Only(structure, "tr")));
        Assert.Equal("<table border=1><tr><td>A<td>B</table>", Whole(structure, Only(structure, "table")));
    }

    [Fact]
    public void MisnestedTagsStayInsideTheirParent()
    {
        var structure = PageStructure.Read("<p>Para <b>bold<i>both</b>italic</i></p>");
        var bold = Only(structure, "b");
        var italic = Only(structure, "i");

        Assert.Equal("<b>bold<i>both</b>", Whole(structure, bold));
        Assert.Equal("<i>both", Whole(structure, italic));
        Assert.True(italic.Start >= bold.Start && italic.End <= bold.End);
    }

    [Fact]
    public void VoidAndSelfClosedElementsAreJustTheirTag()
    {
        var structure = PageStructure.Read("<p>a<br>b<br/>c<img src=\"p.png\" alt=\"Pic\">d</p>");

        Assert.Equal(["<br>", "<br/>"], structure.Elements.Where(element => element.Name == "br").Select(element => Whole(structure, element)));
        Assert.Equal("<img src=\"p.png\" alt=\"Pic\">", Whole(structure, Only(structure, "img")));
    }

    [Fact]
    public void AnElementLeftOpenRunsToTheEndOfThePage()
    {
        var structure = PageStructure.Read("<div><span>unclosed\n\n");

        Assert.Equal("<div><span>unclosed", Whole(structure, Only(structure, "div")));
        Assert.Equal("<span>unclosed", Whole(structure, Only(structure, "span")));
    }

    [Fact]
    public void AStartTagEndsAtItsOwnCloseNotAtOneInAQuotedValue()
    {
        var structure = PageStructure.Read("<a title = \"x > y\" href='a>b'>link</a>");

        Assert.Equal("<a title = \"x > y\" href='a>b'>", StartTag(structure, Only(structure, "a")));
    }

    [Fact]
    public void AttributesAreFoundExactlyAsWritten()
    {
        var structure = PageStructure.Read("<body class=\"a b\" id=x data-q='y' hidden ONCLICK=\"go(&quot;1&quot;)\">");
        var attributes = Only(structure, "body").Attributes;

        Assert.Equal(["class", "id", "data-q", "hidden", "ONCLICK"], attributes.Select(attribute => attribute.Name));
        Assert.Equal(["a b", "x", "y", "", "go(&quot;1&quot;)"], attributes.Select(attribute => attribute.Value));
        Assert.Equal([AttributeQuote.Double, AttributeQuote.None, AttributeQuote.Single, AttributeQuote.NoValue, AttributeQuote.Double],
            attributes.Select(attribute => attribute.Quote));
        Assert.All(attributes, attribute =>
        {
            Assert.Equal(attribute.Name, structure.Text.Substring(attribute.NameStart, attribute.Name.Length));
            Assert.Equal(attribute.Value, structure.Text.Substring(attribute.ValueStart, attribute.ValueLength));
        });
        // An attribute without a value has its place just after its name, where one would go.
        var hidden = attributes[3];
        Assert.Equal(hidden.NameStart + "hidden".Length, hidden.ValueStart);
        Assert.Equal("go(&quot;1&quot;)", Only(structure, "body").Attribute("onclick"));
    }

    [Fact]
    public void AStrayEndTagIsAWarning()
    {
        var structure = PageStructure.Read("<p>x</i></p>");

        var warning = Assert.Single(structure.Warnings);
        Assert.Equal(PageWarningKind.NoStartTag, warning.Kind);
        Assert.Equal("</i>", warning.Source);
        Assert.Equal(4, warning.Offset);
    }

    [Fact]
    public void AnUnclosedTagIsAWarningThatQuotesTheTag()
    {
        var structure = PageStructure.Read("<p>x</p><div class=\"box\">");

        var warning = Assert.Single(structure.Warnings);
        Assert.Equal(PageWarningKind.NotClosed, warning.Kind);
        Assert.Equal("<div class=\"box\">", warning.Source);
    }

    [Fact]
    public void ALongSourceIsCutShort()
    {
        var structure = PageStructure.Read($"<div title=\"{new string('x', 500)}\">");

        var warning = Assert.Single(structure.Warnings);
        Assert.Equal(PageStructure.MaximumSourceLength, warning.Source.Length);
        Assert.EndsWith("…", warning.Source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "p")]
    [InlineData(5, "b")]
    [InlineData(9, "b")]
    [InlineData(13, "b")]
    [InlineData(14, "p")]
    [InlineData(16, "p")]
    public void TheElementAtAPlaceIsTheInnermost(int offset, string name)
    {
        // <p>a <b>xy</b> z</p>: the b runs from 5 to 14, the p from 0 to 20.
        var structure = PageStructure.Read("<p>a <b>xy</b> z</p>");

        var index = structure.ElementAt(offset);

        Assert.NotNull(index);
        Assert.Equal(name, structure.Elements[index.Value].Name);
    }

    [Fact]
    public void JustPastAnElementStillFindsIt()
    {
        var structure = PageStructure.Read("<p>a</p>\n");

        Assert.Equal("p", structure.Elements[structure.ElementAt(8) ?? -1].Name);
        Assert.Null(structure.ElementAt(9));
    }

    [Fact]
    public void WhereOneElementEndsAndTheNextBeginsFindsTheNext()
    {
        var structure = PageStructure.Read("<b>1</b><i>2</i>");

        Assert.Equal("i", structure.Elements[structure.ElementAt(8) ?? -1].Name);
    }

    [Fact]
    public void AnElementReachesPastATagThatNeverCloses()
    {
        // The tr's end would be trimmed back past the space, inside the unfinished tag it holds.
        var structure = PageStructure.Read("<ul><tr>text<b x ");

        AssertSound(structure);
        Assert.Equal(structure.Text.Length, Only(structure, "tr").End);
    }

    [Theory]
    [InlineData(5, 16, "b")]   // b's whole text
    [InlineData(6, 9, "b")]    // inside b
    [InlineData(2, 9, "p")]    // from before b into it
    [InlineData(0, 22, "p")]   // p's whole text
    [InlineData(16, 16, "p")]  // nothing selected, at b's end: p holds the caret
    public void TheElementAroundASelectionIsTheInnermostThatHoldsAllOfIt(int start, int end, string expected)
    {
        var structure = PageStructure.Read("<p>a <b>bold</b> c</p>");

        Assert.Equal(expected, structure.Elements[structure.ElementAround(start, end) ?? -1].Name);
    }

    [Fact]
    public void ASelectionOutsideEveryElementHasNone() =>
        Assert.Null(PageStructure.Read("<b>x</b> words").ElementAround(9, 13));

    [Fact]
    public void ChildrenAreTheElementsDirectlyInside()
    {
        var structure = PageStructure.Read("<div><p>a <b>b</b></p><p>c</p></div><hr>");

        Assert.Equal([0, 4], structure.ChildrenOf(null));
        Assert.Equal([1, 3], structure.ChildrenOf(0));
        Assert.Equal([2], structure.ChildrenOf(1));
        Assert.Empty(structure.ChildrenOf(2));
        Assert.Empty(structure.ChildrenOf(99));
        Assert.Empty(structure.ChildrenOf(-1));
    }

    [Fact]
    public void AnElementsAncestorsComeOutermostFirst()
    {
        var structure = PageStructure.Read("<div><p>a <b>b</b></p><p>c <i>d</i></p></div><hr>");

        Assert.Equal([0, 1, 2], structure.AncestorsOf(2));
        // A sibling's child isn't an ancestor.
        Assert.Equal([0, 3, 4], structure.AncestorsOf(4));
        Assert.Equal([5], structure.AncestorsOf(5));
        Assert.Empty(structure.AncestorsOf(99));
        Assert.Empty(structure.AncestorsOf(-1));
    }

    [Fact]
    public void TextWithoutMarkupHasNoElements()
    {
        Assert.Empty(PageStructure.Read("just words").Elements);
        Assert.Empty(PageStructure.Read("").Elements);
        Assert.Null(PageStructure.Read("just words").ElementAt(3));
    }

    [Fact]
    public void DeepNestingDoesntOverflowTheStack()
    {
        const int depth = 10_000;
        var structure = PageStructure.Read(string.Concat(Enumerable.Repeat("<div>", depth)) + "x");

        Assert.Equal(depth, structure.Elements.Count);
        Assert.Equal(depth - 1, structure.Elements[^1].Depth);
    }

    [Theory]
    [InlineData("<")]
    [InlineData("</")]
    [InlineData("<<<>>>")]
    [InlineData("<a href=\"")]
    [InlineData("<!--")]
    [InlineData("<!")]
    [InlineData("<?xml")]
    [InlineData("</>")]
    [InlineData("<a b=c=d e='>")]
    [InlineData("￿\0<x>")]
    [InlineData("<script>if (a < b) { x = '</div>' }</script><p>after")]
    [InlineData("<table><td><table><td></table></td></table>")]
    public void AnyMarkupIsReadWithoutThrowing(string text)
    {
        var structure = PageStructure.Read(text);

        AssertSound(structure);
    }

    [Fact]
    public void RandomMarkupIsAlwaysReadSoundly()
    {
        // Pieces of real and broken markup, shuffled together with a fixed seed so a failure can be repeated.
        string[] pieces =
        [
            "<div>", "</div>", "<p>", "</p>", "<li>", "<ul>", "</ul>", "<td>", "<tr>", "<table>", "</table>", "<br>", "<br/>",
            "<img src=x>", "<a href=\"y\">", "</a>", "<b>", "</b>", "<i>", "</i>", "text", " ", "\n", "\r\n", "<!-- c -->",
            "<!--", "-->", "<", ">", "\"", "'", "=", "<span class='q'>", "</span>", "<script>", "</script>", "&amp;", "<?x?>",
        ];
        Random random = new(1234);
        for (var round = 0; round < 2000; round++)
        {
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 40)).Select(_ => pieces[random.Next(pieces.Length)]));

            AssertSound(PageStructure.Read(text));
        }
    }

    // Every place is inside the text, every element starts with '<', and each lies within the one it's in.
    private static void AssertSound(PageStructure structure)
    {
        var length = structure.Text.Length;
        Stack<PageElement> open = new();
        foreach (var element in structure.Elements)
        {
            Assert.InRange(element.Start, 0, length - 1);
            Assert.Equal('<', structure.Text[element.Start]);
            Assert.InRange(element.StartTagEnd, element.Start + 1, length);
            Assert.InRange(element.End, element.StartTagEnd, length);
            while (open.TryPeek(out var parent) && parent.Depth >= element.Depth)
                open.Pop();
            if (open.TryPeek(out var container))
                Assert.True(element.Start >= container.Start && element.End <= container.End,
                    $"<{element.Name}> at {element.Start}–{element.End} isn't inside <{container.Name}> at {container.Start}–{container.End} in: {structure.Text}");
            open.Push(element);
            foreach (var attribute in element.Attributes)
            {
                Assert.InRange(attribute.NameStart, element.Start, element.StartTagEnd);
                Assert.InRange(attribute.ValueStart + attribute.ValueLength, attribute.ValueStart, element.StartTagEnd);
            }
        }

        Assert.All(structure.Warnings, warning => Assert.InRange(warning.Offset, 0, length));
        for (var offset = 0; offset <= length; offset++)
        {
            if (structure.ElementAt(offset) is { } index)
                Assert.InRange(index, 0, structure.Elements.Count - 1);
        }
    }
}
