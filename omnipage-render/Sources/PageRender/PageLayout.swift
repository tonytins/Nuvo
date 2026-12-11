/// How far a character moves the pen when it's drawn at a size, in pixels.
public typealias Measure = (_ scalar: Unicode.Scalar, _ size: Float) -> Float

/// A page laid out: where each element's box is, and where each character of its text goes, in pixels from the
/// page's top-left corner. This is the page map omnipage-render answers with, and what it draws from, so the two can't
/// drift apart.
///
/// The layout is CSS's normal flow, much simplified: blocks stack down the page with their vertical margins collapsed,
/// and text and inline elements fill lines, which wrap between words. Every element's look comes from a built-in
/// stylesheet (``Style``); the page's own styles aren't read yet.
public struct PageLayout: Encodable, Sendable {
    /// Where an element is drawn. An inline element that breaks across lines has a box on each.
    public struct Box: Encodable, Sendable, Equatable {
        public var node: Int
        public var x: Float
        public var y: Float
        public var width: Float
        public var height: Float
    }

    /// A run of text's characters from `start` to `end` (counted in UTF-16, as OmniPage counts them) drawn on one
    /// line, with how far each moves the pen. One that isn't drawn, such as whitespace collapsed into the space before
    /// it, or the second half of a surrogate pair, moves it by nothing. A piece outside the picture has no advances in
    /// the map (``keepAdvances(from:to:)``), since only what shows can be clicked, and they're most of a long page's map.
    public struct Piece: Encodable, Sendable, Equatable {
        public var node: Int
        public var start: Int
        public var end: Int
        /// The line's box: where the piece begins, the line's top, the piece's width, and the line's height.
        public var x: Float
        public var y: Float
        public var width: Float
        public var height: Float
        public var advances: [Float]

        /// How the piece is drawn, which the map doesn't carry.
        public var style: Style
        /// Where the tops of its characters' em boxes go, so text of different sizes on one line sits on one baseline.
        public var textTop: Float = 0

        enum CodingKeys: String, CodingKey {
            case node, start, end, x, y, width, height, advances
        }
    }

    public var width: Float
    /// How tall the whole page is.
    public var height: Float
    public var boxes: [Box]
    public var pieces: [Piece]

    /// Each node's text in UTF-16, as pieces count it; empty for an element.
    public let texts: [[UInt16]]

    enum CodingKeys: String, CodingKey {
        case width, height, boxes, pieces
    }

    /// Lays out `nodes`, which a ``RenderRequest`` has validated, `width` pixels wide.
    public init(nodes: [RenderRequest.Node], width: Float, measure: @escaping Measure) {
        var children = [[Int]](repeating: [], count: nodes.count)
        var roots: [Int] = []
        for (index, node) in nodes.enumerated() {
            if let parent = node.parent, parent >= 0, parent < index {
                children[parent].append(index)
            } else {
                roots.append(index)
            }
        }
        texts = nodes.map { $0.text.map { Array($0.utf16) } ?? [] }

        var styles = [Style?](repeating: nil, count: nodes.count)
        var flow = Flow(width: width, measure: measure)

        // Walked with a stack, not recursion, so a page nested thousands deep can't overflow the call stack.
        enum Step {
            case enter(Int)
            case exit(Int)
        }
        var steps: [Step] = roots.reversed().map { .enter($0) }
        while let step = steps.popLast() {
            switch step {
            case let .enter(index):
                let node = nodes[index]
                let outer = node.parent.flatMap { styles[$0] } ?? Style.page
                guard let name = node.name else {
                    flow.add(text: texts[index], node: index, style: outer)
                    continue
                }
                let style = Style(for: name.lowercased(), inside: outer)
                styles[index] = style
                switch style.display {
                case .none:
                    continue
                case .block:
                    flow.enterBlock(node: index, style: style)
                case .inline:
                    break
                case .lineBreak:
                    flow.lineBreak(style: style)
                    continue
                }
                steps.append(.exit(index))
                steps.append(contentsOf: children[index].reversed().map { .enter($0) })
            case let .exit(index):
                if styles[index]?.display == .block, let style = styles[index] {
                    flow.exitBlock(node: index, style: style)
                }
            }
        }
        flow.finish()

        self.width = width
        height = flow.height
        pieces = flow.pieces
        boxes = flow.boxes + Self.inlineBoxes(pieces: flow.pieces, nodes: nodes, styles: styles)
    }

