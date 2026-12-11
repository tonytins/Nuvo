import Testing
@testable import PageMake

// With FixedFonts, a character is 8 pixels wide at 16 and a line 19.2 tall. The body's content starts at 8, 8 and is
// 784 wide on an 800-pixel page. In `page`, the first node given is 2.

private func box(_ node: Int, in result: PageLayout) -> PageLayout.Box? {
    result.boxes.first { $0.node == node }
}

private func styled(_ css: String, parent: Int? = nil) -> Node {
    Node(name: "div", attributes: ["style": css], parent: parent)
}

private func place(_ node: Int, in result: PageLayout) -> [Float]? {
    box(node, in: result).map { [$0.x, $0.y, $0.width, $0.height] }
}

@Suite("Positioning")
struct PositionTests {
    @Test func anAbsoluteBoxIsPlacedInItsPositionedContainersPaddingBox() {
        let result = layout(page([
            styled("position: relative; margin: 0 0 0 100px; border: 2px solid; padding: 10px; height: 200px"),
            styled("position: absolute; top: 5px; left: 7px; width: 30px; height: 20px", parent: 0),
        ]))

        #expect(place(2, in: result) == [108, 8, 684, 224])
        #expect(place(3, in: result) == [117, 15, 30, 20])
    }

    @Test func anAbsoluteBoxWithNothingPositionedAroundItIsPlacedInThePage() {
        let result = layout(page([styled("margin: 50px"), styled("position: absolute; top: 5px; left: 7px; width: 30px; height: 20px", parent: 0)]))
        #expect(place(3, in: result) == [7, 5, 30, 20])
    }

    @Test func autoOffsetsKeepWhereItWouldHaveBeenAndItTakesNoRoom() {
        let result = layout(page([
            styled("height: 40px"),
            styled("position: absolute; width: 30px; height: 20px"),
            Node(name: "p", attributes: ["style": "margin: 0"]), Node(text: "a", parent: 2),
        ]))

        #expect(place(3, in: result) == [8, 48, 30, 20])
        #expect(box(4, in: result)?.y == 48)
    }

    @Test func rightAndBottomPlaceItFromTheFarSides() {
        let result = PageLayout(
            nodes: page([styled("position: fixed; right: 10px; bottom: 0; width: 30px; height: 20px")]),
            width: 800, viewportHeight: 600, fonts: FixedFonts()
        )
        #expect(place(2, in: result) == [760, 580, 30, 20])
    }

    @Test func anAutoWidthShrinksToItsContentOrStretchesBetweenLeftAndRight() {
        let shrunk = layout(page([styled("position: absolute; top: 0; left: 0"), Node(text: "abc def", parent: 0)]))
        let stretched = layout(page([styled("position: absolute; left: 100px; right: 50px"), Node(text: "a", parent: 0)]))
        let held = layout(page([styled("position: fixed; left: 0; width: 100%; max-width: 300px; min-width: 200px"), Node(text: "a", parent: 0)]))

        #expect(box(2, in: shrunk)?.width == 56)
        #expect(box(2, in: stretched).map { [$0.x, $0.width] } == [100, 650])
        #expect(box(2, in: held)?.width == 300)
    }

    @Test func aRelativeBlockMovesWithWhatsInItAndLeavesItsRoom() {
        let result = layout(page([
            Node(name: "p", attributes: ["style": "position: relative; top: 10px; left: -4px; margin: 0"]),
            Node(text: "a", parent: 0),
            Node(name: "p", attributes: ["style": "margin: 0"]), Node(text: "b", parent: 2),
        ]))

        #expect(box(2, in: result).map { [$0.x, $0.y] } == [4, 18])
        #expect(result.pieces.first { $0.node == 3 && $0.width > 0 }.map { [$0.x, $0.y] } == [4, 18])
        #expect(box(4, in: result)?.y == Float(8 + 19.2))
    }

    @Test func boxesInsideAnAbsoluteBoxArePlacedInIt() {
        let result = layout(page([
            styled("position: absolute; top: 100px; left: 100px; width: 200px; height: 200px"),
            styled("position: absolute; bottom: 10px; right: 10px; width: 20px; height: 20px", parent: 0),
        ]))

        #expect(place(3, in: result) == [270, 270, 20, 20])
    }

    @Test func layersAreDrawnByZIndexWithNegativesUnderThePage() {
        let result = layout(page([
            styled("position: absolute; z-index: 2; width: 10px; height: 10px"),
            styled("position: absolute; z-index: -1; width: 10px; height: 10px"),
            styled("position: absolute; width: 10px; height: 10px"),
            Node(name: "p"), Node(text: "a", parent: 3),
        ]))
        let order = result.layers.map { layer in result.boxes[layer.boxes].first.map(\.node) }

        #expect(order == [3, 0, 4, 2])
        #expect(result.layers.count == 4)
        // The page's text is in its own layer, which the boxes over it are drawn after.
        let text = result.pieces.firstIndex { $0.node == 6 }
        #expect(text.map { result.layers[1].pieces.contains($0) } == true)
    }

    @Test func thePageIsAsTallAsWhatsPlacedApart() {
        let result = layout(page([styled("position: absolute; top: 900px; width: 10px; height: 100px")]))
        #expect(result.height == 1000)
    }

    @Test func aMeasuredCellLeavesOutWhatsPlacedApart() {
        let result = layout(page([
            Node(name: "table"), Node(name: "tr", parent: 0), Node(name: "td", parent: 1), Node(text: "ab", parent: 2),
            styled("position: absolute; width: 500px; height: 10px", parent: 2),
        ]))

        let empty = layout(page([Node(name: "table"), Node(name: "tr", parent: 0), Node(name: "td", parent: 1), Node(text: "ab", parent: 2)]))
        #expect(box(4, in: result)?.width == box(4, in: empty)?.width)
        #expect(box(6, in: result)?.width == 500)
    }

    @Test func positionedBoxesNestedPastTheLimitAreLaidOutInTheFlow() {
        var nodes = [Node(name: "html"), Node(name: "body", parent: 0)]
        for _ in 0..<(Builder.maximumNesting + 10) {
            nodes.append(Node(name: "div", attributes: ["style": "position: absolute"], parent: nodes.count - 1))
        }
        nodes.append(Node(text: "deep", parent: nodes.count - 1))
        let result = layout(nodes)

        #expect(result.pieces.contains { $0.node == nodes.count - 1 && $0.width > 0 })
    }

    @Test func positionOverridesFloatAndAnInlineIsABlock() {
        let nodes = page([Node(name: "span", attributes: ["style": "position: absolute; float: left; top: 0; left: 0"]), Node(text: "a", parent: 0)])
        let style = box(2, in: layout(nodes))?.style

        // Its box is drawn with the style it's laid out with, as a block in a flow of its own.
        #expect(style?.floating == nil)
        #expect(style?.display == .block)
    }
}
