import Testing
@testable import PageMake

// With FixedFonts, a character is 8 pixels wide at 16. The body's content starts at 8, 8 and is 784 wide on an
// 800-pixel page. In `page`, the first node given is 2.

private func pieces(of node: Int, in result: PageLayout) -> [PageLayout.Piece] {
    result.pieces.filter { $0.node == node && $0.width > 0 }
}

private func link(_ css: String) -> Node {
    Node(name: "a", attributes: ["style": css])
}

@Suite("Inline sides and shadows")
struct InlineSideAndShadowTests {
    @Test func anInlineElementsPaddingBordersAndMarginsTakeRoomEachSide() {
        let result = layout(page([
            link("padding: 8px 15px"), Node(text: "Home", parent: 0),
            Node(name: "a", attributes: ["style": "margin-left: 5px; border-left: 2px solid"]), Node(text: "About", parent: 2),
        ]))

        #expect(pieces(of: 3, in: result).first?.x == Float(8 + 15))
        #expect(pieces(of: 5, in: result).first?.x == Float(8 + 15 + 32 + 15 + 5 + 2))
    }

    @Test func theRoomAfterAWordStaysWithIt() {
        // "ab" then 20 pixels of padding: the word and its padding don't fit beside "x"s filling the line, so both
        // go to the next line.
        let filler = String(repeating: "x", count: 95)
        let result = layout(page([
            Node(name: "p", attributes: ["style": "margin: 0"]),
            Node(text: "\(filler) ", parent: 0),
            Node(name: "span", attributes: ["style": "padding-right: 20px"], parent: 0), Node(text: "ab", parent: 2),
        ]))
        let word = try! #require(pieces(of: 5, in: result).first)

        #expect(word.x == 8)
        #expect(word.y > 8)
    }

    @Test func rightAlignedTextEndsAfterItsPadding() {
        let result = layout(page([
            Node(name: "p", attributes: ["style": "margin: 0; text-align: right"]),
            Node(name: "a", attributes: ["style": "padding: 0 15px"], parent: 0), Node(text: "ab", parent: 1),
        ]))

        #expect(pieces(of: 4, in: result).first?.x == Float(8 + 784 - 15 - 16))
    }

    @Test func anEmptyInlineStillTakesItsRoom() {
        let result = layout(page([Node(name: "span", attributes: ["style": "padding-left: 10px"]), Node(text: "x")]))
        #expect(pieces(of: 3, in: result).first?.x == 18)
    }

    @Test func anInlineBackgroundCoversItsPadding() {
        let result = layout(page([link("padding: 4px 15px; background: red"), Node(text: "ab", parent: 0)]))
        let box = try! #require(result.boxes.first { $0.node == 2 })
        let text = try! #require(pieces(of: 3, in: result).first)

        #expect(box.x == text.x - 15)
        #expect(box.width == 16 + 30)
        #expect(box.y == text.textTop - 4)
    }

    @Test func boxShadowsAreReadInOrderAndInsetOnesLeftOut() {
        let nodes = page([Node(name: "div", attributes: [
            "style": "color: blue; box-shadow: 0 4px 8px 0 rgba(0,0,0,.2), 0 6px 20px 0 rgba(0,0,0,.19), inset 1px 1px red, 2px 3px",
        ])])
        let shadows = layout(nodes).boxes.first { $0.node == 2 }?.style.shadows ?? []

        #expect(shadows.count == 3)
        #expect(shadows.first == Style.Shadow(x: 0, y: 4, blur: 8, spread: 0, color: Color(red: 0, green: 0, blue: 0, alpha: 51)))
        #expect(shadows.last == Style.Shadow(x: 2, y: 3, blur: 0, spread: 0, color: Color(red: 0, green: 0, blue: 255)))
        #expect(Cascade.shadows("none", em: 16, current: .black).isEmpty)
        #expect(Cascade.shadows("4px", em: 16, current: .black).isEmpty)
    }

    @Test func aBlurredShadowFadesOutwardToNothing() {
        let shadow = Style.Shadow(x: 0, y: 0, blur: 20, spread: 2, color: Color(red: 0, green: 0, blue: 0, alpha: 128))
        let layers = Renderer.shadowLayers(shadow)
        // Where every layer covers, the shadow is about as dark as its color; at its outer edge, almost clear.
        let inside = 1 - layers.reduce(Float(1)) { $0 * (1 - $1.alpha) }

        #expect(layers.count == 16)
        #expect(layers.first?.grow == 22)
        #expect(layers.map(\.grow) == layers.map(\.grow).sorted(by: >))
        #expect(abs(inside - 128 / 255) < 0.02)
        #expect((layers.first?.alpha ?? 1) < 0.02)
    }

    @Test func aShadowWithoutBlurIsOneLayer() {
        let shadow = Style.Shadow(x: 2, y: 3, blur: 0, spread: 1, color: Color(red: 0, green: 0, blue: 0, alpha: 255))
        #expect(Renderer.shadowLayers(shadow).map { [$0.grow, $0.alpha] } == [[1, 1]])
    }
}
