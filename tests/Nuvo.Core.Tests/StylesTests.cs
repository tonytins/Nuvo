using Nuvo.Core.Structure;
using Nuvo.Core.Styles;

namespace Nuvo.Core.Tests;

/// <summary><see cref="CssRules"/>, <see cref="CssSelector"/>, and <see cref="PageStyles"/>: the Styles group's rules.</summary>
public sealed class StylesTests
{
    private static string[] Selectors(string css, ColorScheme colorScheme = ColorScheme.Light) =>
        [.. CssRules.Read(css, colorScheme).Select(rule => rule.SelectorText)];

    [Fact]
    public void RulesAreReadInOrderWithTheirDeclarationsAsWritten()
    {
        var rules = CssRules.Read("p { margin: 0 auto; color: red !important } /* x { } */ h1, h2 { font: bold 2em serif }", ColorScheme.Light);

        Assert.Equal(["p", "h1, h2"], rules.Select(rule => rule.SelectorText));
        Assert.Equal(
            [new CssDeclaration("margin", "0 auto", false), new CssDeclaration("color", "red", true)],
            rules[0].Declarations);
        Assert.Equal("bold 2em serif", rules[1].Declarations[0].Value);
    }

    [Fact]
    public void AListWithASelectorThatCantBeMatchedIsDroppedWhole() =>
        Assert.Equal(["p"], Selectors("a:hover, b { color: red } p { color: blue } a[href] { color: green } li + li { margin: 0 }"));

    [Fact]
    public void MediaForScreensApplyAndOthersAreSkipped() =>
        Assert.Equal(
            ["a", "b", "c"],
            Selectors("@media screen and (min-width: 9px) { a { x: 1 } } @media print { p { x: 1 } } @media (max-width: 1px) { b { x: 1 } } @import 'x.css'; @font-face { font-family: x } c { x: 1 }"));

    // The same queries as pgmk's StyleTests, with the same answers.
    [Theory]
    [InlineData("(prefers-color-scheme: light)", true, false)]
    [InlineData("(prefers-color-scheme:dark)", false, true)]
    [InlineData("screen and (PREFERS-COLOR-SCHEME: Dark)", false, true)]
    [InlineData("screen\n  and\t( prefers-color-scheme : dark )", false, true)]
    [InlineData("(min-width: 1px) and (prefers-color-scheme: dark)", false, true)]
    [InlineData("print and (prefers-color-scheme: light)", false, false)]
    [InlineData("print, (prefers-color-scheme: dark)", false, true)]
    [InlineData("(prefers-color-scheme: light), (prefers-color-scheme: dark)", true, true)]
    [InlineData("(prefers-color-scheme)", true, true)]
    [InlineData("(prefers-color-scheme) and (min-width: 1px)", true, true)]
    [InlineData("(prefers-color-scheme: no-preference)", false, false)]
    [InlineData("(prefers-color-scheme: dark) or (min-width: 1px)", true, true)]
    [InlineData("(min-width: 1px)", true, true)]
    public void MediaForOneLookAppliesOnlyInIt(string query, bool light, bool dark)
    {
        Assert.Equal((light, dark), (CssRules.IsForScreens(query, ColorScheme.Light), CssRules.IsForScreens(query, ColorScheme.Dark)));
        var css = $"@media {query} {{ a {{ x: 1 }} }} p {{ x: 1 }}";
        Assert.Equal(light ? ["a", "p"] : ["p"], Selectors(css, ColorScheme.Light));
        Assert.Equal(dark ? ["a", "p"] : ["p"], Selectors(css, ColorScheme.Dark));
    }

    [Fact]
    public async Task AStylesheetForTheOtherLookIsLeftOut()
    {
        var structure = PageStructure.Read("""
            <style media="(prefers-color-scheme: dark)">p { color: white }</style>
            <style>p { color: black } @media (prefers-color-scheme: dark) { p { margin: 0 } }</style>
            <p>Hi</p>
            """);
        var p = structure.Elements.Select((element, index) => (element, index)).First(pair => pair.element.Name == "p").index;

        async Task<IEnumerable<string>> Properties(ColorScheme colorScheme) =>
            (await PageStyles.ReadAsync(structure, null, colorScheme, TestContext.Current.CancellationToken))
                .For(p).Select(rule => rule.Declarations[0].ToString());

        Assert.Equal([new CssDeclaration("color", "black", false).ToString()], await Properties(ColorScheme.Light));
        Assert.Equal(
            [new CssDeclaration("margin", "0", false).ToString(), new CssDeclaration("color", "black", false).ToString(),
             new CssDeclaration("color", "white", false).ToString()],
            await Properties(ColorScheme.Dark));
    }

