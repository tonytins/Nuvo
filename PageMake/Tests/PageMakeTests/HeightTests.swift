import Testing
@testable import PageMake

// With FixedFonts, a line is 19.2 tall, and the body's content starts at 8, 8. In `page`, the first node given is 2.

private func box(_ node: Int, in result: PageLayout) -> PageLayout.Box? {
    result.boxes.first { $0.node == node }
}

private func styled(_ css: String, parent: Int? = nil) -> Node {
    Node(name: "div", attributes: ["style": css], parent: parent)
}

@Suite("Heights")
struct HeightTests {
    @Test(arguments: [
        ("50vh", Float(300)), ("50dvh", 300), ("10vw", 80), ("10vmin", 60), ("10vmax", 80), ("1.5VH", 9),
    ])
    func viewportUnitsAreSharesOfWhatShows(text: String, pixels: Float) {
        #expect(Length.parse(text, em: 16, viewport: Viewport(width: 800, height: 600)) == .px(pixels))
    }

    @Test func aViewportUnitNeedsAViewportAndAFiniteSize() {
        #expect(Length.parse("50vh", em: 16) == nil)
        #expect(Length.parse(String(repeating: "9", count: 38) + "vh", em: 16, viewport: Viewport(width: 800, height: 600)) == nil)
    }

    @Test func viewportUnitsReachTheLayout() {
        let result = layout(page([styled("margin-top: 10vh; width: 50vw; height: 25vh; border-bottom: 1vh solid")]), height: 400)
        #expect(box(2, in: result).map { [$0.y, $0.width, $0.height] } == [40, 400, 104])
    }

    @Test func aBlockIsAtLeastItsMinimumHeight() {
        let result = layout(page([styled("min-height: 100px; padding: 5px"), Node(text: "a", parent: 0), styled("height: 10px")]))
        #expect(box(2, in: result)?.height == 110)
        #expect(box(4, in: result)?.y == 118)
    }

    @Test func aTallerBlockIsLeftAsItIs() {
        // 51.2 tall, of which the paragraph's bottom margin, 16, is kept in by the padding.
        let plain = layout(page([styled("padding: 5px"), Node(name: "p", parent: 0), Node(text: "a", parent: 1), styled("")]))
        let held = layout(page([styled("padding: 5px; min-height: 40px"), Node(name: "p", parent: 0), Node(text: "a", parent: 1), styled("")]))
        #expect(plain.boxes.map(\.y) == held.boxes.map(\.y))
        #expect(plain.boxes.map(\.height) == held.boxes.map(\.height))
    }

    @Test func anEmptyBlockAndOneWithASmallerHeightAreHeldToo() {
        let result = layout(page([styled("min-height: 30px"), styled("height: 10px; min-height: 40px"), styled("height: 5px")]))
        #expect(box(2, in: result).map { [$0.y, $0.height] } == [8, 30])
        #expect(box(3, in: result).map { [$0.y, $0.height] } == [38, 40])
        #expect(box(4, in: result)?.y == 78)
    }

    @Test func aMinimumWithNoPixelsHoldsNothing() {
        let result = layout(page([styled("min-height: 100%"), Node(text: "a", parent: 0)]))
        #expect(box(2, in: result)?.height == 19.2)
    }

    @Test func aFooterPlacedAtTheBottomIsUnderTheMinimumHeight() {
        let result = layout(page([
            styled("position: relative"), styled("min-height: 100vh", parent: 0), Node(text: "a", parent: 1),
            styled("position: absolute; bottom: 0; height: 20px; width: 100%", parent: 0),
        ]), height: 500)
        #expect(box(5, in: result).map { [$0.y, $0.height] } == [488, 20])
    }

    @Test func anImageKeepsItsShapeWithinItsMaximumHeight() {
        let image = Node(name: "img", attributes: ["style": "max-height: 50px"])
        let picture = layout(page([image]), images: [2: ImageSize(width: 200, height: 100)]).pictures.first
        #expect(picture.map { [$0.width, $0.height] } == [100, 50])
    }
}
