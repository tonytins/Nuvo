import Testing
@testable import PageMake

// With FixedFonts, a character is 8 pixels wide at 16 and a line 19.2 tall. The body's content starts at 8, 8 and is
// 784 wide on an 800-pixel page. In `page`, the first node given is 2. What each test expects is what Firefox draws.

private func box(_ node: Int, in result: PageLayout) -> PageLayout.Box? {
    result.boxes.first { $0.node == node }
}

private func styled(_ css: String, parent: Int? = nil) -> Node {
    Node(name: "div", attributes: ["style": css], parent: parent)
}

/// A flex container styled `css`, 600 wide from 8, 8 unless it says otherwise, with an empty item for each of `items`:
/// the container is node 2, and its items follow it.
private func flexed(_ css: String, _ items: [String], images: [Int: ImageSize] = [:]) -> PageLayout {
    layout(page([styled("width: 600px; display: flex; \(css)")] + items.map { styled($0, parent: 0) }), images: images)
}

private func across(_ result: PageLayout, _ nodes: ClosedRange<Int>) -> [[Float]] {
    nodes.map { node in box(node, in: result).map { [$0.x, $0.width] } ?? [] }
}

private func down(_ result: PageLayout, _ nodes: ClosedRange<Int>) -> [[Float]] {
    nodes.map { node in box(node, in: result).map { [$0.y, $0.height] } ?? [] }
}

@Suite("Flexbox")
struct FlexTests {
    // MARK: Reading

    @Test(arguments: [
        ("1", Float(1), Float(1), Length.percent(0)), ("2 3", 2, 3, .percent(0)), ("1 0 20px", 1, 0, .px(20)),
        ("20px 1 0", 1, 0, .px(20)), ("50%", 1, 1, .percent(50)), ("1 1 0", 1, 1, .px(0)),
    ])
    func flexSetsAllThree(value: String, grow: Float, shrink: Float, basis: Length) {
        let style = box(3, in: flexed("", ["flex: \(value)"]))?.style
        #expect(style?.flexGrow == grow)
        #expect(style?.flexShrink == shrink)
        #expect(style?.flexBasis == basis)
    }

    @Test(arguments: [("none", Float(0), Float(0)), ("auto", 1, 1), ("initial", 0, 1)])
    func flexKeywordsLeaveTheWidthToStartFrom(value: String, grow: Float, shrink: Float) {
        let style = box(3, in: flexed("", ["flex: \(value)"]))?.style
        #expect(style?.flexGrow == grow)
        #expect(style?.flexShrink == shrink)
        #expect(style?.flexBasis == nil)
    }

    @Test(arguments: ["1 2 3px 4", "wide tall", "wide", "-1", "nan", "inf"])
    func aFlexThatCantBeReadChangesNothing(value: String) {
        let style = box(3, in: flexed("", ["width: 10px; flex: \(value)"]))?.style
        #expect(style?.flexGrow == 0)
        #expect(style?.width == .px(10))
    }

    // MARK: Rows

    @Test func itemsShareWhatsLeftByTheirGrow() {
        let result = flexed("", ["flex: 1", "flex: 2", "width: 120px"])
        #expect(across(result, 3...5) == [[8, 160], [168, 320], [488, 120]])
    }

    @Test func growthsThatAddUpToLessThanOneShareOnlyThatMuch() {
        #expect(across(flexed("", ["flex-grow: 0.25; width: 200px"]), 3...3) == [[8, 300]])
    }

    @Test func whatOneItemCantTakeGoesToTheRest() {
        let result = flexed("", ["flex: 1; max-width: 100px", "flex: 1", "flex: 1; min-width: 300px"])
        #expect(across(result, 3...5) == [[8, 100], [108, 200], [308, 300]])
    }

