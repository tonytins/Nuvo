import Foundation
import Testing
@testable import PageMake

/// The style a node of a page gets, laid out with the fixed fonts.
private func style(of node: Int, in nodes: [Node], linked: [Int: String] = [:]) -> Style? {
    let result = layout(nodes, linked: linked)
    return result.pieces.first { $0.node == node }?.style
}

private func box(_ node: Int, in result: PageLayout) -> PageLayout.Box? {
    result.boxes.first { $0.node == node }
}

/// html > head > style with `css`, then body > the nodes given, whose parents count from body as 0.
private func styled(_ css: String, _ inside: [Node]) -> [Node] {
    [Node(name: "html"), Node(name: "head", parent: 0), Node(name: "style", parent: 1), Node(text: css, parent: 2),
     Node(name: "body", parent: 0)]
        + inside.map { Node(name: $0.name, attributes: $0.attributes, text: $0.text, parent: ($0.parent ?? -1) + 5) }
}

@Suite("Reading CSS")
struct StyleSheetTests {
    @Test func rulesAndDeclarationsAreRead() {
        let sheet = StyleSheet("p { color: red; margin: 0 auto } /* a comment; with } in it */ h1, h2 { color: blue !important }")

        #expect(sheet.rules.count == 2)
        #expect(sheet.rules[0].declarations.map(\.property) == ["color", "margin-top", "margin-right", "margin-bottom", "margin-left"])
        #expect(sheet.rules[0].declarations[2].value == "auto")
        #expect(sheet.rules[1].selectors.count == 2)
        #expect(sheet.rules[1].declarations[0].important)
    }

    @Test func mediaForScreensAppliesAndForPrintDoesnt() {
        let sheet = StyleSheet("@media print { p { color: red } } @media screen and (min-width: 1px) { p { color: blue } } @import url(x.css); @font-face { font-family: X }")

        #expect(sheet.rules.count == 1)
        #expect(sheet.rules[0].declarations[0].value == "blue")
    }

    // The same queries as Nuvo.Core's StylesTests, with the same answers.
    @Test(arguments: [
        ("(prefers-color-scheme: light)", true, false),
        ("(prefers-color-scheme:dark)", false, true),
        ("screen and (PREFERS-COLOR-SCHEME: Dark)", false, true),
        ("screen\n  and\t( prefers-color-scheme : dark )", false, true),
        ("(min-width: 1px) and (prefers-color-scheme: dark)", false, true),
        ("print and (prefers-color-scheme: light)", false, false),
        ("print, (prefers-color-scheme: dark)", false, true),
        ("(prefers-color-scheme: light), (prefers-color-scheme: dark)", true, true),
        ("(prefers-color-scheme)", true, true),
        ("(prefers-color-scheme) and (min-width: 1px)", true, true),
        ("(prefers-color-scheme: no-preference)", false, false),
        ("(prefers-color-scheme: dark) or (min-width: 1px)", true, true),
        ("(min-width: 1px)", true, true),
    ])
    func mediaForOneLookAppliesOnlyInIt(query: String, light: Bool, dark: Bool) {
        let css = "@media \(query) { a { color: red } } p { color: blue }"

        #expect(StyleSheet(css, colorScheme: .light).rules.count == (light ? 2 : 1))
        #expect(StyleSheet(css, colorScheme: .dark).rules.count == (dark ? 2 : 1))
    }

