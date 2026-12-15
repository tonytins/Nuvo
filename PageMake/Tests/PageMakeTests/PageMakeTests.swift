import Foundation
import Testing
@testable import PageMake

typealias Node = RenderRequest.Node

// Every character half as wide as the text is tall, so widths are easy to work out: 8 pixels at 16.
/// Every character half an em wide, so widths are easy to work out (8 pixels at 16), and a line of text 1.2 ems
/// tall, as a browser's normal line height about is.
struct FixedFonts: Fonts {
    func advance(of scalar: Unicode.Scalar, in face: Face) -> Float { 0.5 }
    func metrics(of face: Face) -> FontMetrics { FontMetrics(ascent: 1.0, descent: 0.2) }
}

func layout(_ nodes: [Node], width: Float = 800, height: Float = 0, linked: [Int: String] = [:], colorScheme: ColorScheme = .light, images: [Int: ImageSize] = [:]) -> PageLayout {
    PageLayout(nodes: nodes, width: width, viewportHeight: height, linked: linked, colorScheme: colorScheme, images: images, fonts: FixedFonts())
}

/// html > body > the nodes given, whose parents count from body as 0.
func page(_ inside: [Node]) -> [Node] {
    [Node(name: "html"), Node(name: "body", parent: 0)]
        + inside.map { Node(name: $0.name, attributes: $0.attributes, text: $0.text, parent: ($0.parent ?? -1) + 2) }
}

@Suite("Requests")
struct RequestTests {
    func request(_ nodes: [Node], width: Float = 800, height: Float = 600, top: Float? = nil, output: String = "/tmp/x.png") -> RenderRequest {
        RenderRequest(nodes: nodes, width: width, top: top, height: height, output: output)
    }

    @Test func aGoodRequestPasses() throws {
        try request(page([Node(name: "p"), Node(text: "Hi", parent: 0)])).validate()
    }

    @Test func aParentMustComeFirst() {
        #expect(throws: RenderError.self) { try request([Node(name: "p", parent: 1), Node(name: "b")]).validate() }
        #expect(throws: RenderError.self) { try request([Node(name: "p", parent: 0)]).validate() }
    }

    @Test func textHoldsNothing() {
        #expect(throws: RenderError.self) { try request([Node(text: "a"), Node(text: "b", parent: 0)]).validate() }
    }

    @Test func aNodeIsAnElementOrText() {
        #expect(throws: RenderError.self) { try request([Node()]).validate() }
        #expect(throws: RenderError.self) { try request([Node(name: "p", text: "a")]).validate() }
    }

    @Test(arguments: [Float(0), -1, 9000, .infinity, .nan])
    func sizesMustBeDrawable(side: Float) {
        #expect(throws: RenderError.self) { try request([], width: side).validate() }
        #expect(throws: RenderError.self) { try request([], height: side).validate() }
    }

    @Test func theLookIsReadByNameAndMayBeLeftOut() throws {
        func read(_ field: String) throws -> RenderRequest {
            let line = #"{"nodes": [], "width": 1, "height": 1, "output": "/tmp/x.png"\#(field)}"#
            return try JSONDecoder().decode(RenderRequest.self, from: Data(line.utf8))
        }
        #expect(try read("").colorScheme == nil)
        #expect(try read(#", "colorScheme": "light""#).colorScheme == .light)
        #expect(try read(#", "colorScheme": "dark""#).colorScheme == .dark)
        #expect(throws: DecodingError.self) { try read(#", "colorScheme": "sepia""#) }
    }

    @Test func topCantBeNegative() {
        #expect(throws: RenderError.self) { try request([], top: -1).validate() }
    }