    /// Drops the advances of pieces outside `top` to `bottom`, so the map carries them only for what's drawn.
    public mutating func keepAdvances(from top: Float, to bottom: Float) {
        for index in pieces.indices where pieces[index].y >= bottom || pieces[index].y + pieces[index].height <= top {
            pieces[index].advances = []
        }
    }

    /// The boxes of inline elements: on each line, the union of the pieces of text inside them. An element with no
    /// text, such as an empty `<b></b>`, has none.
    private static func inlineBoxes(pieces: [Piece], nodes: [RenderRequest.Node], styles: [Style?]) -> [Box] {
        // By element, then by line's top, in the order they're found.
        var found: [Int: [Box]] = [:]
        for piece in pieces where piece.width > 0 {
            var at = nodes[piece.node].parent
            while let element = at, styles[element]?.display == .inline {
                var lines = found[element, default: []]
                if let last = lines.indices.last, lines[last].y == piece.y {
                    let right = max(lines[last].x + lines[last].width, piece.x + piece.width)
                    lines[last].x = min(lines[last].x, piece.x)
                    lines[last].width = right - lines[last].x
                } else {
                    lines.append(Box(node: element, x: piece.x, y: piece.y, width: piece.width, height: piece.height))
                }
                found[element] = lines
                at = nodes[element].parent
            }
        }
        return found.keys.sorted().flatMap { found[$0] ?? [] }
    }
}

/// The state of laying out the normal flow: the blocks open, the line being filled, and the word being gathered.
private struct Flow {
    struct Block {
        var node: Int?
        /// The border box's left and width.
        var x: Float
        var width: Float
        /// The content's left and width, inside its padding.
        var contentX: Float
        var contentWidth: Float
        /// Its top, set when its first content is placed, after the margins before it have collapsed.
        var top: Float?
    }

    struct Character {
        var node: Int
        var index: Int
        var length: Int
        var advance: Float
        var style: Style
    }

    let measure: Measure
    var boxes: [PageLayout.Box] = []
    var pieces: [PageLayout.Piece] = []
    var blocks: [Block]
    var y: Float = 0
    /// The vertical margins met since the last content, which collapse into the largest.
    var margin: Float = 0

    var line: [PageLayout.Piece] = []
    var lineX: Float = 0
    var lineHeight: Float = 0
    /// Whether the last character placed was a space, or the line has none yet, so whitespace that follows collapses.
    var afterSpace = true

    var word: [Character] = []
    var wordWidth: Float = 0

    init(width: Float, measure: @escaping Measure) {
        self.measure = measure
        blocks = [Block(node: nil, x: 0, width: width, contentX: 0, contentWidth: width, top: 0)]
    }

    var height: Float { y + margin }

    mutating func add(text units: [UInt16], node: Int, style: Style) {
        var index = 0
        while index < units.count {
            let unit = units[index]
            var length = 1
            let scalar: Unicode.Scalar
            if UTF16.isLeadSurrogate(unit), index + 1 < units.count, UTF16.isTrailSurrogate(units[index + 1]) {
                scalar = UTF16.decode(UTF16.EncodedScalar([unit, units[index + 1]]))
                length = 2
            } else {
                scalar = Unicode.Scalar(unit) ?? "\u{FFFD}"
            }

            if Self.isWhitespace(unit) {
                commitWord()
                if afterSpace {
                    place(Character(node: node, index: index, length: 1, advance: 0, style: style))
                } else {
                    place(Character(node: node, index: index, length: 1, advance: measure(" ", style.size), style: style))
                    afterSpace = true
                }
            } else {
                let advance = measure(scalar, style.size)
                word.append(Character(node: node, index: index, length: length, advance: advance, style: style))
                wordWidth += advance
                afterSpace = false
            }
            index += length
        }
    }