    @Test func aPageIsStyledForTheLookItsDrawnIn() {
        let nodes: [Node] = [
            Node(name: "html"), Node(name: "head", parent: 0),
            Node(name: "style", parent: 1), Node(text: "p { color: black } @media (prefers-color-scheme: dark) { p { color: white } }", parent: 2),
            Node(name: "style", attributes: ["media": "(prefers-color-scheme: dark)"], parent: 1), Node(text: "b { color: red }", parent: 4),
            Node(name: "link", attributes: ["rel": "stylesheet"], parent: 1),
            Node(name: "body", parent: 0),
            Node(name: "p", parent: 7), Node(text: "a", parent: 8),
            Node(name: "b", parent: 7), Node(text: "b", parent: 10),
            Node(name: "i", parent: 7), Node(text: "c", parent: 12),
        ]
        let linked = [6: "i { color: blue } @media (prefers-color-scheme: dark) { i { color: lime } }"]
        func colors(_ colorScheme: ColorScheme) -> [Color?] {
            let result = layout(nodes, linked: linked, colorScheme: colorScheme)
            return [9, 11, 13].map { node in result.pieces.first { $0.node == node }?.style.color }
        }

        #expect(colors(.light) == [.black, .black, Color(red: 0, green: 0, blue: 255)])
        #expect(colors(.dark) == [Color(red: 255, green: 255, blue: 255), Color(red: 255, green: 0, blue: 0), Color(red: 0, green: 255, blue: 0)])
    }

    @Test func aSelectorListWithOneItCantMatchIsDropped() {
        let sheet = StyleSheet("p, a[href] { color: red } p:hover { color: blue } p + p { color: green } em { color: gray }")

        #expect(sheet.rules.count == 1)
        #expect(sheet.rules[0].selectors[0].compounds[0].tag == "em")
    }

    @Test(arguments: [
        "", "}}}", "{", "p {", "p { color", "@media", "@media screen {", "p { color: red", "\"unclosed { }", "/* open",
        "p { a: b; ; : ; c }", String(repeating: "{", count: 5000), "\u{0}\u{1}\u{FFFD}", "p{color:red}}p{color:blue}",
    ])
    func brokenCSSIsReadWithoutTrouble(css: String) {
        _ = StyleSheet(css)
    }

    @Test func whatFollowsAMistakeStillApplies() {
        let sheet = StyleSheet("p { color: } } q { color: blue }")

        #expect(sheet.rules.last?.declarations.first?.value == "blue")
    }

    @Test func bordersAndFontsExpandToLonghands() {
        let border = Declaration.list("border: 2px solid red")
        let font = Declaration.list("font: italic bold 12px/30px Georgia, serif")

        #expect(border.count == 12)
        #expect(border.contains(Declaration(property: "border-left-color", value: "red")))
        #expect(font.contains(Declaration(property: "font-size", value: "12px")))
        #expect(font.contains(Declaration(property: "line-height", value: "30px")))
        #expect(font.contains(Declaration(property: "font-family", value: "Georgia, serif")))
        #expect(font.contains(Declaration(property: "font-weight", value: "bold")))
    }

    @Test(arguments: [
        ("red", Color(red: 255, green: 0, blue: 0)), ("#0f0", Color(red: 0, green: 255, blue: 0)),
        ("#0000FF", Color(red: 0, green: 0, blue: 255)), ("rgb(1, 2, 3)", Color(red: 1, green: 2, blue: 3)),
        ("rgba(1,2,3,0.5)", Color(red: 1, green: 2, blue: 3, alpha: 128)), ("rgb(100% 0% 0%)", Color(red: 255, green: 0, blue: 0)),
    ])
    func colorsAreRead(text: String, color: Color) {
        #expect(Color.parse(text) == color)
    }

    @Test func colorsWithoutAHashAreReadOnlyFromOldAttributes() {
        #expect(Color.parse("ffcc00") == nil)
        #expect(Color.parse("ffcc00", legacy: true) == Color(red: 255, green: 204, blue: 0))
        #expect(Color.parse("#ggg") == nil)
        #expect(Color.parse("rgb(1,2)") == nil)
    }

    @Test(arguments: [
        ("10px", Length.px(10)), ("2em", .px(32)), ("50%", .percent(50)), ("12pt", .px(16)), ("0", .px(0)), ("auto", .auto),
        ("1in", .px(96)), ("-4px", .px(-4)),
    ])
    func lengthsAreRead(text: String, length: Length) {
        #expect(Length.parse(text, em: 16) == length)
    }

    @Test func aBareNumberIsntALength() {
        #expect(Length.parse("10", em: 16) == nil)
        #expect(Length.parse("10", em: 16, bareNumbers: true) == .px(10))
        #expect(Length.parse("px", em: 16) == nil)
    }
}

