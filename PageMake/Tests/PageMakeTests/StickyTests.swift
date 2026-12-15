import Foundation
import Testing
@testable import PageMake

// With FixedFonts, a line is 19.2 tall. The body's content starts at 8, 8 and is 784 wide. In `page`, the first node
// given is 2. Each page shows 400 pixels. Where boxes go was compared with Firefox.

private func styled(_ css: String, parent: Int? = nil) -> Node {
    Node(name: "div", attributes: ["style": css], parent: parent)
}

private func scrolled(_ nodes: [Node], to top: Float, covered: Float = 0) -> PageLayout {
    PageLayout(nodes: page(nodes), width: 800, viewportHeight: 400, scrolled: top, coveredTop: covered, fonts: FixedFonts())
}

private func top(of node: Int, in result: PageLayout) -> Float? {
    result.boxes.first { $0.node == node }?.y
}

@Suite("Sticky boxes")
struct StickyTests {
    // A block 300 tall from 8, holding something 20 tall, then a header 40 tall at 28, then a page 1000 tall.
    private func header(_ css: String = "top: 0", in holder: String = "") -> [Node] {
        [styled("height: 300px; \(holder)"), styled("height: 20px", parent: 0), styled("position: sticky; height: 40px; \(css)", parent: 0),
         styled("height: 1000px")]
    }

    @Test(arguments: [
        // Where the page is scrolled to, and where the header is.
        (Float(0), Float(28)), (28, 28), (100, 100), (268, 268), (290, 268), (900, 268),
    ])
    func aHeaderStaysAtTheTopAsFarAsItsBlockGoes(scroll: Float, y: Float) {
        #expect(top(of: 4, in: scrolled(header(), to: scroll)) == y)
    }

    @Test func itStopsBelowItsTopAndWhatCoversThePicture() {
        #expect(top(of: 4, in: scrolled(header("top: 10px"), to: 100)) == 110)
        #expect(top(of: 4, in: scrolled(header("top: 10%"), to: 100)) == 140)
        #expect(top(of: 4, in: scrolled(header(), to: 100, covered: 52)) == 152)
        // Uncovered at the page's top, it's where the flow has it.
        #expect(top(of: 4, in: scrolled(header(), to: 0, covered: 10)) == 28)
    }

    @Test func itKeepsItsMarginsAndItsBlocksPaddingInside() {
        let result = scrolled(header("top: 0; margin-bottom: 7px", in: "padding: 5px; border: 1px solid"), to: 900)
        #expect(top(of: 4, in: result) == 267)
    }

    @Test func itKeepsItsRoomAndDoesntMoveWithoutAnOffset() {
        let nodes = [styled("position: sticky; height: 40px"), styled("height: 900px")]
        let result = scrolled(nodes, to: 200)
        #expect(top(of: 2, in: result) == 8)
        #expect(top(of: 3, in: result) == 48)
        #expect(top(of: 3, in: scrolled([styled("position: sticky; top: 0; height: 40px"), styled("height: 900px")], to: 200)) == 48)
    }

    @Test(arguments: [(Float(0), Float(363)), (500, 863), (800, 1028)])
    func oneAtTheBottomStaysThereAsFarAsItsBlockGoes(scroll: Float, y: Float) {
        // 1000 of content, then the bar at 1028 after the block's 20 of padding.
        let nodes = [styled("padding-top: 20px"), styled("height: 1000px", parent: 0), styled("position: sticky; bottom: 7px; height: 30px", parent: 0), styled("height: 900px")]
        #expect(top(of: 4, in: scrolled(nodes, to: scroll)) == y)
    }

    @Test func oneAtTheBottomDoesntLeaveTheTopOfItsBlock() {
        let nodes = [styled("height: 600px"), styled("padding-top: 20px"), styled("height: 500px", parent: 1), styled("position: sticky; bottom: 0; height: 30px", parent: 1)]
        #expect(top(of: 5, in: scrolled(nodes, to: 0)) == 628)
        #expect(top(of: 5, in: scrolled(nodes, to: 300)) == 670)
    }

    @Test func whatsInItGoesWithIt() {
        let nodes = [
            styled("height: 900px"), styled("position: sticky; top: 0; height: 60px", parent: 0), Node(text: "menu", parent: 1),
            styled("position: absolute; right: 0; bottom: 0; width: 10px; height: 10px", parent: 1),
            styled("float: left; width: 10px; height: 10px", parent: 1),
        ]
        let result = scrolled(nodes, to: 200)
        #expect(result.pieces.first { $0.node == 4 }?.y == 200)
        #expect(top(of: 5, in: result) == 250)
        #expect(result.boxes.first { $0.node == 5 }?.x == 782)
        // Met partway through the line, it's under it.
        #expect(top(of: 6, in: result) == 219.2)
    }