    @Test func imagesMustBeImgElementsWithFullPaths() throws {
        let nodes = page([Node(name: "img"), Node(name: "p")])
        func images(_ images: [String: String]) -> RenderRequest {
            RenderRequest(nodes: nodes, images: images, width: 800, height: 600, output: "/tmp/x.png")
        }
        try images(["2": "/site/logo.png"]).validate()
        try images(["2": "C:\\site\\logo.png"]).validate()
        #expect(throws: RenderError.self) { try images(["3": "/site/logo.png"]).validate() }
        #expect(throws: RenderError.self) { try images(["9": "/site/logo.png"]).validate() }
        #expect(throws: RenderError.self) { try images(["2": "logo.png"]).validate() }
    }

    @Test func backgroundImagesMustBeFullPaths() throws {
        func backgrounds(_ files: [String: String]) -> RenderRequest {
            RenderRequest(nodes: page([]), backgroundImages: files, width: 800, height: 600, output: "/tmp/x.png")
        }
        try backgrounds(["img/logo.png": "/site/img/logo.png"]).validate()
        try backgrounds(["logo.png": "C:\\site\\logo.png"]).validate()
        #expect(throws: RenderError.self) { try backgrounds(["logo.png": "logo.png"]).validate() }
    }

    @Test func itMustSayWhereToWrite() {
        #expect(throws: RenderError.self) { try request([], output: "").validate() }
    }
}

@Suite("Layout")
struct LayoutTests {
    @Test func wordsWrapBetweenThem() {
        // Body's content is 800 - 16 wide: 98 characters at 8 each. Four words of 30 and spaces: three fit.
        let word = String(repeating: "a", count: 30)
        let result = layout(page([Node(name: "p"), Node(text: "\(word) \(word) \(word) \(word)", parent: 0)]))

        #expect(result.pieces.count == 2)
        #expect(result.pieces[0].start == 0)
        #expect(result.pieces[0].end == 93)
        #expect(result.pieces[1].start == 93)
        #expect(result.pieces[1].end == 123)
        #expect(result.pieces[1].x == 8)
        #expect(result.pieces[1].y > result.pieces[0].y)
    }

    @Test func theSpaceAfterAWordThatWrapsIsKept() {
        // In a line six wide, "bbbb" wraps, and the space after it still moves the pen, so "bbbb c" fills the second.
        let result = layout(page([Node(name: "p"), Node(text: "aaaa bbbb c", parent: 0)]), width: 16 + 8 * 6)

        #expect(result.pieces.count == 2)
        #expect(result.pieces[1].start == 5)
        #expect(result.pieces[1].advances == [8, 8, 8, 8, 8, 8])
    }

    @Test func everyCharacterOfARunIsInExactlyOnePiece() {
        let text = "  One   two\n\tthree  "
        let result = layout(page([Node(name: "p"), Node(text: text, parent: 0)]), width: 60)
        let pieces = result.pieces.filter { $0.node == 3 }

        var next = 0
        for piece in pieces {
            #expect(piece.start == next)
            #expect(piece.advances.count == piece.end - piece.start)
            next = piece.end
        }
        #expect(next == text.utf16.count)
    }

    @Test func whitespaceCollapsesToOneSpace() {
        let result = layout(page([Node(name: "p"), Node(text: "  a  \n b", parent: 0)]))
        let piece = try! #require(result.pieces.first)

        #expect(piece.advances == [0, 0, 8, 8, 0, 0, 0, 8])
        #expect(piece.x == 8)
    }

    @Test func whitespaceCollapsesAcrossElements() {
        let result = layout(page([Node(name: "p"), Node(text: "a ", parent: 0), Node(name: "b", parent: 0), Node(text: " b", parent: 2)]))
        let inBold = try! #require(result.pieces.first { $0.node == 5 })

        #expect(inBold.advances == [0, 8])
    }

    @Test func aWordSplitAcrossElementsIsntBrokenBetweenThem() {
        // "aaaa" fits on the first line; "bb<b>cc</b>" doesn't fit after it, so all of it moves down.
        let result = layout(page([
            Node(name: "p"), Node(text: "aaaa bb", parent: 0), Node(name: "b", parent: 0), Node(text: "cc", parent: 2),
        ]), width: 16 + 8 * 7)
        let bold = try! #require(result.pieces.first { $0.node == 5 })
        let before = result.pieces.filter { $0.node == 3 }

        #expect(before.count == 2)
        #expect(before[1].start == 5)
        #expect(bold.y == before[1].y)
    }

