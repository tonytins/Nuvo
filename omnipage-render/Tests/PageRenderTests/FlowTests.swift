import Testing
@testable import PageRender

// With FixedFonts, a character is 8 pixels wide at 16, 6.5 in `<pre>`'s 13-pixel monospace, and a line 19.2 tall.
// The body's content starts at 8 and is 784 wide on an 800-pixel page.

private func box(_ node: Int, in result: PageLayout) -> PageLayout.Box? {
    result.boxes.first { $0.node == node }
}

private func pieces(of node: Int, in result: PageLayout) -> [PageLayout.Piece] {
    result.pieces.filter { $0.node == node && $0.width > 0 }
}

/// Where something `width` wide starts when it's centred in the body.
private func centred(_ width: Float) -> Float {
    8 + (784 - width) / 2
}

private func near(_ a: Float, _ b: Float) -> Bool {
    abs(a - b) < 0.01
}

@Suite("Alignment and whitespace")
struct AlignmentTests {
    @Test func centredTextSharesTheRoomEachSide() {
        let result = layout(page([Node(name: "p", attributes: ["style": "text-align: center"]), Node(text: "abcd", parent: 0)]))
        #expect(pieces(of: 3, in: result).first?.x == centred(32))
    }

    @Test func rightAlignedTextEndsAtTheSideWithoutItsTrailingSpace() {
        let result = layout(page([Node(name: "p", attributes: ["align": "right"]), Node(text: "ab ", parent: 0)]))
        let end: Float = 8 + 784 - 16
        #expect(pieces(of: 3, in: result).first?.x == end)
    }

    @Test func centreMovesBlocksWithTheirText() {
        let result = layout(page([Node(name: "center"), Node(name: "div", attributes: ["style": "width: 100px"], parent: 0)]))
        #expect(box(3, in: result)?.x == centred(100))
    }

    @Test func aParagraphsAlignMovesOnlyItsText() {
        let nodes = page([Node(name: "p", attributes: ["align": "center"]), Node(name: "div", attributes: ["style": "width: 100px"], parent: 0)])
        #expect(box(3, in: layout(nodes))?.x == 8)
    }

    @Test func preformattedTextKeepsItsSpacesAndNewlines() throws {
        let result = layout(page([Node(name: "pre"), Node(text: "a  b\nc", parent: 0)]))
        let drawn = pieces(of: 3, in: result)

        #expect(drawn.count == 2)
        let first = try #require(drawn.first)
        #expect(first.start == 0)
        #expect(first.width == 4 * 6.5)
        #expect(drawn[1].start == 5)
        #expect(drawn[1].y > first.y)
    }

    @Test func theNewlineRightAfterPresStartTagIsDropped() {
        let result = layout(page([Node(name: "pre"), Node(text: "\r\nab", parent: 0)]))
        let first = result.pieces.first { $0.node == 3 && $0.width > 0 }

        #expect(first?.y == box(2, in: result)?.y)
        // The newline is still in the map, taking no room.
        #expect(first?.advances.prefix(3) == [0, 0, 6.5])
    }

    @Test func aTabMovesToTheNextStopOfEightSpaces() {
        let result = layout(page([Node(name: "pre"), Node(text: "a\tb", parent: 0)]))
        #expect(pieces(of: 3, in: result).first?.advances == [6.5, 6.5 * 7, 6.5])
    }

    @Test func noWrapKeepsALineWhole() {
        let word = String(repeating: "a", count: 30)
        let nodes = page([Node(name: "p", attributes: ["style": "white-space: nowrap"]), Node(text: "\(word) \(word) \(word) \(word)", parent: 0)])
        #expect(pieces(of: 3, in: layout(nodes)).count == 1)
    }
}

@Suite("Lists")
struct ListTests {
    private func kinds(_ result: PageLayout) -> [PageLayout.Marker.Kind] {
        result.markers.map(\.kind)
    }

    @Test func itemsAreNumberedFromTheListsStart() {
        let nodes = page([
            Node(name: "ol", attributes: ["start": "3"]),
            Node(name: "li", parent: 0), Node(text: "a", parent: 1),
            Node(name: "li", parent: 0), Node(text: "b", parent: 0 + 3),
        ])
        #expect(kinds(layout(nodes)) == [.text("3."), .text("4.")])
    }

    @Test func aValueRestartsTheCountAndAReversedListCountsDown() {
        let valued = page([
            Node(name: "ol"),
            Node(name: "li", parent: 0), Node(text: "a", parent: 1),
            Node(name: "li", attributes: ["value": "10"], parent: 0), Node(text: "b", parent: 3),
            Node(name: "li", parent: 0), Node(text: "c", parent: 5),
        ])
        #expect(kinds(layout(valued)) == [.text("1."), .text("10."), .text("11.")])

        let reversed = page([
            Node(name: "ol", attributes: ["reversed": ""]),
            Node(name: "li", parent: 0), Node(text: "a", parent: 1),
            Node(name: "li", parent: 0), Node(text: "b", parent: 3),
        ])
        #expect(kinds(layout(reversed)) == [.text("2."), .text("1.")])
    }