    @Test func floatsAndFlexItemsStickToo() {
        let float = [styled("height: 900px"), styled("position: sticky; top: 5px; float: left; width: 90px; height: 50px; margin: 3px", parent: 0)]
        #expect(top(of: 3, in: scrolled(float, to: 0)) == 11)
        #expect(top(of: 3, in: scrolled(float, to: 200)) == 205)
        #expect(top(of: 3, in: scrolled(float, to: 2000)) == 855)

        for direction in ["row", "column"] {
            let item = [styled("display: flex; flex-direction: \(direction); height: 900px"), styled("position: sticky; top: 5px; height: 50px", parent: 0)]
            #expect(top(of: 3, in: scrolled(item, to: 200)) == 205)
            #expect(top(of: 3, in: scrolled(item, to: 2000)) == 858)
        }
        // One as tall as its row has nowhere to go.
        let stretched = [styled("display: flex; height: 900px"), styled("position: sticky; top: 5px", parent: 0)]
        #expect(top(of: 3, in: scrolled(stretched, to: 200)) == 8)
    }

    // MARK: Layers

    @Test func itsDrawnOverThePageAndWhatsPlacedInItOverThat() {
        let nodes = [
            styled("position: sticky; top: 0; z-index: 3; height: 20px"),
            styled("position: absolute; top: 0; width: 5px; height: 5px", parent: 0),
            styled("position: absolute; z-index: 2; top: 0; width: 5px; height: 5px"), styled("height: 900px"),
        ]
        let result = scrolled(nodes, to: 100)
        #expect(result.layers.map { layer in result.boxes[layer.boxes].first?.node } == [0, 4, 2, 3])
    }

    @Test func aBoxWithoutAZIndexLetsWhatsInItGoOverOthers() {
        func order(_ css: String) -> [Int?] {
            let result = layout(page([
                styled("position: absolute; \(css); width: 9px; height: 9px"),
                styled("position: absolute; z-index: 5; width: 5px; height: 5px", parent: 0),
                styled("position: absolute; z-index: 2; width: 5px; height: 5px"),
            ]))
            return result.layers.map { layer in result.boxes[layer.boxes].first?.node }
        }
        #expect(order("top: 0") == [0, 2, 4, 3])
        #expect(order("z-index: 1") == [0, 2, 3, 4])
    }

    @Test func theMapSaysWhatsOverWhatAndWhatSticks() throws {
        func map(_ nodes: [Node]) throws -> [String: Any] {
            try #require(try JSONSerialization.jsonObject(with: JSONEncoder().encode(scrolled(nodes, to: 100))) as? [String: Any])
        }
        #expect(try map([Node(name: "p"), Node(text: "a", parent: 0)])["layers"] == nil)

        let layers = try #require(try map(header("top: 10px"))["layers"] as? [[String: Any]])
        #expect(layers.count == 2)
        #expect(layers[0]["boxes"] as? [Int] == [0, 5])
        #expect(layers[0]["sticky"] == nil)
        #expect(layers[1]["boxes"] as? [Int] == [5, 6])
        #expect(layers[1]["pieces"] as? [Int] == [0, 0])
        #expect(layers[1]["sticky"] as? [String: Double] == ["y": 28, "top": 10])
    }

    // MARK: Pages nobody controls

    @Test func stickyBoxesNestedThousandsDeepAreStillLaidOut() {
        var nodes = [Node(name: "html"), Node(name: "body", parent: 0)]
        for _ in 0..<5000 {
            nodes.append(Node(name: "div", attributes: ["style": "position: sticky; top: 0"], parent: nodes.count - 1))
        }
        nodes.append(Node(text: "deep", parent: nodes.count - 1))
        let result = PageLayout(nodes: nodes, width: 800, viewportHeight: 400, scrolled: 5, fonts: FixedFonts())

        #expect(result.pieces.contains { $0.node == nodes.count - 1 && $0.width > 0 })
        #expect(result.layers.count == Flow.maximumSticky + 1)
    }

    @Test func absurdOffsetsStayFinite() {
        let huge = String(repeating: "9", count: 38)
        for css in ["top: \(huge)px", "top: -\(huge)px", "bottom: \(huge)px; top: \(huge)%", "top: 0; margin: -\(huge)px 0"] {
            #expect(scrolled(header(css), to: 100).boxes.allSatisfy { $0.y.isFinite })
        }
    }

    @Test func coveredTopMustMakeSense() throws {
        func request(_ covered: Float) -> RenderRequest {
            RenderRequest(nodes: [], width: 1, coveredTop: covered, height: 1, output: "/tmp/x.png")
        }
        try request(52).validate()
        #expect(throws: RenderError.self) { try request(-1).validate() }
        #expect(throws: RenderError.self) { try request(.nan).validate() }
    }
}