    [Fact]
    public void BrokenCssReadsWhatItCan() =>
        Assert.Equal(["p"], Selectors("} p { color: red } h1 { color: "));

    [Theory]
    [InlineData("p", 0x000001)]
    [InlineData("#menu_wrapper", 0x010000)]
    [InlineData("#core_menu li a", 0x010002)]
    [InlineData("ul.nav > li", 0x000102)]
    [InlineData("a:link", 0x000101)]
    [InlineData("*", 0)]
    public void SpecificityCountsIdsClassesAndTypes(string selector, int specificity) =>
        Assert.Equal(specificity, CssSelector.Read(selector)?.Specificity);

    [Theory]
    [InlineData("div p")]
    [InlineData("div > p")]
    [InlineData("#Main P")]
    [InlineData(".NOTE")]
    [InlineData("body * p")]
    public void SelectorsMatchAnElementByWhatItsIn(string text)
    {
        var selector = CssSelector.Read(text) ?? throw new InvalidOperationException(text);
        ElementFacts body = new("body", null, new HashSet<string>(), false);
        ElementFacts div = new("div", "main", new HashSet<string>(), false);
        ElementFacts p = new("p", null, new HashSet<string> { "note" }, false);

        Assert.True(selector.Matches([body, div, p]));
    }

    [Fact]
    public void AChildCombinatorWantsTheParent()
    {
        var selector = CssSelector.Read("body > p") ?? throw new InvalidOperationException();
        ElementFacts body = new("body", null, new HashSet<string>(), false);
        ElementFacts div = new("div", null, new HashSet<string>(), false);
        ElementFacts p = new("p", null, new HashSet<string>(), false);

        Assert.False(selector.Matches([body, div, p]));
        Assert.True(selector.Matches([body, p]));
    }

    [Fact]
    public async Task TheStyleAttributeComesFirstThenRulesByHowMuchTheyWin()
    {
        var page = """
            <style>
              p { color: black }
              #intro { color: blue }
              .note { color: green }
              p { margin: 0 }
              h1 { color: red }
            </style>
            <p id="intro" class="note" style="color: gray">Hi</p>
            """;
        var structure = PageStructure.Read(page);
        var styles = await PageStyles.ReadAsync(structure, null, ColorScheme.Light, TestContext.Current.CancellationToken);
        var p = structure.Elements.Select((element, index) => (element, index)).First(pair => pair.element.Name == "p").index;

        var applied = styles.For(p);

        Assert.Null(applied[0].Source);
        Assert.Equal("gray", applied[0].Declarations[0].Value);
        Assert.Equal(["#intro", ".note", "p", "p"], applied.Skip(1).Select(rule => rule.Selector));
        // Of two level rules, the later wins, so it comes first.
        Assert.Equal("margin", applied[3].Declarations[0].Property);
    }

    [Fact]
    public async Task LinkedStylesheetsAreReadBesideThePageAndOnesThatArentThereSaySo()
    {
        using TemporaryFolder site = new();
        Directory.CreateDirectory(Path.Combine(site.Path, "css"));
        site.File("css/site.css", "#menu li a { color: white }"u8.ToArray());
        var page = """
            <link rel="stylesheet" href="css/site.css">
            <link rel="stylesheet" href="css/gone.css">
            <link rel="stylesheet" href="https://example.com/web.css">
            <link rel="stylesheet" media="print" href="css/site.css">
            <div id="menu"><ul><li><a href="#">Home</a></li></ul></div>
            """;
        var structure = PageStructure.Read(page);

        var styles = await PageStyles.ReadAsync(structure, site.Path, ColorScheme.Light, TestContext.Current.CancellationToken);

        Assert.Equal(["css/site.css", "css/gone.css", "https://example.com/web.css"], styles.Sources.Select(source => source.Name));
        Assert.Equal([true, false, false], styles.Sources.Select(source => source.Rules is not null));
        var a = structure.Elements.Select((element, index) => (element, index)).First(pair => pair.element.Name == "a").index;
        var rule = Assert.Single(styles.For(a));
        Assert.Equal("#menu li a", rule.Selector);
        Assert.Equal("css/site.css", rule.Source?.Name);
    }

    [Fact]
    public void AnIndexOutsideTheStructureHasNoRules() =>
        Assert.Empty(PageStyles.Empty.For(3));
}