    @Test func widerItemsGiveUpMoreAndNoneGoesUnderItsLongestWord() {
        let shrunk = flexed("", ["width: 600px", "width: 300px"])
        let kept = flexed("", ["width: 600px", "width: 300px; flex-shrink: 0"])
        #expect(across(shrunk, 3...4) == [[8, 400], [408, 200]])
        #expect(across(kept, 3...4) == [[8, 300], [308, 300]])

        let worded = layout(page([
            styled("display: flex; width: 100px"), styled("", parent: 0), Node(text: "abcdefghij kl", parent: 1),
            styled("width: 200px", parent: 0),
        ]))
        #expect(box(3, in: worded)?.width == 80)
        #expect(box(5, in: worded)?.width == 20)
    }

    @Test func paddingBordersAndMarginsAreLeftOutOfWhatsShared() {
        let result = flexed("", ["flex: 1; padding: 0 10px; border: 5px solid; margin: 0 20px", "flex: 1"])
        #expect(across(result, 3...4) == [[28, 295], [343, 265]])
    }

    @Test func itemsWrapOntoRowsWhenTheContainerSaysSo() {
        let wrapped = flexed("flex-wrap: wrap", ["width: 250px; height: 10px", "width: 250px; height: 30px", "flex: 1 1 250px; height: 20px"])
        #expect(across(wrapped, 3...5) == [[8, 250], [258, 250], [8, 600]])
        #expect(down(wrapped, 3...5) == [[8, 10], [8, 30], [38, 20]])
        #expect(box(2, in: wrapped)?.height == 50)

        let thirds = flexed("flex-flow: row wrap", [String](repeating: "width: 33.3334%; height: 10px", count: 3))
        #expect(across(thirds, 3...5).allSatisfy { $0[1] > 199 && $0[1] < 201 })
        #expect(down(thirds, 3...5).allSatisfy { $0[0] == 8 })
    }

    @Test func itemsAreAsTallAsTheirRow() {
        let result = flexed("", ["flex: 1", "flex: 1; height: 50px", "flex: 1; height: 20px; margin: 5px 0"])
        #expect(down(result, 3...5) == [[8, 50], [8, 50], [13, 20]])

        let tall = flexed("height: 100px; flex-wrap: wrap", ["width: 400px", "width: 400px; padding-top: 20px"])
        #expect(down(tall, 3...4) == [[8, 40], [48, 60]])
        #expect(down(flexed("height: 100px", ["flex: 1"]), 2...3) == [[8, 100], [8, 100]])
    }

    @Test func aReversedRowStartsFromTheRight() {
        let result = flexed("flex-direction: row-reverse", ["width: 100px; margin-right: 10px", "width: 50px"])
        #expect(across(result, 3...4) == [[498, 100], [448, 50]])
    }

    @Test func autoMarginsTakeTheRoomLeft() {
        let pushed = flexed("", ["width: 100px", "width: 100px; margin-left: auto"])
        #expect(across(pushed, 3...4) == [[8, 100], [508, 100]])

        let centred = flexed("height: 60px", ["width: 100px; height: 20px; margin: auto"])
        #expect(across(centred, 3...3) == [[258, 100]])
        #expect(down(centred, 3...3) == [[28, 20]])
    }

    // MARK: Columns

    @Test func aColumnStacksItsItemsAcrossItsWidth() {
        let result = flexed("flex-direction: column", ["height: 10px; margin: 5px", "height: 20px; width: 50%"])
        #expect(across(result, 3...4) == [[13, 590], [8, 300]])
        #expect(down(result, 2...4) == [[8, 40], [13, 10], [28, 20]])
    }

    @Test func aColumnsItemsGrowIntoItsHeight() {
        let fixed = flexed("flex-direction: column; height: 200px", ["height: 30px", "flex: 1", "flex: 1"])
        #expect(down(fixed, 3...5) == [[8, 30], [38, 85], [123, 85]])

        // The footer of a page that fills what shows is pushed to its end.
        let least = flexed("flex-direction: column; min-height: 200px", ["height: 30px", "flex: 1", "height: 20px"])
        #expect(down(least, 2...5) == [[8, 200], [8, 30], [38, 150], [188, 20]])
    }

    @Test func aReversedColumnStartsFromTheBottom() {
        let result = flexed("flex-direction: column-reverse; height: 100px", ["height: 10px", "height: 20px"])
        #expect(down(result, 3...4) == [[98, 10], [78, 20]])
    }

