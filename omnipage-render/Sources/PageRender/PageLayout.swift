/// A page laid out: where each element's box is, and where each character of its text goes, in pixels from the
/// page's top-left corner. This is the page map omnipage-render answers with, and what it draws from, so the two can't
/// drift apart.
///
/// The layout is CSS's normal flow, simplified: blocks stack down the page with their vertical margins collapsed,
/// and take their width, padding, borders, and margins from their style; text and inline elements fill lines, which
/// wrap between words and sit on one baseline. Styles come from the ``Cascade``.
public struct PageLayout: Encodable, Sendable {
    /// Where an element is drawn: its border box for a block, and for an inline element, the area of its text on
    /// each line it's on.
    public struct Box: Encodable, Sendable, Equatable {
        public var node: Int
        public var x: Float
        public var y: Float
        public var width: Float
        public var height: Float

        /// How the box is drawn, which the map doesn't carry. An inline box draws only its background.
        public var style: Style
        public var isBlock: Bool

        enum CodingKeys: String, CodingKey {
            case node, x, y, width, height
        }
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
        /// How far its font reaches above and below the baseline, in pixels.
        public var ascent: Float
        public var descent: Float
        /// The top of its font's ascent, where its characters are drawn from.
        public var textTop: Float = 0

        enum CodingKeys: String, CodingKey {
            case node, start, end, x, y, width, height, advances
        }
    }

    public var width: Float
    /// How tall the whole page is.
    public var height: Float
    /// What's drawn behind the whole page: the root's background, or the body's, as CSS paints the canvas.
    public var background: Color?
    public var boxes: [PageLayout.Box]
    public var pieces: [Piece]

    /// Each node's text in UTF-16, as pieces count it; empty for an element.
    public let texts: [[UInt16]]

    enum CodingKeys: String, CodingKey {
        case width, height, boxes, pieces
    }