    @Test(arguments: [
        (1, Style.ListStyle.lowerAlpha, "a"), (28, .lowerAlpha, "ab"), (27, .upperAlpha, "AA"), (0, .lowerAlpha, "0"),
        (4, .upperRoman, "IV"), (1994, .lowerRoman, "mcmxciv"), (4000, .lowerRoman, "4000"), (-2, .decimal, "-2"),
    ])
    func numbersAreWrittenAsTheirStyleSays(number: Int, style: Style.ListStyle, written: String) {
        #expect(Builder.format(number, as: style) == written)
    }

    @Test func typeAttributesPickTheMarker() {
        let nodes = page([
            Node(name: "ol", attributes: ["type": "A"]), Node(name: "li", parent: 0), Node(text: "a", parent: 1),
            Node(name: "ul", attributes: ["type": "square"]), Node(name: "li", parent: 3), Node(text: "b", parent: 4),
        ])
        #expect(kinds(layout(nodes)) == [.text("A."), .square])
    }

    @Test func bulletsChangeWithNesting() {
        let nodes = page([
            Node(name: "ul"), Node(name: "li", parent: 0), Node(text: "a", parent: 1),
            Node(name: "ul", parent: 1), Node(name: "li", parent: 3), Node(text: "b", parent: 4),
            Node(name: "ul", parent: 4), Node(name: "li", parent: 6), Node(text: "c", parent: 7),
        ])
        // The outer item's text comes first, so its marker is on the first line; the others on theirs.
        #expect(kinds(layout(nodes)) == [.disc, .circle, .square])
    }

    @Test func aMarkerSitsOnItsItemsFirstLineToTheLeft() throws {
        let result = layout(page([Node(name: "ul"), Node(name: "li", parent: 0), Node(text: "a", parent: 1)]))
        let marker = try #require(result.markers.first)
        let text = try #require(pieces(of: 4, in: result).first)

        #expect(marker.textTop == text.textTop)
        #expect(marker.x < text.x)
    }

    @Test func noneHasNoMarker() {
        let nodes = page([Node(name: "ul", attributes: ["style": "list-style: none"]), Node(name: "li", parent: 0), Node(text: "a", parent: 1)])
        #expect(layout(nodes).markers.isEmpty)
    }

    @Test func anEmptyItemStillShowsItsMarkerOnALine() {
        let result = layout(page([Node(name: "ul"), Node(name: "li", parent: 0)]))
        #expect(result.markers.count == 1)
        #expect((box(3, in: result)?.height ?? 0) > 0)
    }
}

@Suite("Images")
struct ImageTests {
    @Test func anImageTakesItsOwnSizeWithItsBottomOnTheBaseline() throws {
        let result = layout(page([Node(name: "p"), Node(name: "img", parent: 0)]), images: [3: ImageSize(width: 40, height: 30)])
        let picture = try #require(result.pictures.first)
        let paragraph = try #require(box(2, in: result))

        #expect(picture.width == 40)
        #expect(picture.height == 30)
        #expect(picture.y == paragraph.y)
        // 30 above the baseline, the strut's 3.2 below.
        #expect(near(paragraph.height, 33.2))
        #expect(box(3, in: result)?.width == 40)
    }

    @Test func oneSideGivenKeepsTheImagesShape() {
        let nodes = page([Node(name: "img", attributes: ["width": "20"])])
        let picture = layout(nodes, images: [2: ImageSize(width: 40, height: 30)]).pictures.first
        #expect(picture?.width == 20)
        #expect(picture?.height == 15)
    }

    @Test func maxWidthHoldsAnImageBackInShape() {
        let nodes = page([Node(name: "img", attributes: ["style": "max-width: 100%"])])
        let picture = layout(nodes, width: 116, images: [2: ImageSize(width: 200, height: 100)]).pictures.first
        #expect(picture?.width == 100)
        #expect(picture?.height == 50)
    }

    @Test func anImageThatCantBeReadIsAPlaceholderOfTheSizeAsked() {
        #expect(layout(page([Node(name: "img")])).pictures.first?.width == Builder.placeholderSide)
        let sized = layout(page([Node(name: "img", attributes: ["width": "50", "height": "20"])])).pictures.first
        #expect(sized?.width == 50)
        #expect(sized?.height == 20)
    }

    @Test func anImageInACentredParagraphIsCentred() {
        let nodes = page([Node(name: "p", attributes: ["align": "center"]), Node(name: "img", parent: 0)])
        let picture = layout(nodes, images: [3: ImageSize(width: 40, height: 30)]).pictures.first
        #expect(picture?.x == centred(40))
    }