    @Test func anItemWithAutoMarginsIsAsWideAsItsContent() {
        let result = layout(page([
            styled("display: flex; flex-direction: column; width: 600px"),
            styled("margin: 0 auto", parent: 0), Node(text: "abcde", parent: 1),
        ]))
        #expect(across(result, 3...3) == [[288, 40]])
    }

    // MARK: Gaps

    @Test(arguments: [
        ("gap: 10px", Length.px(10), Length.px(10)), ("gap: 5px 10%", .px(5), .percent(10)), ("grid-gap: 1em 0", .px(16), .px(0)),
        ("row-gap: 3px", .px(3), .px(0)), ("grid-column-gap: 4px", .px(0), .px(4)), ("gap: 9px; gap: normal", .px(0), .px(0)),
        // What can't be read is no gap, or leaves the one before.
        ("gap: -5px", .px(0), .px(0)), ("gap: auto", .px(0), .px(0)), ("gap: 9px; gap: 1px 2px 3px", .px(9), .px(9)),
    ])
    func gapsAreRead(css: String, row: Length, column: Length) {
        let style = box(2, in: flexed(css, []))?.style
        #expect(style?.rowGap == row)
        #expect(style?.columnGap == column)
    }

    @Test func aGapGoesBetweenItemsAndIsLeftOutOfWhatsShared() {
        #expect(across(flexed("gap: 30px", ["flex: 1", "flex: 1", "flex: 1"]), 3...5) == [[8, 180], [218, 180], [428, 180]])
        #expect(across(flexed("column-gap: 10%", ["width: 600px", "width: 600px"]), 3...4) == [[8, 270], [338, 270]])
        #expect(across(flexed("gap: 30px", ["width: 100px", "margin-left: auto; width: 100px"]), 3...4) == [[8, 100], [508, 100]])
        #expect(across(flexed("gap: 30px; flex-direction: row-reverse", ["width: 100px", "width: 50px"]), 3...4) == [[508, 100], [428, 50]])
    }

    @Test func aGapCountsTowardWhatFitsOnARow() {
        let halves = ["width: 50%; height: 10px", "width: 50%; height: 10px"]
        #expect(down(flexed("flex-wrap: wrap", halves), 3...4) == [[8, 10], [8, 10]])
        let wrapped = flexed("flex-wrap: wrap; gap: 20px 1px", halves)
        #expect(across(wrapped, 3...4) == [[8, 300], [8, 300]])
        #expect(down(wrapped, 2...4) == [[8, 40], [8, 10], [38, 10]])

        // Rows share what's left of a height once the gaps are taken.
        let tall = flexed("flex-wrap: wrap; height: 100px; row-gap: 20%", ["width: 100%", "width: 100%"])
        #expect(down(tall, 3...4) == [[8, 40], [68, 40]])
    }

    @Test func aColumnsGapsAreDownIt() {
        let fixed = flexed("flex-direction: column; height: 200px; gap: 20px 99px", ["height: 30px", "flex: 1", "height: 10px"])
        #expect(down(fixed, 3...5) == [[8, 30], [58, 120], [198, 10]])
        #expect(down(flexed("flex-direction: column; gap: 20px", ["height: 30px", "height: 10px"]), 2...4) == [[8, 60], [8, 30], [58, 10]])
        // A share of a height that isn't set is none.
        #expect(down(flexed("flex-direction: column; gap: 50%", ["height: 30px", "height: 10px"]), 2...4) == [[8, 40], [8, 30], [38, 10]])
        #expect(down(flexed("flex-direction: column-reverse; height: 100px; gap: 5px", ["height: 10px", "height: 20px"]), 3...4) == [[98, 10], [73, 20]])
    }