    /// Lays out `nodes`, which a ``RenderRequest`` has validated, `width` pixels wide. `linked` holds the text of the
    /// stylesheets the page links to, by their `link` element's node.
    public init(nodes: [RenderRequest.Node], width: Float, linked: [Int: String] = [:], fonts: any Fonts) {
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

        let cascade = Cascade(sheets: Self.sheets(nodes: nodes, children: children, linked: linked))
        var infos = [ElementInfo?](repeating: nil, count: nodes.count)
        var styles = [Style?](repeating: nil, count: nodes.count)
        // Selectors look only at an element and what it's inside, so elements with the same name and attributes, in
        // parents that are alike in the same way, have the same style; each such kind is worked out once.
        struct Kind: Hashable {
            var parent: Int
            var name: String
            var attributes: [String: String]
        }
        var kinds: [Kind: Int] = [:]
        var kindStyles: [Style] = []
        var kindOf = [Int](repeating: -1, count: nodes.count)
        var flow = Flow(width: width, fonts: fonts)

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
                guard let name = node.name?.lowercased() else {
                    flow.add(text: texts[index], node: index, style: outer)
                    continue
                }
                let attributes = node.attributes ?? [:]
                infos[index] = ElementInfo(name: name, attributes: attributes)
                let kind = Kind(parent: node.parent.map { kindOf[$0] } ?? -1, name: name, attributes: attributes)
                let style: Style
                if let known = kinds[kind] {
                    style = kindStyles[known]
                    kindOf[index] = known
                } else {
                    style = cascade.style(
                        of: index,
                        attributes: attributes,
                        inside: outer,
                        info: { infos[$0] },
                        parent: { nodes[$0].parent }
                    )
                    kinds[kind] = kindStyles.count
                    kindOf[index] = kindStyles.count
                    kindStyles.append(style)
                }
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
                if styles[index]?.display == .block {
                    flow.exitBlock()
                }
            }
        }
        flow.finish()

        self.width = width
        height = flow.height
        pieces = flow.pieces
        boxes = flow.boxes + Self.inlineBoxes(pieces: flow.pieces, nodes: nodes, styles: styles)

        // The canvas takes the root's background, or, when it has none, the body's.
        let root = roots.first { nodes[$0].name?.lowercased() == "html" }
        let body = root.flatMap { root in children[root].first { nodes[$0].name?.lowercased() == "body" } }
        background = root.flatMap { styles[$0]?.background } ?? body.flatMap { styles[$0]?.background }
    }

    /// Drops the advances of pieces outside `top` to `bottom`, so the map carries them only for what's drawn.
    public mutating func keepAdvances(from top: Float, to bottom: Float) {
        for index in pieces.indices where pieces[index].y >= bottom || pieces[index].y + pieces[index].height <= top {
            pieces[index].advances = []
        }
    }

    /// The page's stylesheets in the order it has them: each `<style>`'s text, and the text of each stylesheet a
    /// `<link>` names that OmniPage sent, leaving out those whose `media` isn't for screens.
    static func sheets(nodes: [RenderRequest.Node], children: [[Int]], linked: [Int: String]) -> [StyleSheet] {
        var sheets: [StyleSheet] = []
        for (index, node) in nodes.enumerated() {
            guard let name = node.name?.lowercased(), name == "style" || name == "link" else {
                continue
            }
            let attributes = node.attributes ?? [:]
            if let media = attributes["media"], !StyleSheet.isForScreens(media.lowercased()) {
                continue
            }
            if name == "style" {
                sheets.append(StyleSheet(children[index].compactMap { nodes[$0].text }.joined()))
            } else if let text = linked[index],
                      (attributes["rel"] ?? "").lowercased().split(separator: " ").contains("stylesheet") {
                sheets.append(StyleSheet(text))
            }
        }
        return sheets
    }

    /// The boxes of inline elements: on each line, the union of the text inside them. An element with no text, such
    /// as an empty `<b></b>`, has none.
    private static func inlineBoxes(pieces: [Piece], nodes: [RenderRequest.Node], styles: [Style?]) -> [Box] {
        // By element, then by line's top, in the order they're found.
        var found: [Int: [Box]] = [:]
        for piece in pieces where piece.width > 0 {
            let top = piece.textTop
            let bottom = piece.textTop + piece.ascent + piece.descent
            var at = nodes[piece.node].parent
            while let element = at, let style = styles[element], style.display == .inline {
                var lines = found[element, default: []]
                if let last = lines.indices.last, lines[last].y + lines[last].height > piece.y, lines[last].y < piece.y + piece.height {
                    let right = max(lines[last].x + lines[last].width, piece.x + piece.width)
                    let lower = max(lines[last].y + lines[last].height, bottom)
                    lines[last].x = min(lines[last].x, piece.x)
                    lines[last].y = min(lines[last].y, top)
                    lines[last].width = right - lines[last].x
                    lines[last].height = lower - lines[last].y
                } else {
                    lines.append(Box(node: element, x: piece.x, y: top, width: piece.width, height: bottom - top, style: style, isBlock: false))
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
        var style: Style
        /// How far its own text reaches above and below the baseline: the least any of its lines reaches.
        var strut: Extent
        /// The content's left and width, inside its padding and borders.
        var contentX: Float
        var contentWidth: Float
        /// Its top, set when its first content is placed, after the margins before it have collapsed.
        var top: Float?
        /// Its box in `boxes`, filled in when it ends; `nil` for the page.
        var box: Int?
        /// Its bottom padding and border, and its bottom margin.
        var bottomInset: Float
        var marginBottom: Float
    }

    /// How far text reaches: its font's ascent and descent, and with half its leading each way, above and below.
    struct Extent {
        var ascent: Float
        var descent: Float
        var above: Float
        var below: Float
    }

    /// A run of text's style and extent, worked out once for all its characters.
    struct Run {
        var style: Style
        var extent: Extent
    }

    struct Character {
        var node: Int
        var index: Int
        var length: Int
        var advance: Float
        /// Its run, in `runs`.
        var run: Int
    }

    let fonts: any Fonts
    var boxes: [PageLayout.Box] = []
    var pieces: [PageLayout.Piece] = []
    var blocks: [Block]
    var y: Float = 0
    /// The vertical margins met since the last content, which collapse: the largest positive and the most negative.
    var positive: Float = 0
    var negative: Float = 0

    var line: [PageLayout.Piece] = []
    var lineX: Float = 0
    /// How far the line's tallest text reaches above its baseline, and below, with half its leading each way.
    var above: Float = 0
    var below: Float = 0
    var hasContent = false
    /// Whether the last character placed was a space, or the line has none yet, so whitespace that follows collapses.
    var afterSpace = true

    var word: [Character] = []
    var wordWidth: Float = 0
    var runs: [Run] = []

    init(width: Float, fonts: any Fonts) {
        self.fonts = fonts
        blocks = []
        blocks = [Block(style: .page, strut: extent(.page), contentX: 0, contentWidth: width, top: 0, box: nil, bottomInset: 0, marginBottom: 0)]
    }

    var height: Float { y + max(0, positive + negative) }

    mutating func add(text units: [UInt16], node: Int, style: Style) {
        let run = runs.count
        runs.append(Run(style: style, extent: extent(style)))
        let widths = fonts.widths(of: style.face)
        let size = style.size
        let space = widths(0x20) * size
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
                    place(Character(node: node, index: index, length: 1, advance: 0, run: run))
                } else {
                    place(Character(node: node, index: index, length: 1, advance: space, run: run))
                    afterSpace = true
                }
            } else {
                let advance = widths(scalar.value) * size
                word.append(Character(node: node, index: index, length: length, advance: advance, run: run))
                wordWidth += advance
                afterSpace = false
            }
            index += length
        }
    }

    mutating func lineBreak(style: Style) {
        commitWord()
        endLine(forcedBy: style)
    }

    mutating func enterBlock(node: Int, style: Style) {
        commitWord()
        endLine()
        let outer = blocks[blocks.count - 1]
        let containing = outer.contentWidth
        let padding = style.padding.map { $0.resolve(containing) }
        let border = style.borderWidth
        let insets = padding[1] + padding[3] + border[1] + border[3]

        var width: Float
        if style.width != .auto {
            var content = style.width.resolve(containing)
            if let maximum = style.maxWidth {
                content = min(content, maximum.resolve(containing))
            }
            width = content + insets
        } else {
            width = containing - style.margin[3].resolve(containing) - style.margin[1].resolve(containing)
            if let maximum = style.maxWidth {
                width = min(width, maximum.resolve(containing) + insets)
            }
        }
        width = max(0, width)
        // Auto margins share what's left: both centre the box, one pushes it to the other side.
        let free = containing - width
        let left: Float = switch (style.margin[3], style.margin[1]) {
        case (.auto, .auto): max(0, free / 2)
        case let (.auto, right): max(0, free - right.resolve(containing))
        case let (left, _): left.resolve(containing)
        }
        let x = outer.contentX + left

        collapse(style.margin[0].resolve(containing))
        var top: Float?
        // A top border or padding keeps the margins before it from collapsing with what's inside.
        if border[0] + padding[0] > 0 {
            settle()
            top = y
            y += border[0] + padding[0]
        }
        boxes.append(PageLayout.Box(node: node, x: x, y: top ?? y, width: width, height: 0, style: style, isBlock: true))
        blocks.append(Block(
            style: style,
            strut: extent(style),
            contentX: x + border[3] + padding[3],
            contentWidth: max(0, width - insets),
            top: top,
            box: boxes.count - 1,
            bottomInset: border[2] + padding[2],
            marginBottom: style.margin[2].resolve(containing)
        ))
    }

    mutating func exitBlock() {
        commitWord()
        endLine()
        guard blocks.count > 1 else {
            return
        }
        if blocks[blocks.count - 1].bottomInset > 0 {
            settle()
            y += blocks[blocks.count - 1].bottomInset
        }
        let block = blocks.removeLast()
        let top = block.top ?? y
        if let box = block.box {
            boxes[box].y = top
            boxes[box].height = max(0, y - top)
        }
        collapse(block.marginBottom)
    }

    mutating func finish() {
        commitWord()
        endLine()
    }

    // How far a style's text reaches above its baseline and below, with half its leading each way.
    private func extent(_ style: Style) -> Extent {
        let metrics = fonts.metrics(of: style.face)
        let ascent = metrics.ascent * style.size
        let descent = metrics.descent * style.size
        let halfLeading = (style.lineHeight(metrics) - ascent - descent) / 2
        return Extent(ascent: ascent, descent: descent, above: halfLeading + ascent, below: halfLeading + descent)
    }

    private mutating func collapse(_ margin: Float) {
        if margin >= 0 {
            positive = max(positive, margin)
        } else {
            negative = min(negative, margin)
        }
    }

    // Content starts here: the collapsed margins before it take their place, and the blocks it starts have their top.
    private mutating func settle() {
        y += positive + negative
        positive = 0
        negative = 0
        for index in blocks.indices where blocks[index].top == nil {
            blocks[index].top = y
        }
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
            let run = runs[character.run]
            line.append(PageLayout.Piece(
                node: character.node,
                start: character.index,
                end: character.index + character.length,
                x: block.contentX + lineX,
                y: 0,
                width: character.advance,
                height: 0,
                advances: character.length > 1 ? [character.advance, 0] : [character.advance],
                style: run.style,
                ascent: run.extent.ascent,
                descent: run.extent.descent
            ))
        }
        lineX += character.advance
        if character.advance > 0 {
            if !hasContent {
                hasContent = true
                // Every line is at least as tall as its block's own text would make it: CSS's strut.
                above = max(above, block.strut.above)
                below = max(below, block.strut.below)
            }
            let extent = runs[character.run].extent
            above = max(above, extent.above)
            below = max(below, extent.below)
        }
    }

    // Finishes the line: a line with something drawn on it, or one a `<br>` forces, takes its height and moves the page
    // down.
    private mutating func endLine(forcedBy breaking: Style? = nil) {
        if let breaking {
            let extent = extent(breaking)
            above = max(above, extent.above)
            below = max(below, extent.below)
        }
        let height = hasContent || breaking != nil ? max(0, above + below) : 0
        if height > 0 {
            settle()
        }
        for var piece in line {
            piece.y = y
            piece.height = height
            piece.textTop = y + above - piece.ascent
            pieces.append(piece)
        }
        y += height
        line.removeAll(keepingCapacity: true)
        lineX = 0
        above = 0
        below = 0
        hasContent = false
        afterSpace = true
    }

    // HTML's whitespace, which collapses; a no-break space doesn't.
    private static func isWhitespace(_ unit: UInt16) -> Bool {
        unit == 0x20 || unit == 0x09 || unit == 0x0A || unit == 0x0C || unit == 0x0D
    }
}
