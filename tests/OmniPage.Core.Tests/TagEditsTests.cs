using OmniPage.Core.Editing;
using OmniPage.Core.Structure;

namespace OmniPage.Core.Tests;

/// <summary><see cref="TagEdits"/>: renaming an element changes only the names in its tags.</summary>
public sealed class TagEditsTests
{
    private static PageElement First(string text, string name) =>
        PageStructure.Read(text).Elements.First(element => element.Name == name);

    private static string Rename(string text, string element, string name) =>
        TagEdits.Rename(text, First(text, element), name).ApplyTo(text);

    private static TagEditProblem Refusal(string text, PageElement element, string name) =>
        Assert.Throws<TagEditException>(() => TagEdits.Rename(text, element, name)).Problem;

    [Theory]
    [InlineData("<p>Hello</p>", "h2", "<h2>Hello</h2>")]
    [InlineData("<h1 class=\"x\"  id=top>Hi</h1 >", "p", "<p class=\"x\"  id=top>Hi</p >")]
    [InlineData("<P ALIGN=center>Old</P>", "h3", "<H3 ALIGN=center>Old</H3>")]
    [InlineData("<pre>\n  a  b\n</pre>", "p", "<p>\n  a  b\n</p>")]
    public void ItChangesOnlyTheNames(string text, string name, string expected)
    {
        var element = text.TrimStart('<').Split(' ', '>')[0].ToLowerInvariant();

        Assert.Equal(expected, Rename(text, element, name));
    }

    [Fact]
    public void TheRestOfThePageStaysAsWritten()
    {
        const string text = "<!-- keep -->\n<div>\n  <p>one <b>two</b></p>\n  <p>three</p>\n</div>\n";

        Assert.Equal("<!-- keep -->\n<div>\n  <h1>one <b>two</b></h1>\n  <p>three</p>\n</div>\n", Rename(text, "p", "h1"));
    }

    [Fact]
    public void ItRenamesItsOwnEndTagNotOneInside()
    {
        const string text = "<div><div>in</div>out</div>";
        var outer = PageStructure.Read(text).Elements[0];

        Assert.Equal("<section><div>in</div>out</section>", TagEdits.Rename(text, outer, "section").ApplyTo(text));
    }

    [Fact]
    public void ItIsOneEditFromTheStartTagsNameToTheEndTags()
    {
        const string text = "x<p>Hello</p>y";

        var edit = TagEdits.Rename(text, First(text, "p"), "h2");

        // "p>Hello</p" becomes "h2>Hello</h2".
        Assert.Equal(new TextEdit(2, 10, "h2>Hello</h2"), edit);
    }

    [Fact]
    public void TheSameNameChangesNothing()
    {
        const string text = "<h2>Hi</h2>";

        Assert.True(TagEdits.Rename(text, First(text, "h2"), "h2").IsEmpty);
        Assert.True(TagEdits.Rename(text, First(text, "h2"), "H2").IsEmpty);
    }

    [Fact]
    public void AnElementWhoseEndTagIsLeftOutIsRefused()
    {
        // The first p ends where the second begins, by HTML's rules for p; as an h1 it wouldn't.
        const string text = "<p>one<p>two</p>";
        var first = PageStructure.Read(text).Elements[0];
        Assert.False(first.HasEndTag);

        Assert.Equal(TagEditProblem.NoEndTag, Refusal(text, first, "h1"));
    }

    [Fact]
    public void AnElementReadFromOtherTextIsRefused()
    {
        var element = First("<p>Hello</p>", "p");

        Assert.Equal(TagEditProblem.TagNotFound, Refusal("<div>Hello</div>", element, "h1"));
        Assert.Equal(TagEditProblem.TagNotFound, Refusal("", element, "h1"));
    }

    [Fact]
    public void AnEndTagThatIsntThereAnyMoreIsRefused()
    {
        var element = First("<p>Hello</p>", "p");

        // The start tag is where it was, but the end tag isn't.
        Assert.Equal(TagEditProblem.NoEndTag, Refusal("<p>Hello</b>", element, "h1"));
        Assert.Equal(TagEditProblem.NoEndTag, Refusal("<p>Hello", element, "h1"));
        Assert.Equal(TagEditProblem.NoEndTag, Refusal("<p>Hello</p x>", element, "h1"));
    }

    [Fact]
    public void AnEndTagWithMoreThanSpacesAfterItsNameIsRefused()
    {
        // Read with a space before the end tag's ">", then the space became a letter: same length, other tag.
        var element = First("<p>Hello</p >", "p");

        Assert.Equal(TagEditProblem.NoEndTag, Refusal("<p>Hello</px>", element, "h1"));
    }

    [Fact]
    public void AnElementTheStructureSaysHasNoEndTagIsRefusedWhateverTheTextSays()
    {
        const string text = "<p>Hello</p>";
        var element = First(text, "p") with { HasEndTag = false };

        Assert.Equal(TagEditProblem.NoEndTag, Refusal(text, element, "h1"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1h")]
    [InlineData("h 1")]
    [InlineData("h1>")]
    [InlineData("<h1")]
    [InlineData("é")]
    public void ANameThatIsntATagsIsRefused(string name)
    {
        const string text = "<p>Hello</p>";

        Assert.Equal(TagEditProblem.InvalidName, Refusal(text, First(text, "p"), name));
    }
}