    @Test func aContainerShrunkToItsItemsHasRoomForTheirGaps() {
        func width(_ css: String, page width: Float = 800) -> Float? {
            let items = [styled("display: flex; float: left; \(css)")] + [30, 40, 50].map { styled("width: \($0)px", parent: 0) }
            return box(2, in: layout(page(items), width: width))?.width
        }
        #expect(width("gap: 10px") == 140)
        #expect(width("gap: 10px", page: 20) == 140)
        #expect(width("gap: 10px; flex-wrap: wrap") == 140)
        #expect(width("gap: 10px; flex-wrap: wrap", page: 20) == 50)
        #expect(width("gap: 10px; flex-direction: column") == 50)
    }

    @Test func oneItemOrNoneHasNoGap() {
        #expect(down(flexed("gap: 30px; flex-wrap: wrap", []), 2...2) == [[8, 0]])
        #expect(down(flexed("gap: 30px; flex-direction: column", []), 2...2) == [[8, 0]])
        #expect(down(flexed("gap: 30px; flex-direction: column", ["height: 10px"]), 2...3) == [[8, 10], [8, 10]])
    }

    // MARK: What's in them

    @Test func textBetweenElementsIsAnItemAndWhitespaceIsnt() {
        let result = layout(page([
            styled("display: flex"), Node(text: "\n  ", parent: 0), Node(name: "span", parent: 0), Node(text: "ab", parent: 2),
            Node(text: " cd ", parent: 0), Node(name: "b", parent: 0), Node(text: "ef", parent: 5), Node(name: "br", parent: 0),
        ]))
        let pieces = [5, 6, 8].map { node in result.pieces.first { $0.node == node && $0.width > 0 }?.x }

        #expect(pieces == [8, 24, 40])
        #expect(!result.pieces.contains { $0.node == 3 })
        // An inline element is a block there, with one box.
        #expect(result.boxes.filter { $0.node == 4 }.count == 1)
        #expect(box(4, in: result)?.style.display == .block)
    }

    @Test func marginsStayInsideAContainerAndItsItems() {
        let result = layout(page([
            styled("display: flex; margin: 10px 0"), styled("", parent: 0), Node(name: "p", parent: 1), Node(text: "a", parent: 2),
            styled("height: 5px"),
        ]))
        let line = Float(19.2)
        #expect(down(result, 2...4) == [[10, 32 + line], [10, 32 + line], [26, line]])
        #expect(box(6, in: result)?.y == 10 + 32 + line + 10)
    }

    @Test func itemsDontFloatAndWhatsPlacedApartIsntOne() {
        let result = flexed("position: relative", [
            "float: right; width: 100px; height: 20px", "position: absolute; right: 0; bottom: 0; width: 10px; height: 10px", "width: 100px",
        ])
        #expect(across(result, 3...5) == [[8, 100], [598, 10], [108, 100]])
        #expect(box(4, in: result)?.y == 18)
    }

    @Test func aRelativeItemMovesAndHoldsWhatsPlacedInIt() {
        let result = layout(page([
            styled("display: flex; width: 600px; height: 50px"),
            styled("flex: 1; position: relative; left: 10%; top: 3px", parent: 0),
            styled("position: absolute; right: 0; bottom: 0; width: 25%; height: 10px", parent: 1),
            styled("flex: 1", parent: 0),
        ]))
        #expect(across(result, 3...5) == [[68, 300], [293, 75], [308, 300]])
        #expect(down(result, 3...5) == [[11, 50], [51, 10], [8, 50]])
    }

    @Test func aFloatedContainerShrinksToItsItems() {
        let row = [styled("display: flex; float: left"), styled("padding: 0 5px", parent: 0), Node(text: "abc de", parent: 1), styled("width: 30px", parent: 0)]
        #expect(box(2, in: layout(page(row)))?.width == 88)

        var column = row
        column[0] = styled("display: flex; float: left; flex-direction: column")
        #expect(box(2, in: layout(page(column)))?.width == 58)

        // As narrow as its words go: side by side in a row, or the widest alone when it wraps.
        #expect(box(2, in: layout(page(row), width: 20))?.width == 64)
        var wrapped = row
        wrapped[0] = styled("display: flex; float: left; flex-wrap: wrap")
        #expect(box(2, in: layout(page(wrapped), width: 20))?.width == 34)
    }