    mutating func lineBreak(style: Style) {
        commitWord()
        endLine(minimum: style.lineHeight)
    }

    mutating func enterBlock(node: Int, style: Style) {
        commitWord()
        endLine()
        margin = max(margin, style.marginTop)
        let outer = blocks[blocks.count - 1]
        let x = outer.contentX + style.marginLeft
        let width = max(0, outer.contentWidth - style.marginLeft - style.marginRight)
        blocks.append(Block(
            node: node,
            x: x,
            width: width,
            contentX: x + style.paddingLeft,
            contentWidth: max(0, width - style.paddingLeft),
            top: nil
        ))
    }

    mutating func exitBlock(node: Int, style: Style) {
        commitWord()
        endLine()
        guard blocks.count > 1 else {
            return
        }
        let block = blocks.removeLast()
        let top = block.top ?? y
        boxes.append(PageLayout.Box(node: node, x: block.x, y: top, width: block.width, height: max(0, y - top)))
        margin = max(margin, style.marginBottom)
    }

    mutating func finish() {
        commitWord()
        endLine()
    }

    // The word gathered goes on this line if it fits, or on the next; a word wider than a line overflows it.
    private mutating func commitWord() {
        guard !word.isEmpty else {
            return
        }
        if lineX > 0, lineX + wordWidth > blocks[blocks.count - 1].contentWidth {
            endLine()
        }
        for character in word {
            place(character)
        }
        word.removeAll(keepingCapacity: true)
        wordWidth = 0
        // A new line collapses the whitespace that starts it, but the word placed on it now ends it.
        afterSpace = false

    }

    private mutating func place(_ character: Character) {
        let block = blocks[blocks.count - 1]
        if let last = line.indices.last, line[last].node == character.node, line[last].end == character.index {
            line[last].end += character.length
            line[last].width += character.advance
            line[last].advances.append(character.advance)
            if character.length > 1 {
                line[last].advances.append(0)
            }
        } else {
            line.append(PageLayout.Piece(
                node: character.node,
                start: character.index,
                end: character.index + character.length,
                x: block.contentX + lineX,
                y: 0,
                width: character.advance,
                height: 0,
                advances: character.length > 1 ? [character.advance, 0] : [character.advance],
                style: character.style
            ))
        }
        lineX += character.advance
        if character.advance > 0 {
            lineHeight = max(lineHeight, character.style.lineHeight)
        }
    }

    // Finishes the line: a line with something drawn on it, or a forced one, takes its height and moves the page down.
    private mutating func endLine(minimum: Float = 0) {
        let height = max(lineHeight, minimum)
        if height > 0 {
            y += margin
            margin = 0
            for index in blocks.indices where blocks[index].top == nil {
                blocks[index].top = y
            }
        }
        for var piece in line {
            piece.y = y
            piece.height = height
            // Each line is as tall as its tallest text; smaller text sits at the bottom, on about the same baseline.
            piece.textTop = y + height - piece.style.lineHeight + piece.style.size * 0.1
            pieces.append(piece)
        }
        y += height
        line.removeAll(keepingCapacity: true)
        lineX = 0
        lineHeight = 0
        afterSpace = true
    }

    // HTML's whitespace, which collapses; a no-break space doesn't.
    private static func isWhitespace(_ unit: UInt16) -> Bool {
        unit == 0x20 || unit == 0x09 || unit == 0x0A || unit == 0x0C || unit == 0x0D
    }
}