@Suite("Selectors")
struct SelectorTests {
    @Test func specificityCountsIdsThenClassesThenTypes() throws {
        let id = try #require(Selector("#a"))
        let classes = try #require(Selector("p.b.c"))
        let types = try #require(Selector("body div p"))

        #expect(id.specificity > classes.specificity)
        #expect(classes.specificity > types.specificity)
    }

    @Test func descendantAndChildCombinatorsMatchWhatTheySay() {
        let nodes = styled("div p { color: red } body > p { color: blue } div > em { color: green }", [
            Node(name: "div"), Node(name: "section", parent: 0), Node(name: "p", parent: 1), Node(text: "deep", parent: 2),
            Node(name: "p"), Node(text: "top", parent: 4),
            Node(name: "div"), Node(name: "p", parent: 6), Node(name: "em", parent: 7), Node(text: "not a child", parent: 8),
        ])

        #expect(style(of: 8, in: nodes)?.color == Color(red: 255, green: 0, blue: 0))
        #expect(style(of: 10, in: nodes)?.color == Color(red: 0, green: 0, blue: 255))
        #expect(style(of: 14, in: nodes)?.color == Color(red: 255, green: 0, blue: 0))
    }

    @Test func classesAndIdsMatchWhateverTheirCase() {
        let nodes = styled(".Note { color: red } #Top { font-size: 20px }", [
            Node(name: "p", attributes: ["class": "other NOTE", "id": "top"]), Node(text: "a", parent: 0),
        ])
        let found = style(of: 6, in: nodes)

        #expect(found?.color == Color(red: 255, green: 0, blue: 0))
        #expect(found?.size == 20)
    }

    @Test func linkMatchesOnlyAnAnchorWithAnHref() {
        let nodes = styled("", [
            Node(name: "a", attributes: ["href": "x.html"]), Node(text: "link", parent: 0),
            Node(name: "a", attributes: ["name": "here"]), Node(text: "anchor", parent: 2),
        ])

        #expect(style(of: 6, in: nodes)?.decoration == .underline)
        #expect(style(of: 8, in: nodes)?.decoration == [])
    }
}

@Suite("Cascade")
struct CascadeTests {
    private let red = Color(red: 255, green: 0, blue: 0)
    private let blue = Color(red: 0, green: 0, blue: 255)

    @Test func theMoreSpecificRuleWinsThenTheLater() {
        let nodes = styled("p.x { color: red } p { color: blue } .x { color: green } p { color: blue }", [
            Node(name: "p", attributes: ["class": "x"]), Node(text: "a", parent: 0),
        ])

        #expect(style(of: 6, in: nodes)?.color == red)
    }

    @Test func aStyleAttributeBeatsStylesheetsAndImportantBeatsIt() {
        let plain = styled("p { color: red }", [Node(name: "p", attributes: ["style": "color: blue"]), Node(text: "a", parent: 0)])
        let important = styled("p { color: red !important }", [Node(name: "p", attributes: ["style": "color: blue"]), Node(text: "a", parent: 0)])

        #expect(style(of: 6, in: plain)?.color == blue)
        #expect(style(of: 6, in: important)?.color == red)
    }

    @Test func oldAttributesAskButStylesheetsDecide() {
        let nodes = styled("font { color: blue }", [
            Node(name: "font", attributes: ["color": "red", "size": "+2", "face": "Arial"]), Node(text: "a", parent: 0),
        ])
        let found = style(of: 6, in: nodes)

        #expect(found?.color == blue)
        #expect(found?.size == 24)
        #expect(found?.face.family == .sans)
    }

    @Test func colorAndFontsAreInheritedAndMarginsArent() {
        let nodes = styled("div { color: red; font-family: 'Courier New', monospace; margin-left: 20px; font-size: 20px }", [
            Node(name: "div"), Node(name: "p", parent: 0), Node(name: "span", parent: 1), Node(text: "a", parent: 2),
        ])
        let found = style(of: 8, in: nodes)

        #expect(found?.color == red)
        #expect(found?.face.family == .mono)
        #expect(found?.margin[3] == .px(0))
        #expect(found?.size == 20)
    }