    @Test func imagesKeepTheirShapeAndTablesTheirBox() {
        let image = layout(page([styled("display: flex; height: 90px"), Node(name: "img", parent: 0)]), images: [3: ImageSize(width: 40, height: 20)])
        #expect(image.pictures.first.map { [$0.width, $0.height] } == [40, 20])

        let table = layout(page([
            styled("display: flex; width: 600px"),
            Node(name: "table", attributes: ["style": "width: 200px; padding: 10px; border: 1px solid"], parent: 0),
            Node(name: "tr", parent: 1), Node(name: "td", parent: 2), Node(text: "a", parent: 3), styled("flex: 1", parent: 0),
        ]))
        #expect(across(table, 3...3) == [[8, 200]])
        #expect(across(table, 7...7) == [[208, 400]])
    }

    @Test func aListItemsMarkerIsBesideItsContainerWithoutALineOfItsOwn() {
        let result = layout(page([
            Node(name: "ul", attributes: ["style": "margin: 0"]), Node(name: "li", parent: 0), styled("display: flex", parent: 1),
            styled("", parent: 2), Node(text: "a", parent: 3),
        ]))
        #expect(result.markers.count == 1)
        #expect(result.markers.first?.textTop == result.pieces.first { $0.width > 0 }?.textTop)
        #expect(box(3, in: result)?.height == 19.2)
    }

    // MARK: Pages nobody controls

    @Test func containersNestedPastTheLimitAreLaidOutAsBlocks() {
        var nodes = [Node(name: "html"), Node(name: "body", parent: 0)]
        for _ in 0..<2000 {
            nodes.append(Node(name: "div", attributes: ["style": "display: flex"], parent: nodes.count - 1))
        }
        nodes.append(Node(text: "deep", parent: nodes.count - 1))

        #expect(layout(nodes).pieces.contains { $0.node == nodes.count - 1 && $0.width > 0 })
    }

    @Test func absurdNumbersStayFinite() {
        let huge = String(repeating: "9", count: 38)
        for item in ["flex: \(huge) \(huge) \(huge)px", "width: \(huge)px; flex-shrink: \(huge)", "flex: 1; max-width: -5px", "flex: 0.000001 0.000001 0%"] {
            for container in ["", "flex-direction: column; height: 10px", "flex-wrap: wrap", "gap: \(huge)px", "flex-wrap: wrap; gap: \(huge)px \(huge)%"] {
                let result = flexed(container, [item, item] + [String](repeating: "flex: 1", count: 6))
                #expect(result.boxes.allSatisfy { $0.x.isFinite && $0.y.isFinite && $0.width.isFinite && $0.height.isFinite })
            }
        }
        #expect(flexed("", []).boxes.contains { $0.node == 2 })
    }

    @Test func thousandsOfItemsThatSettleOneAtATimeStillEnd() {
        // Each is held to a little more than the one before, so each pass would settle few.
        let items = (0..<20_000).map { Builder.FlexSize(base: 0, maximum: Float($0) * Float($0), grow: 1) }
        let sizes = Builder.flexed(items, into: 1_000_000)

        #expect(zip(items, sizes).allSatisfy { $1 >= $0.minimum && $1 <= $0.maximum })
    }
}

@Suite("Margins inside boxes laid out apart")
struct HeldMarginTests {
    // The paragraph in each is 19.2 tall with margins of 16.
    private func paragraph(in css: String) -> PageLayout {
        layout(page([styled("position: relative; height: 200px"), styled(css, parent: 0), Node(name: "p", parent: 1), Node(text: "a", parent: 2)]))
    }

    @Test func aPositionedBoxKeepsThem() {
        let result = paragraph(in: "position: absolute; bottom: 0; margin-top: 9px")
        let top = Float(208) - 51.2
        #expect(down(result, 3...3) == [[top, 51.2]])
        #expect(box(4, in: result)?.y == top + 16)
    }

    @Test func aFloatKeepsThem() {
        let result = paragraph(in: "float: left; margin: 5px")
        #expect(down(result, 3...4) == [[13, 51.2], [29, 19.2]])
    }
}