    @Test func aBorderGoesAroundAnImage() {
        let nodes = page([Node(name: "img", attributes: ["border": "2"])])
        let result = layout(nodes, images: [2: ImageSize(width: 40, height: 30)])
        #expect(box(2, in: result)?.width == 44)
        #expect(result.pictures.first?.x == 10)
    }
}

@Suite("Image files")
struct ImageFileTests {
    private func padded(_ bytes: [UInt8], to count: Int = 40) -> [UInt8] {
        bytes + [UInt8](repeating: 0, count: max(0, count - bytes.count))
    }

    @Test func aPNGsSizeIsInItsHeader() {
        var bytes = padded([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13] + Array("IHDR".utf8))
        bytes[16...23] = [0, 0, 1, 0x2C, 0, 0, 0, 0xC8]
        #expect(ImageFile.read(bytes) == ImageFile(kind: .png, width: 300, height: 200))
        #expect(ImageFile.read(bytes)?.decoderType == ".png")
    }

    @Test func aGIFsAndABMPsToo() {
        #expect(ImageFile.read(padded(Array("GIF89a".utf8) + [0x10, 0, 0x08, 0])) == ImageFile(kind: .gif, width: 16, height: 8))
        // A bitmap stored top row first has a negative height.
        var bitmap = padded(Array("BM".utf8))
        bitmap[14] = 40
        bitmap[18...21] = [5, 0, 0, 0]
        bitmap[22...25] = [0xFD, 0xFF, 0xFF, 0xFF]
        #expect(ImageFile.read(bitmap) == ImageFile(kind: .bmp, width: 5, height: 3))
    }

    @Test func aJPEGsSizeIsFoundPastItsOtherSegments() throws {
        let app0: [UInt8] = [0xFF, 0xE0, 0, 4, 0, 0]
        let frame: [UInt8] = [0xFF, 0xC0, 0, 11, 8, 0, 0x64, 0, 0x96, 3, 0, 0, 0]
        let file = try #require(ImageFile.read([0xFF, 0xD8] + app0 + frame))
        #expect(file == ImageFile(kind: .jpeg, width: 150, height: 100))
        // raylib is built without JPEG, so it's drawn as a placeholder of the right size.
        #expect(file.decoderType == nil)
    }

    @Test(arguments: [
        [UInt8](), Array("not an image at all".utf8), [0x89, 0x50, 0x4E, 0x47], [0xFF, 0xD8, 0xFF, 0xE0, 0, 1],
        [0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF], Array("GIF89a".utf8) + [0, 0, 0, 0],
    ])
    func whatIsntAnImageOrIsCutShortIsntRead(bytes: [UInt8]) {
        #expect(ImageFile.read(bytes) == nil)
    }
}

@Suite("Tables")
struct TableTests {
    /// A table of rows of cells with the texts given, its attributes `attributes`, inside the body.
    private func table(_ rows: [[String]], attributes: [String: String]? = nil, cells: [String: String]? = nil) -> [Node] {
        var inside = [Node(name: "table", attributes: attributes)]
        for row in rows {
            inside.append(Node(name: "tr", parent: 0))
            let tr = inside.count - 1
            for text in row {
                inside.append(Node(name: "td", attributes: cells, parent: tr))
                inside.append(Node(text: text, parent: inside.count - 1))
            }
        }
        return page(inside)
    }

    @Test func columnsAreAsWideAsTheirWidestContent() throws {
        // td's padding is 1, the spacing 2: "aaaa" needs 34, "bb" 18, and the table 34 + 18 + 3 spacings.
        let result = layout(table([["aaaa", "bb"]]))
        let first = try #require(box(4, in: result))
        let second = try #require(box(6, in: result))

        #expect(box(2, in: result)?.width == 58)
        #expect(first.x == 10)
        #expect(first.width == 34)
        #expect(second.x == 46)
        #expect(second.width == 18)
        #expect(pieces(of: 5, in: result).first?.x == 11)
        #expect(near(box(2, in: result)?.height ?? 0, 2 + 21.2 + 2))
    }

    @Test func aTableTooWideForItsPlaceWrapsItsCells() throws {
        // 60 wide: the columns get their narrowest, 34 and 18, and a share of the 2 left over.
        let result = layout(table([["aaaa bbbb", "cc"]]), width: 76)
        let first = try #require(box(4, in: result))

        #expect(box(2, in: result)?.width == 60)
        #expect(near(first.width, 36))
        #expect(pieces(of: 5, in: result).count == 2)
    }

