import Testing
@testable import PageMake

// With FixedFonts, a character is 8 pixels wide at 16 and a line 19.2 tall. The body's content starts at 8, 8 and is
// 784 wide on an 800-pixel page. In `page`, the first node given is 2.

private func box(_ node: Int, in result: PageLayout) -> PageLayout.Box? {
    result.boxes.first { $0.node == node }
}

private func pieces(of node: Int, in result: PageLayout) -> [PageLayout.Piece] {
    result.pieces.filter { $0.node == node && $0.width > 0 }
}

private func floating(_ css: String, parent: Int? = nil) -> Node {
    Node(name: "div", attributes: ["style": "float: \(css)"], parent: parent)
}

@Suite("Floats")
struct FloatTests {
    @Test func linesBesideALeftFloatStartAfterItUntilItEnds() {
        let word = String(repeating: "a", count: 40)
        let result = layout(page([
            floating("left; width: 100px; height: 50px"),
            Node(name: "p", attributes: ["style": "margin: 0"]),
            Node(text: Array(repeating: word, count: 8).joined(separator: " "), parent: 1),
        ]))
        let lines = pieces(of: 4, in: result)

        #expect(box(2, in: result).map { [$0.x, $0.y, $0.width, $0.height] } == [8, 8, 100, 50])
        #expect(lines.map(\.x) == [108, 108, 108, 8])
        // The paragraph's box goes under the float, as CSS has it; only its lines move.
        #expect(box(3, in: result)?.x == 8)
    }

    @Test func linesBesideARightFloatEndBeforeIt() {
        let result = layout(page([
            floating("right; width: 100px; height: 50px"),
            Node(name: "p", attributes: ["style": "margin: 0; text-align: right"]),
            Node(text: "ab", parent: 1),
        ]))

        #expect(box(2, in: result)?.x == 692)
        #expect(pieces(of: 4, in: result).first?.x == Float(692 - 16))
    }

    @Test func aFloatWithoutAWidthShrinksToItsContent() {
        let short = layout(page([floating("left"), Node(text: "abc def", parent: 0)]))
        let long = layout(page([floating("left"), Node(text: Array(repeating: "abcdefghij", count: 20).joined(separator: " "), parent: 0)]))

        #expect(box(2, in: short)?.width == 56)
        #expect(box(2, in: long)?.width == 784)
    }

    @Test func floatsSitSideBySideUntilTheyDontFit() {
        let result = layout(page([
            floating("left; width: 300px; height: 50px"),
            floating("left; width: 300px; height: 50px"),
            floating("left; width: 300px; height: 50px"),
        ]))

        #expect(box(2, in: result).map { [$0.x, $0.y] } == [8, 8])
        #expect(box(3, in: result).map { [$0.x, $0.y] } == [308, 8])
        #expect(box(4, in: result).map { [$0.x, $0.y] } == [8, 58])
    }

    @Test func floatsInAMeasuredCellSitSideBySide() {
        // table > tr > td > two floating spans: the cell is as wide as both, so they share a line.
        let result = layout(page([
            Node(name: "table"), Node(name: "tr", parent: 0), Node(name: "td", parent: 1),
            Node(name: "span", attributes: ["style": "float: left"], parent: 2), Node(text: "abc", parent: 3),
            Node(name: "span", attributes: ["style": "float: left"], parent: 2), Node(text: "def", parent: 5),
        ]))
        let first = try! #require(box(5, in: result))
        let second = try! #require(box(7, in: result))

        #expect(second.y == first.y)
        #expect(second.x == first.x + 24)
    }

    @Test func clearMovesABlockBelowTheFloats() {
        let result = layout(page([
            floating("left; width: 100px; height: 50px"),
            Node(name: "p", attributes: ["style": "margin: 0; clear: both"]),
            Node(text: "a", parent: 1),
        ]))

        #expect(box(3, in: result)?.y == 58)
        #expect(pieces(of: 4, in: result).first?.x == 8)
    }

    @Test func clearOnOneSideLeavesTheOther() {
        let result = layout(page([
            floating("right; width: 100px; height: 50px"),
            Node(name: "p", attributes: ["style": "margin: 0; clear: left"]),
            Node(text: "a", parent: 1),
        ]))

        #expect(box(3, in: result)?.y == 8)
    }