    @Test func emsAreMeasuredAgainstTheTextAround() {
        let nodes = styled("div { font-size: 20px } p { font-size: 1.5em; margin-top: 2em } b { font-size: 50% }", [
            Node(name: "div"), Node(name: "p", parent: 0), Node(name: "b", parent: 1), Node(text: "a", parent: 2),
        ])
        let found = style(of: 8, in: nodes)

        #expect(found?.size == 15)
        #expect(found?.face.bold == true)
    }

    @Test func alikeElementsInParentsThatDifferGetTheirOwnStyles() {
        let nodes = styled(".a span { color: red }", [
            Node(name: "div", attributes: ["class": "a"]), Node(name: "p", parent: 0), Node(name: "span", parent: 1), Node(text: "1", parent: 2),
            Node(name: "div", attributes: ["class": "b"]), Node(name: "p", parent: 4), Node(name: "span", parent: 5), Node(text: "2", parent: 6),
            Node(name: "div", attributes: ["class": "a"]), Node(name: "p", parent: 8), Node(name: "span", parent: 9), Node(text: "3", parent: 10),
        ])

        #expect(style(of: 8, in: nodes)?.color == red)
        #expect(style(of: 12, in: nodes)?.color == .black)
        #expect(style(of: 16, in: nodes)?.color == red)
    }

    @Test func theGenericMonospaceIsSmallerOnceOnly() {
        let nodes = styled("", [
            Node(name: "p"), Node(name: "code", parent: 0), Node(text: "a", parent: 1),
            Node(name: "pre"), Node(name: "code", parent: 3), Node(text: "b", parent: 4),
            Node(name: "p"), Node(name: "font", attributes: ["face": "Courier New"], parent: 6), Node(text: "c", parent: 7),
        ])

        #expect(style(of: 7, in: nodes)?.size == 13)
        #expect(style(of: 10, in: nodes)?.size == 13)
        #expect(style(of: 13, in: nodes)?.size == 16)
    }

    @Test(arguments: [
        ("Georgia, serif", Family.serif), ("Verdana", .sans), ("\"Courier New\"", .mono), ("NoSuchFont, Arial", .sans),
        ("NoSuchFont", .serif), ("system-ui, -apple-system", .sans),
    ])
    func fontFamiliesFindTheNearestFace(list: String, family: Family) {
        #expect(Cascade.family(list) == family)
    }

    @Test func hiddenAndDisplayNoneArentDrawn() {
        let nodes = styled(".gone { display: none }", [
            Node(name: "p", attributes: ["class": "gone"]), Node(text: "a", parent: 0),
            Node(name: "p", attributes: ["hidden": ""]), Node(text: "b", parent: 2),
            Node(name: "p"), Node(text: "c", parent: 4),
        ])

        #expect(layout(nodes).pieces.map(\.node) == [10])
    }

    @Test func stylesForPrintAreLeftOut() {
        var nodes = styled("", [Node(name: "p"), Node(text: "a", parent: 0)])
        nodes[2].attributes = ["media": "print"]
        nodes[3].text = "p { color: red }"

        #expect(style(of: 6, in: nodes)?.color == .black)
    }

    @Test func aLinkedStylesheetAppliesWhereItsLinked() {
        let nodes: [Node] = [
            Node(name: "html"), Node(name: "head", parent: 0),
            Node(name: "style", parent: 1), Node(text: "p { color: blue }", parent: 2),
            Node(name: "link", attributes: ["rel": "stylesheet", "href": "site.css"], parent: 1),
            Node(name: "body", parent: 0), Node(name: "p", parent: 5), Node(text: "a", parent: 6),
        ]

        #expect(style(of: 7, in: nodes, linked: [4: "p { color: red }"])?.color == red)
        #expect(style(of: 7, in: nodes)?.color == blue)
    }