    @Test func aWidthSharesTheRoomOverInProportion() throws {
        let result = layout(table([["aaaa", "bb"]], attributes: ["width": "200"]))
        let first = try #require(box(4, in: result))
        let second = try #require(box(6, in: result))

        #expect(box(2, in: result)?.width == 200)
        #expect(near(first.width + second.width, 194))
        #expect(near(first.width / second.width, 34 / 18))
    }

    @Test func aCellsShareOfTheTableIsKept() {
        var nodes = table([["a", "b"]], attributes: ["width": "406"])
        nodes[4].attributes = ["width": "25%"]
        // 400 between the columns, a quarter of it to the first.
        #expect(box(4, in: layout(nodes))?.width == 100)
    }

    @Test func cellsInARowAreAsTallAsTheTallestAndCentredInIt() throws {
        var nodes = table([["a", "c"]])
        // A second line in the first cell.
        nodes.insert(contentsOf: [Node(name: "br", parent: 4), Node(text: "b", parent: 4)], at: 6)
        nodes[8].parent = 3
        nodes[9].parent = 8
        let result = layout(nodes)
        let first = try #require(box(4, in: result))
        let second = try #require(box(8, in: result))

        #expect(first.height == second.height)
        let a = try #require(pieces(of: 5, in: result).first)
        let c = try #require(pieces(of: 9, in: result).first)
        #expect(near(c.y - a.y, 19.2 / 2))
    }

    @Test func valignTopKeepsACellsContentAtItsTop() throws {
        var nodes = table([["a", "c"]], cells: ["valign": "top"])
        nodes.insert(contentsOf: [Node(name: "br", parent: 4), Node(text: "b", parent: 4)], at: 6)
        nodes[8].parent = 3
        nodes[9].parent = 8
        let result = layout(nodes)
        #expect(pieces(of: 9, in: result).first?.y == pieces(of: 5, in: result).first?.y)
    }

    @Test func aCellSpanningRowsTakesItsColumnInTheRowsBelow() throws {
        var nodes = table([["a", "b"], ["c"]])
        nodes[4].attributes = ["rowspan": "2"]
        let result = layout(nodes)
        #expect(box(9, in: result)?.x == box(6, in: result)?.x)
    }

    @Test func aCellSpanningColumnsIsAsWideAsThemAndTheSpacingBetween() throws {
        var nodes = table([["aaaaaa"], ["a", "b"]])
        nodes[4].attributes = ["colspan": "2"]
        let result = layout(nodes)
        let spanning = try #require(box(4, in: result))
        let first = try #require(box(7, in: result))
        let second = try #require(box(9, in: result))

        #expect(spanning.width == first.width + 2 + second.width)
    }

    @Test func cellpaddingAndBorderComeFromTheTable() throws {
        let result = layout(table([["a"]], attributes: ["cellpadding": "5", "border": "1"]))
        let cell = try #require(box(4, in: result))

        #expect(cell.style.borderWidth == [1, 1, 1, 1])
        #expect(box(2, in: result)?.style.borderWidth == [1, 1, 1, 1])
        #expect(pieces(of: 5, in: result).first?.x == cell.x + 1 + 5)
    }

    @Test func rowsInAGroupAndACaptionAboveThem() throws {
        let nodes = page([
            Node(name: "table"), Node(name: "caption", parent: 0), Node(text: "Title", parent: 1),
            Node(name: "tbody", parent: 0), Node(name: "tr", parent: 3), Node(name: "td", parent: 4), Node(text: "a", parent: 5),
        ])
        let result = layout(nodes)
        let title = try #require(pieces(of: 4, in: result).first)
        let cell = try #require(pieces(of: 8, in: result).first)

        #expect(title.y < cell.y)
    }

    @Test func aCentredTableSitsInTheMiddle() {
        let result = layout(table([["a"]], attributes: ["align": "center", "width": "100"]))
        #expect(box(2, in: result)?.x == centred(100))
    }

    @Test func tablesNestedPastTheLimitAreLaidOutAsBlocks() {
        // table > tr > td > table ..., deeper than tables are laid out as tables, with text at the bottom.
        var nodes = [Node(name: "html"), Node(name: "body", parent: 0)]
        var parent = 1
        for _ in 0..<(Builder.maximumTableNesting + 10) {
            nodes.append(Node(name: "table", parent: parent))
            nodes.append(Node(name: "tr", parent: nodes.count - 1))
            nodes.append(Node(name: "td", parent: nodes.count - 1))
            parent = nodes.count - 1
        }
        nodes.append(Node(text: "deep", parent: parent))
        let result = layout(nodes)
        #expect(pieces(of: nodes.count - 1, in: result).count == 1)
    }

    @Test func textInATableOutsideItsCellsIsLeftOut() {
        let nodes = page([Node(name: "table"), Node(text: "stray", parent: 0)])
        #expect(pieces(of: 3, in: layout(nodes)).isEmpty)
    }
}