    @Test func aBreakWithClearMovesTheNextLineBelowTheFloats() {
        let result = layout(page([
            floating("left; width: 100px; height: 50px"),
            Node(name: "p", attributes: ["style": "margin: 0"]),
            Node(text: "a", parent: 1),
            Node(name: "br", attributes: ["clear": "all"], parent: 1),
            Node(text: "b", parent: 1),
        ]))

        #expect(pieces(of: 6, in: result).first.map { [$0.x, $0.y] } == [8, 58])
    }

    @Test func anImageAlignedLeftFloats() {
        let result = layout(
            page([Node(name: "img", attributes: ["align": "left"]), Node(name: "p", attributes: ["style": "margin: 0"]), Node(text: "a", parent: 1)]),
            images: [2: ImageSize(width: 50, height: 50)]
        )

        #expect(box(2, in: result).map { [$0.x, $0.y, $0.width] } == [8, 8, 50])
        #expect(pieces(of: 4, in: result).first?.x == 58)
    }

    @Test func aFloatMetPartwayThroughALineGoesUnderIt() {
        let result = layout(page([
            Node(name: "p", attributes: ["style": "margin: 0"]),
            Node(text: "ab ", parent: 0),
            Node(name: "span", attributes: ["style": "float: left; width: 100px; height: 20px"], parent: 0),
        ]))

        #expect(pieces(of: 3, in: result).first.map { [$0.x, $0.y] } == [8, 8])
        #expect(box(4, in: result).map { [$0.x, $0.y] } == [8, 27.2])
    }

    @Test func aWordTooWideBesideAFloatMovesBelowIt() {
        let result = layout(page([
            floating("left; width: 700px; height: 50px"),
            Node(name: "p", attributes: ["style": "margin: 0"]),
            Node(text: String(repeating: "a", count: 20), parent: 1),
        ]))

        #expect(pieces(of: 4, in: result).first.map { [$0.x, $0.y] } == [8, 58])
    }

    @Test func aFloatHoldsTheFloatsInItUnlessItsHeightIsSet() {
        let open = layout(page([floating("left"), floating("left; width: 10px; height: 40px", parent: 0)]))
        let set = layout(page([floating("left; height: 10px"), floating("left; width: 10px; height: 40px", parent: 0)]))

        #expect(box(2, in: open)?.height == 40)
        #expect(box(2, in: set)?.height == 10)
        // What overflows a set height takes no room beside the flow.
        let after = layout(page([
            floating("left; width: 50px; height: 10px"), floating("left; width: 10px; height: 40px", parent: 0),
            Node(name: "p", attributes: ["style": "margin: 0; clear: left"]), Node(text: "a", parent: 2),
        ]))
        #expect(box(4, in: after)?.y == 18)
    }

    @Test func thePageIsAsTallAsItsFloats() {
        let result = layout(page([floating("left; width: 10px; height: 500px")]))
        #expect(result.height >= 508)
    }

    @Test func floatsAreDrawnOverTheBlocksBesideThem() {
        let result = layout(page([
            floating("left; width: 100px; height: 50px"),
            Node(name: "p", attributes: ["style": "background: red"]),
            Node(text: "a", parent: 1),
        ]))
        let float = result.boxes.firstIndex { $0.node == 2 }
        let paragraph = result.boxes.firstIndex { $0.node == 3 }

        #expect(float != nil && paragraph != nil && float! > paragraph!)
    }

    @Test func floatsNestedPastTheLimitAreLaidOutAsBlocks() {
        var nodes = [Node(name: "html"), Node(name: "body", parent: 0)]
        for _ in 0..<(Builder.maximumNesting + 10) {
            nodes.append(Node(name: "div", attributes: ["style": "float: left"], parent: nodes.count - 1))
        }
        nodes.append(Node(text: "deep", parent: nodes.count - 1))
        let result = layout(nodes)

        #expect(pieces(of: nodes.count - 1, in: result).count == 1)
    }

    @Test func aFloatingInlineIsABlockButABreakNeverFloats() {
        let result = layout(page([
            Node(name: "span", attributes: ["style": "float: left"]), Node(text: "a", parent: 0),
            Node(name: "br", attributes: ["style": "float: left"]),
        ]))

        #expect(box(2, in: result)?.style.display == .block)
        #expect(result.boxes.first { $0.node == 4 } == nil)
    }
}