    @Test func marginsBetweenParagraphsCollapse() {
        let result = layout(page([Node(name: "p"), Node(text: "a", parent: 0), Node(name: "p"), Node(text: "b", parent: 2)]))
        let first = try! #require(result.boxes.first { $0.node == 2 })
        let second = try! #require(result.boxes.first { $0.node == 4 })

        // Body's 8 and the paragraph's 16 collapse to 16; between paragraphs, 16 and 16 to 16.
        #expect(first.y == 16)
        #expect(second.y == first.y + first.height + 16)
    }

    @Test func headingsAreLarger() {
        let result = layout(page([Node(name: "h1"), Node(text: "Hi", parent: 0)]))
        let piece = try! #require(result.pieces.first)

        #expect(piece.advances == [16, 16])
        #expect(piece.height == 32 * 1.2)
    }

    @Test func theHeadIsntDrawn() {
        let nodes: [Node] = [
            Node(name: "html"), Node(name: "head", parent: 0), Node(name: "title", parent: 1), Node(text: "Title", parent: 2),
            Node(name: "body", parent: 0), Node(text: "Body", parent: 4),
        ]
        let result = layout(nodes)

        #expect(result.pieces.map(\.node) == [5])
        #expect(!result.boxes.contains { $0.node == 1 || $0.node == 2 })
    }

    @Test func anInlineElementHasABoxOnEachLine() {
        let result = layout(page([
            Node(name: "p"), Node(name: "a", parent: 0), Node(text: "aaaa bbbb", parent: 1),
        ]), width: 16 + 8 * 6)
        let boxes = result.boxes.filter { $0.node == 3 }

        #expect(boxes.count == 2)
        #expect(boxes[0].y < boxes[1].y)
    }

    @Test func aLineBreakEndsTheLine() {
        let result = layout(page([Node(name: "p"), Node(text: "a", parent: 0), Node(name: "br", parent: 0), Node(text: "b", parent: 0)]))
        let a = try! #require(result.pieces.first { $0.node == 3 })
        let b = try! #require(result.pieces.first { $0.node == 5 })

        #expect(b.y == a.y + a.height)
        #expect(b.x == a.x)
    }

    @Test func aSurrogatePairMovesThePenOnce() {
        let result = layout(page([Node(name: "p"), Node(text: "a😀b", parent: 0)]))
        let piece = try! #require(result.pieces.first)

        #expect(piece.advances == [8, 8, 0, 8])
    }

    @Test func aPageNestedThousandsDeepIsLaidOut() {
        var nodes = [Node(name: "html"), Node(name: "body", parent: 0)]
        for depth in 0..<20_000 {
            nodes.append(Node(name: depth.isMultiple(of: 2) ? "div" : "b", parent: nodes.count - 1))
        }
        nodes.append(Node(text: "deep", parent: nodes.count - 1))
        let result = layout(nodes)

        #expect(result.pieces.count == 1)
    }

    @Test func thePageIsAsTallAsItsContentAndMargins() {
        let result = layout(page([Node(name: "p"), Node(text: "a", parent: 0)]))

        let expected: Float = 16 + 16 * 1.2 + 16
        #expect(result.height == expected)
    }
}

@Suite("Map")
struct MapTests {
    @Test func onlyPiecesInThePictureKeepTheirAdvances() {
        var result = layout(page([
            Node(name: "p"), Node(text: "first", parent: 0), Node(name: "p"), Node(text: "second", parent: 2),
        ]))
        let second = try! #require(result.pieces.first { $0.node == 5 })

        result.keepAdvances(from: 0, to: second.y)

        #expect(result.pieces.first { $0.node == 3 }?.advances.count == 5)
        #expect(result.pieces.first { $0.node == 5 }?.advances.isEmpty == true)
    }
}