    @Test func nestedListsHaveNoMarginsOfTheirOwn() {
        let nodes = styled("", [Node(name: "ul"), Node(name: "li", parent: 0), Node(name: "ul", parent: 1)])
        let result = layout(nodes)

        #expect(box(5, in: result).map { _ in true } == true)
        #expect(box(7, in: result)?.y == box(6, in: result)?.y)
    }
}

@Suite("Boxes")
struct BoxTests {
    @Test func paddingAndBordersMoveTheContentIn() {
        let nodes = styled("body { margin: 0 } div { padding: 10px; border: 2px solid black; margin: 0 }", [
            Node(name: "div"), Node(text: "a", parent: 0),
        ])
        let result = layout(nodes)
        let piece = try! #require(result.pieces.first)
        let div = try! #require(box(5, in: result))

        #expect(piece.x == 12)
        #expect(piece.y == 12)
        #expect(div.width == 800)
        let expected: Float = 12 + 16 * 1.2 + 12
        #expect(div.height == expected)
    }

    @Test func aWidthWithAutoMarginsIsCentred() {
        let nodes = styled("body { margin: 0 } div { width: 400px; padding: 0 50px; margin: 0 auto }", [Node(name: "div")])
        let div = try! #require(box(5, in: layout(nodes)))

        #expect(div.width == 500)
        #expect(div.x == 150)
    }

    @Test func percentagesAreOfTheBlockAround() {
        let nodes = styled("body { margin: 0 } div { width: 50%; margin-left: 10% }", [Node(name: "div")])
        let div = try! #require(box(5, in: layout(nodes)))

        #expect(div.width == 400)
        #expect(div.x == 80)
    }

    @Test func maxWidthHoldsAnAutoWidthBack() {
        let nodes = styled("body { margin: 0 } div { max-width: 300px; margin: 0 auto }", [Node(name: "div")])
        let div = try! #require(box(5, in: layout(nodes)))

        #expect(div.width == 300)
        #expect(div.x == 250)
    }

    @Test func minWidthWinsOverMaxWidth() {
        let nodes = styled("body { margin: 0 } div { width: 50%; min-width: 500px; max-width: 450px }", [Node(name: "div")])
        let div = try! #require(box(5, in: layout(nodes)))

        #expect(div.width == 500)
    }

    @Test func minWidthHoldsAnAutoWidthOut() {
        let nodes = styled("body { margin: 0 } div { min-width: 900px; padding: 0 10px }", [Node(name: "div")])
        let div = try! #require(box(5, in: layout(nodes)))

        #expect(div.width == 920)
    }

    @Test func aBackgroundImageIsReadWithoutItsQuotes() {
        let nodes = styled("""
            div { background-image: url("../img/logo.png") }
            p { background: #fff url(sky.png) repeat-x }
            section { background: url('a b.png') no-repeat red; background-image: none }
            """, [Node(name: "div"), Node(name: "p"), Node(name: "section")])
        let result = layout(nodes)
        #expect(result.boxes.filter { (5...7).contains($0.node) }.count == 3)

        #expect(box(5, in: result)?.style.backgroundImage == "../img/logo.png")
        #expect(box(5, in: result)?.style.backgroundRepeat == .both)
        #expect(box(6, in: result)?.style.backgroundImage == "sky.png")
        #expect(box(6, in: result)?.style.backgroundRepeat == .across)
        #expect(box(6, in: result)?.style.background == Color(red: 255, green: 255, blue: 255))
        #expect(box(7, in: result)?.style.backgroundImage == nil)
        #expect(box(7, in: result)?.style.backgroundRepeat == .once)
    }

    @Test func aGradientIsNoBackgroundImage() {
        #expect(Cascade.address("linear-gradient(red, blue)") == nil)
        #expect(Cascade.address("url()") == nil)
        #expect(Cascade.address(" url( 'x.png' ) ") == "x.png")
    }

