using OmniPage.Core.Editing;
using OmniPage.Core.Structure;

namespace OmniPage.Core.Tests;

/// <summary><see cref="AttributeEdits"/>: attribute changes that touch only the characters they have to.</summary>
public sealed class AttributeEditsTests
{
    private static PageElement First(string text, string name) =>
        PageStructure.Read(text).Elements.First(element => element.Name == name);

    private static PageAttribute AttributeOf(PageElement element, string name) =>
        element.Attributes.FirstOrDefault(attribute => string.Equals(attribute.Name, name, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException($"No {name} on <{element.Name}>.");

    // The page after setting an attribute, checked by reading it again.
    private static string Set(string text, string element, string attribute, string value)
    {
        var found = First(text, element);
        var edited = AttributeEdits.SetValue(text, found, AttributeOf(found, attribute), value).ApplyTo(text);
        Assert.Equal(value, AttributeOf(First(edited, element), attribute).Value);
        return edited;
    }

    [Theory]
    [InlineData("<a href=\"old.html\">x</a>", "<a href=\"new.html\">x</a>")]
    [InlineData("<a href='old.html'>x</a>", "<a href='new.html'>x</a>")]
    [InlineData("<a href=old.html>x</a>", "<a href=new.html>x</a>")]
    [InlineData("<a  HREF = \"old.html\"  >x</a>", "<a  HREF = \"new.html\"  >x</a>")]
    public void SettingAValueKeepsItsQuotesAndSpacing(string text, string expected) =>
        Assert.Equal(expected, Set(text, "a", "href", "new.html"));

    [Fact]
    public void SettingAValueLeavesTheRestOfThePageAlone()
    {
        const string text = "<!-- keep -->\n<P   class=x>one <a title='t' href=\"a.html\"\tid=i>two</a></P>\n";

        Assert.Equal("<!-- keep -->\n<P   class=x>one <a title='t' href=\"b.html\"\tid=i>two</a></P>\n", Set(text, "a", "href", "b.html"));
    }

    [Fact]
    public void SettingTheSameValueChangesNothing()
    {
        const string text = "<a href=\"same\">x</a>";
        var element = First(text, "a");

        Assert.True(AttributeEdits.SetValue(text, element, AttributeOf(element, "href"), "same").IsEmpty);
    }

    [Theory]
    [InlineData("<p title=\"x\">", "say \"hi\"", "<p title='say \"hi\"'>")]
    [InlineData("<p title='x'>", "it's", "<p title=\"it's\">")]
    [InlineData("<p title=\"x\">", "it's \"hi\"", "<p title=\"it's &quot;hi&quot;\">")]
    [InlineData("<p title='x'>", "it's \"hi\"", "<p title='it&#39;s \"hi\"'>")]
    public void AQuoteInTheValueSwitchesQuotesOrBecomesAReference(string text, string value, string expected) =>
        Assert.Equal(expected, AttributeEdits.SetValue(text, First(text, "p"), AttributeOf(First(text, "p"), "title"), value).ApplyTo(text));

    [Theory]
    [InlineData("two words", "<p class=\"two words\">")]
    [InlineData("", "<p class=\"\">")]
    [InlineData("a=b", "<p class=\"a=b\">")]
    public void AnUnquotedValueGainsQuotesWhenItNeedsThem(string value, string expected) =>
        Assert.Equal(expected, Set("<p class=old>", "p", "class", value));

    [Fact]
    public void AnAttributeWithoutAValueGainsOne() =>
        Assert.Equal("<input disabled=\"yes\" id=a>", Set("<input disabled id=a>", "input", "disabled", "yes"));

    [Fact]
    public void AnAttributeWithoutAValueStaysSoWhenSetToNothing()
    {
        const string text = "<input disabled>";
        var element = First(text, "input");

        Assert.True(AttributeEdits.SetValue(text, element, AttributeOf(element, "disabled"), "").IsEmpty);
    }

    [Theory]
    [InlineData("<p>x</p>", "<p title=\"Hi\">x</p>")]
    [InlineData("<p id=a>x</p>", "<p id=a title=\"Hi\">x</p>")]
    [InlineData("<p class='a b' >x</p>", "<p class='a b' title=\"Hi\" >x</p>")]
    [InlineData("<br/>", "<br title=\"Hi\"/>")]
    [InlineData("<img src=a.png />", "<img src=a.png title=\"Hi\" />")]
    [InlineData("<input checked>", "<input checked title=\"Hi\">")]
    public void AddingPutsTheAttributeAfterTheLastOne(string text, string expected)
    {
        var element = PageStructure.Read(text).Elements[0];
        var edited = AttributeEdits.Add(text, element, "title", "Hi").ApplyTo(text);

        Assert.Equal(expected, edited);
        Assert.Equal("Hi", AttributeOf(PageStructure.Read(edited).Elements[0], "title").Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("a=b")]
    [InlineData("a\"b")]
    [InlineData("a/b")]
    [InlineData("a>")]
    public void AddingRefusesWhatCantBeAName(string name)
    {
        var problem = Assert.Throws<AttributeEditException>(() => AttributeEdits.Add("<p>", First("<p>", "p"), name, "x"));

        Assert.Equal(AttributeEditProblem.InvalidName, problem.Problem);
    }

    [Fact]
    public void AddingRefusesANameTheElementHasInAnyCase()
    {
        const string text = "<p ID=a>";
        var problem = Assert.Throws<AttributeEditException>(() => AttributeEdits.Add(text, First(text, "p"), "id", "b"));

        Assert.Equal(AttributeEditProblem.AlreadyThere, problem.Problem);
    }

    [Fact]
    public void AddingRefusesATagThatNeverCloses()
    {
        // HAP doesn't report such an element today; the guard keeps an edit from swallowing what follows if it does.
        const string text = "<p class=a";
        var element = new PageElement("p", 0, 0, text.Length, text.Length, false, [new PageAttribute("class", "a", 3, 9, 1, AttributeQuote.None)]);

        var problem = Assert.Throws<AttributeEditException>(() => AttributeEdits.Add(text, element, "id", "b"));

        Assert.Equal(AttributeEditProblem.TagNotFound, problem.Problem);
    }

    [Fact]
    public void AnEditRefusesTextThatNoLongerMatchesTheStructure()
    {
        var element = First("<p id=a>", "p");

        var problem = Assert.Throws<AttributeEditException>(() => AttributeEdits.Remove("<div id=a>", element, AttributeOf(element, "id")));

        Assert.Equal(AttributeEditProblem.TagNotFound, problem.Problem);
    }

    [Theory]
    [InlineData("<p id=a class=\"b\">", "class", "<p id=a>")]
    [InlineData("<p id=a class=\"b\">", "id", "<p class=\"b\">")]
    [InlineData("<p\n  id='a'\n  class=b>", "id", "<p\n  class=b>")]
    [InlineData("<input disabled id=a>", "disabled", "<input id=a>")]
    // An unquoted value takes the slash after it, as HTML reads it.
    [InlineData("<p title=x/>", "title", "<p>")]
    [InlineData("<p title=\"x\"/>", "title", "<p/>")]
    public void RemovingTakesTheSpaceBeforeIt(string text, string attribute, string expected)
    {
        var element = PageStructure.Read(text).Elements[0];

        Assert.Equal(expected, AttributeEdits.Remove(text, element, AttributeOf(element, attribute)).ApplyTo(text));
    }

    [Theory]
    [InlineData("id", true)]
    [InlineData("data-x", true)]
    [InlineData("aria-label", true)]
    [InlineData("@click", true)]
    [InlineData(":class", true)]
    [InlineData("", false)]
    [InlineData("a b", false)]
    [InlineData("a\tb", false)]
    [InlineData("a'", false)]
    [InlineData("a\u0001", false)]
    public void NamesAreWhatHtmlAllows(string name, bool valid) =>
        Assert.Equal(valid, AttributeEdits.IsValidName(name));

    [Fact]
    public void AnEditOutsideTheTextIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextEdit(3, 2, "x").ApplyTo("abcd"));
}