    @Test func aTopBorderKeepsMarginsFromCollapsingThroughIt() {
        let open = styled("body { margin: 0 } div { border-top: 1px solid black } p { margin: 20px 0 }", [
            Node(name: "div"), Node(name: "p", parent: 0), Node(text: "a", parent: 1),
        ])
        let through = styled("body { margin: 0 } p { margin: 20px 0 }", [
            Node(name: "div"), Node(name: "p", parent: 0), Node(text: "a", parent: 1),
        ])

        #expect(box(5, in: layout(open))?.y == 0)
        #expect(layout(open).pieces.first?.y == 21)
        #expect(box(5, in: layout(through))?.y == 20)
    }

    @Test func theCanvasTakesTheBodysBackgroundWhenTheRootHasNone() {
        let body = layout(page([]).enumerated().map { index, node in
            index == 1 ? Node(name: "body", attributes: ["bgcolor": "#FFFFF0"], parent: 0) : node
        })

        #expect(body.background == Color(red: 255, green: 255, blue: 240))
        #expect(layout(page([])).background == nil)
    }

    @Test func aLineHeightFactorSetsTheLine() {
        let nodes = styled("p { line-height: 2 }", [Node(name: "p"), Node(text: "a", parent: 0)])

        #expect(layout(nodes).pieces.first?.height == 32)
    }

    @Test func largerAndSmallerTextShareABaseline() {
        let nodes = styled("big { font-size: 32px }", [
            Node(name: "p"), Node(text: "a ", parent: 0), Node(name: "big", parent: 0), Node(text: "B", parent: 2),
        ])
        let result = layout(nodes)
        let small = try! #require(result.pieces.first { $0.node == 6 })
        let large = try! #require(result.pieces.first { $0.node == 8 })

        #expect(small.textTop + small.ascent == large.textTop + large.ascent)
        #expect(small.height == large.height)
        #expect(small.height >= 32 * 1.2)
    }

    @Test func smallTextAloneStillTakesItsBlocksLineHeight() {
        let nodes = styled("small { font-size: 8px }", [
            Node(name: "p"), Node(name: "small", parent: 0), Node(text: "a", parent: 1),
        ])

        #expect(layout(nodes).pieces.first?.height == 16 * 1.2)
    }

    @Test func aRuleIsABorderedBlock() {
        let result = layout(page([Node(name: "hr")]))
        let rule = try! #require(box(2, in: result))

        #expect(rule.height == 2)
        #expect(rule.style.borderWidth == [1, 1, 1, 1])
    }
}

@Suite("Fonts")
struct FontTests {
    @Test func theBundledFontsAreRead() throws {
        let library = try FontLibrary()
        let sans = Face(family: .sans)

        #expect(library.advance(of: "W", in: sans) > library.advance(of: "i", in: sans))
        // Liberation Mono is monospaced; Liberation Sans matches Arial, whose space is 569 of 2048 units.
        #expect(library.advance(of: "W", in: Face(family: .mono)) == library.advance(of: "i", in: Face(family: .mono)))
        #expect(abs(library.advance(of: " ", in: sans) - 569.0 / 2048) < 0.001)
        #expect(library.metrics(of: sans).ascent > 0.8)
        #expect(library.metrics(of: Face(family: .serif, bold: true, italic: true)).descent > 0.1)
    }

    @Test func aCharacterTheFontHasntTakesItsMissingGlyph() throws {
        let library = try FontLibrary()
        let missing = library.advance(of: "\u{10FFFD}", in: Face(family: .serif))

        #expect(missing > 0)
    }

    @Test func aFileThatIsntAFontIsRefused() {
        #expect(FontFile(Data()) == nil)
        #expect(FontFile(Data(repeating: 0xFF, count: 4096)) == nil)
        #expect(FontFile(Data("not a font at all".utf8)) == nil)
    }

    @Test func aCutShortFontIsRefusedOrReadWithoutTrouble() throws {
        let url = try #require(Bundle.module.url(forResource: "LiberationSans-Regular", withExtension: "ttf", subdirectory: "fonts"))
        let data = try Data(contentsOf: url)
        for length in stride(from: 0, to: data.count, by: data.count / 40) {
            if let font = FontFile(data.prefix(length)) {
                _ = font.advance(of: 0x57)
            }
        }
    }
}
