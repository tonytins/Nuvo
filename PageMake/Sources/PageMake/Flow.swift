/// The state of laying out CSS's normal flow, simplified: the blocks open, the line being filled, and the word being
/// gathered. A page is one flow; each table cell is laid out in a flow of its own, which the table moves into place.
struct Flow {
    /// What a flow is for: laying out, or finding how narrow or how wide its content can be, as a table measures its
    /// cells. A measuring flow's boxes and pieces are thrown away; only ``widest`` matters.
    enum Purpose {
        case layout
        case narrowest
        case widest
    }

    /// An absolutely positioned or fixed box, laid out in a flow of its own from 0, 0, and placed once the page is
    /// laid out, when the box it's placed in has its final size; or a sticky box, taken out of the flow it keeps its
    /// room in, whose place depends on how far the page is scrolled.
    struct Positioned {
        var node: Int
        var output: Output
        /// Its margin box's size.
        var width: Float
        var height: Float
        /// Where its margin box would have started in the flow, which an `auto` offset keeps: CSS's static position.
        var x: Float
        var y: Float
        var style: Style
        /// The element whose padding box it's placed in; `nil` for the page, and for a sticky box, which is placed where
        /// it would be in the flow.
        var containing: Int?
        /// The `z-index` of each box placed apart that it's inside, outermost first, of those that order what's in them
        /// among themselves: CSS's stacking contexts.
        var stacking: [Int] = []
    }

    /// What a flow laid out, to be moved into another.
    struct Output {
        var boxes: [PageLayout.Box] = []
        var pieces: [PageLayout.Piece] = []
        var markers: [PageLayout.Marker] = []
        var pictures: [PageLayout.Picture] = []
        var positioned: [Positioned] = []

        mutating func append(_ other: Output) {
            boxes += other.boxes
            pieces += other.pieces
            markers += other.markers
            pictures += other.pictures
            positioned += other.positioned
        }

        /// All of it as the sticky box `node`, styled `style`, which is placed once the page is laid out.
        func sticking(_ node: Int, style: Style) -> Output {
            Output(positioned: [Positioned(node: node, output: self, width: 0, height: 0, x: 0, y: 0, style: style)])
        }

        mutating func shift(right: Float = 0, down: Float) {
            for index in positioned.indices {
                positioned[index].x += right
                positioned[index].y += down
            }
            for index in boxes.indices {
                boxes[index].x += right
                boxes[index].y += down
            }
            for index in pieces.indices {
                pieces[index].x += right
                pieces[index].y += down
                pieces[index].textTop += down
            }
            for index in markers.indices {
                markers[index].x += right
                markers[index].textTop += down
            }
            for index in pictures.indices {
                pictures[index].x += right
                pictures[index].y += down
            }
        }
    }

    struct Block {
        var style: Style
        /// How far its own text reaches above and below the baseline: the least any of its lines reaches.
        var strut: Extent
        /// The content's left and width, inside its padding and borders.
        var contentX: Float
        var contentWidth: Float
        /// Its top, set when its first content is placed, after the margins before it have collapsed, and where its
        /// content starts, below its top border and padding.
        var top: Float?
        var contentTop: Float?
        /// Its box in `boxes`, filled in when it ends; `nil` for the flow's own.
        var box: Int?
        /// Its bottom padding and border, and its bottom margin.
        var bottomInset: Float
        var marginBottom: Float
        /// How far past its content's right side it and the blocks around it reach, margins included: what a line
        /// in it adds to the flow's width.
        var rightInset: Float
        /// Where what's laid out in it starts in the flow's lists, so a relatively positioned block moves all of it.
        var start: Marks? = nil
    }

    /// How long the flow's lists are at a moment.
    struct Marks {
        var boxes: Int
        var pieces: Int
        var markers: Int
        var pictures: Int
        var floatBoxes: Int
        var positioned: Int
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
        var isSpace = false
        /// Room before and after it: the margins, borders, and padding of inline elements that start before it or
        /// end after it.
        var lead: Float = 0
        var trail: Float = 0
    }

    /// A float's margin box, where it was placed.
    struct PlacedFloat {
        var side: Style.Side
        var left: Float
        var right: Float
        var top: Float
        var bottom: Float
    }

    /// A float laid out in a flow of its own from 0, 0, waiting to be placed.
    struct FloatContent {
        var side: Style.Side
        var clear: Style.Clear
        /// Its margin box's size.
        var width: Float
        var height: Float
        var output: Output
    }

    /// A picture on the line being filled, placed when the line ends.
    struct LinePicture {
        var box: Int
        var picture: Int
        var height: Float
        var topInset: Float
    }

    let fonts: any Fonts
    let purpose: Purpose
    /// The left of the flow's content, which ``widest`` is measured from.
    let left: Float
    var boxes: [PageLayout.Box] = []
    var pieces: [PageLayout.Piece] = []
    var markers: [PageLayout.Marker] = []
    var pictures: [PageLayout.Picture] = []
    var blocks: [Block]
    var y: Float
    /// The vertical margins met since the last content, which collapse: the largest positive and the most negative.
    var positive: Float = 0
    var negative: Float = 0
    /// How far right the content reaches, from ``left``: the right of its widest line, or of its widest box with a
    /// width of its own, with what's around them.
    var widest: Float = 0

    var line: [PageLayout.Piece] = []
    var linePictures: [LinePicture] = []
    var lineX: Float = 0
    /// Where the line's last character that isn't a space ends: its width, for aligning and measuring it.
    var lineEnd: Float = 0
    /// How far the line's tallest text reaches above its baseline, and below, with half its leading each way.
    var above: Float = 0
    var below: Float = 0
    var hasContent = false
    /// Whether the last character placed was a space, or the line has none yet, so whitespace that follows collapses.
    var afterSpace = true
    /// List items' markers, waiting for the first line after them.
    var waitingMarkers: [PageLayout.Marker] = []

    /// The floats that may still be beside what comes, by where they were placed; those wholly above the flow are let
    /// go. Their boxes are drawn after the flow's own, as CSS paints floats over the blocks they're beside.
    var floats: [PlacedFloat] = []
    var floatBoxes: [PageLayout.Box] = []
    /// How far down the floats placed reach, which the flow's height takes in: each flow is its own block formatting
    /// context, as the page, a cell, and a float are.
    var floatBottom: Float = 0
    /// The top of the last float placed; a float never goes above one before it.
    var lastFloatTop: Float = 0
    /// Floats met partway through a line, placed under it when it ends.
    var waitingFloats: [FloatContent] = []
    /// Boxes placed apart, to be placed when the page is laid out.
    var positioned: [Positioned] = []
    /// How many sticky blocks are open. What one holds is nested in it, so those deeper than ``maximumSticky`` are laid
    /// out as blocks.
    var openSticky = 0
    static let maximumSticky = 16
    /// Where the line being filled starts, from its block's content left, and how wide it can be beside the floats;
    /// worked out when it's first needed.
    var room: (start: Float, width: Float)?

    var word: [Character] = []
    var wordWidth: Float = 0
    var runs: [Run] = []
    /// Room the inline elements just started take, before the next character.
    var pendingLead: Float = 0

    /// A flow `width` wide whose content starts at `x` and `y`, inside a block styled `style`.
    init(x: Float = 0, y: Float = 0, width: Float, style: Style = .page, purpose: Purpose = .layout, fonts: any Fonts) {
        self.fonts = fonts
        self.purpose = purpose
        self.y = y
        left = x
        blocks = []
        blocks = [Block(
            style: style, strut: extent(style), contentX: x, contentWidth: width, top: y, contentTop: y, box: nil,
            bottomInset: 0, marginBottom: 0, rightInset: 0
        )]
    }

    /// Where the flow's content ends, its last margins and its floats included.
    var height: Float { max(y + max(0, positive + negative), floatBottom) }

    /// The left of the block content is being placed in.
    var contentX: Float { blocks[blocks.count - 1].contentX }

    /// The width of the block content is being placed in.
    var containingWidth: Float { blocks[blocks.count - 1].contentWidth }

    // MARK: Text

    /// Adds a run of text. With `skippingLeadingNewline`, a newline it starts with is dropped, as HTML drops one
    /// right after `<pre>`.
    mutating func add(text units: [UInt16], node: Int, style: Style, skippingLeadingNewline: Bool = false) {
        let run = runs.count
        runs.append(Run(style: style, extent: extent(style)))
        let widths = fonts.widths(of: style.face)
        let size = style.size
        let space = widths(0x20) * size
        let mode = style.whiteSpace
        var index = 0
        if skippingLeadingNewline, let first = units.first, first == 0x0A || first == 0x0D {
            index = first == 0x0D && units.count > 1 && units[1] == 0x0A ? 2 : 1
            for skipped in 0..<index {
                place(Character(node: node, index: skipped, length: 1, advance: 0, run: run, isSpace: true))
            }
        }
        // Where to put the room an inline element starts with: on the first character drawn.
        func leading(_ character: Character) -> Character {
            var character = character
            if character.advance > 0 || !character.isSpace {
                character.lead = pendingLead
                pendingLead = 0
            }
            return character
        }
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

            if mode.keepsNewlines, unit == 0x0A || unit == 0x0D {
                commitWord()
                place(Character(node: node, index: index, length: 1, advance: 0, run: run, isSpace: true))
                // A carriage return and the newline after it end one line, not two.
                if !(unit == 0x0D && index + 1 < units.count && units[index + 1] == 0x0A) {
                    endLine(forcedBy: style)
                }
            } else if Self.isWhitespace(unit) {
                commitWord()
                if !mode.collapsesSpaces {
                    // Kept: a tab moves to the next stop, every eight spaces.
                    let stop = space * 8
                    let advance = unit == 0x09 ? (stop > 0 ? stop - lineX.truncatingRemainder(dividingBy: stop) : 0)
                        : unit == 0x20 ? space : 0
                    place(leading(Character(node: node, index: index, length: 1, advance: advance, run: run, isSpace: true)))
                    afterSpace = false
                } else if afterSpace {
                    place(Character(node: node, index: index, length: 1, advance: 0, run: run, isSpace: true))
                } else {
                    place(leading(Character(node: node, index: index, length: 1, advance: space, run: run, isSpace: true)))
                    afterSpace = true
                }
            } else {
                let character = leading(Character(node: node, index: index, length: length, advance: widths(scalar.value) * size, run: run))
                word.append(character)
                wordWidth += character.lead + character.advance
                afterSpace = false
            }
            index += length
        }
    }

    /// An inline element starts, taking `room` for its left margin, border, and padding before what's in it, on the
    /// same line as it.
    mutating func startInline(room: Float) {
        pendingLead += max(0, room)
    }

    /// An inline element ends, taking `room` for its right padding, border, and margin after what's in it, on the same
    /// line as its last word.
    mutating func endInline(room: Float) {
        let room = max(0, room) + pendingLead
        pendingLead = 0
        guard room > 0 else {
            return
        }
        if let last = word.indices.last {
            word[last].trail += room
            wordWidth += room
        } else {
            lineX += room
            if hasContent {
                lineEnd = lineX
            }
        }
    }

    mutating func lineBreak(style: Style) {
        commitWord()
        endLine(forcedBy: style)
        clear(style.clear)
    }

    // MARK: Pictures

    /// Adds an image in the line, `width` by `height` inside its padding and borders, with its bottom on the
    /// baseline.
    mutating func addImage(node: Int, style: Style, width: Float, height: Float) {
        commitWord()
        let block = blocks[blocks.count - 1]
        let padding = style.padding.map { $0.resolve(block.contentWidth) }
        let border = style.borderWidth
        let outerWidth = width + padding[1] + padding[3] + border[1] + border[3]
        let outerHeight = height + padding[0] + padding[2] + border[0] + border[2]
        if lineX == 0 {
            moveBelowFloats(toFit: pendingLead + outerWidth)
        }
        if style.whiteSpace.wraps, lineX > 0, !fits(pendingLead + outerWidth) {
            endLine()
        }
        lineX += pendingLead
        pendingLead = 0
        let x = block.contentX + lineRoom().start + lineX
        boxes.append(PageLayout.Box(node: node, x: x, y: 0, width: outerWidth, height: outerHeight, style: style, drawsBorders: true))
        pictures.append(PageLayout.Picture(node: node, x: x + border[3] + padding[3], y: 0, width: width, height: height))
        linePictures.append(LinePicture(box: boxes.count - 1, picture: pictures.count - 1, height: outerHeight, topInset: border[0] + padding[0]))
        lineX += outerWidth
        lineEnd = lineX
        startContent()
        above = max(above, outerHeight)
        afterSpace = false
    }

    /// Adds an image as a block of its own, `width` by `height` inside its padding and borders.
    mutating func addBlockImage(node: Int, style: Style, width: Float, height: Float) {
        let containing = containingWidth
        let padding = style.padding.map { $0.resolve(containing) }
        let border = style.borderWidth
        let outerWidth = width + padding[1] + padding[3] + border[1] + border[3]
        let outerHeight = height + padding[0] + padding[2] + border[0] + border[2]
        let (x, top) = startAtomic(style: style, width: outerWidth)
        var output = Output()
        output.pictures.append(PageLayout.Picture(node: node, x: x + border[3] + padding[3], y: top + border[0] + padding[0], width: width, height: height))
        endAtomic(
            style: style, height: outerHeight,
            box: PageLayout.Box(node: node, x: x, y: top, width: outerWidth, height: outerHeight, style: style, drawsBorders: true),
            output: output
        )
    }

    // MARK: Blocks

    mutating func enterBlock(node: Int, style: Style, marker: PageLayout.Marker.Kind? = nil) {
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
            if let minimum = style.minWidth {
                content = max(content, minimum.resolve(containing))
            }
            width = content + insets
        } else {
            width = containing - style.margin[3].resolve(containing) - style.margin[1].resolve(containing)
            if let maximum = style.maxWidth {
                width = min(width, maximum.resolve(containing) + insets)
            }
            if let minimum = style.minWidth {
                width = max(width, minimum.resolve(containing) + insets)
            }
        }
        width = max(0, width)
        let x = outer.contentX + offset(of: width, style: style, in: outer)
        let marginRight = style.margin[1].resolve(containing)
        if case .px = style.width {
            widest = max(widest, x + width + marginRight + outer.rightInset - left)
        }

        collapse(style.margin[0].resolve(containing))
        clear(style.clear)
        var top: Float?
        // A top border or padding keeps the margins before it from collapsing with what's inside, as does a box laid out
        // apart.
        if style.holdsMargins || border[0] + padding[0] > 0 {
            settle()
            top = y
            y += border[0] + padding[0]
        }
        boxes.append(PageLayout.Box(node: node, x: x, y: top ?? y, width: width, height: 0, style: style, drawsBorders: true))
        let sticks = style.position == .sticky && purpose == .layout && openSticky < Self.maximumSticky
        if sticks {
            openSticky += 1
        }
        let contentX = x + border[3] + padding[3]
        blocks.append(Block(
            style: style,
            strut: extent(style),
            contentX: contentX,
            contentWidth: max(0, width - insets),
            top: top,
            contentTop: top.map { $0 + border[0] + padding[0] },
            box: boxes.count - 1,
            bottomInset: border[2] + padding[2],
            marginBottom: style.margin[2].resolve(containing),
            rightInset: outer.rightInset + marginRight + border[1] + padding[1],
            start: style.position == .relative || sticks ? Marks(
                boxes: boxes.count - 1, pieces: pieces.count, markers: markers.count, pictures: pictures.count,
                floatBoxes: floatBoxes.count, positioned: positioned.count
            ) : nil
        ))
        if let marker {
            waitingMarkers.append(self.marker(marker, style: style, before: contentX))
        }
    }

    mutating func exitBlock() {
        commitWord()
        endLine()
        guard blocks.count > 1 else {
            return
        }
        // A list item with nothing in it still shows its marker, on a line of its own.
        if !waitingMarkers.isEmpty {
            endLine(forcedBy: blocks[blocks.count - 1].style)
        }
        let last = blocks.count - 1
        let holdsMargins = blocks[last].bottomInset > 0 || blocks[last].style.holdsMargins
        if case let .px(height) = blocks[last].style.height, height > 0 {
            settle()
            y = (blocks[last].contentTop ?? y) + height
        }
        if blocks[last].style.minHeight > 0 {
            // With something under it in its block, the last margin inside is part of the content; without, it isn't.
            let end = holdsMargins ? y + positive + negative : y
            let content = blocks[last].contentTop.map { end - $0 } ?? 0
            if content < blocks[last].style.minHeight {
                settle()
                y = (blocks[last].contentTop ?? y) + blocks[last].style.minHeight
            }
        }
        if holdsMargins {
            settle()
            y += blocks[last].bottomInset
        }
        let block = blocks.removeLast()
        let top = block.top ?? y
        if let box = block.box {
            boxes[box].y = top
            boxes[box].height = max(0, y - top)
        }
        if let start = block.start, block.style.position == .sticky {
            openSticky -= 1
            takeOut(from: start, style: block.style)
        } else if let start = block.start {
            moveRelatively(from: start, style: block.style, containing: blocks[blocks.count - 1].contentWidth)
        }
        collapse(block.marginBottom)
    }

    // A sticky block, and everything in it, leaves the flow for a layer of its own, keeping its room.
    private mutating func takeOut(from start: Marks, style: Style) {
        let node = boxes[start.boxes].node
        let held = Output(
            boxes: Array(boxes[start.boxes...]) + floatBoxes[start.floatBoxes...], pieces: Array(pieces[start.pieces...]),
            markers: Array(markers[start.markers...]), pictures: Array(pictures[start.pictures...]),
            positioned: Array(positioned[start.positioned...])
        )
        boxes.removeSubrange(start.boxes...)
        floatBoxes.removeSubrange(start.floatBoxes...)
        pieces.removeSubrange(start.pieces...)
        markers.removeSubrange(start.markers...)
        pictures.removeSubrange(start.pictures...)
        positioned.removeSubrange(start.positioned...)
        positioned += held.sticking(node, style: style).positioned
    }

    /// How far a relatively positioned block moves in one `containing` wide. A share of the height it's in is none,
    /// since that isn't known.
    static func relativeOffset(_ style: Style, containing: Float) -> (right: Float, down: Float) {
        let offsets = style.offsets
        let right = offsets[3].map { $0.resolve(containing) } ?? offsets[1].map { -$0.resolve(containing) } ?? 0
        func pixels(_ length: Length?) -> Float? {
            if case let .px(value)? = length { value } else { nil }
        }
        return (right, pixels(offsets[0]) ?? pixels(offsets[2]).map { -$0 } ?? 0)
    }

    // A relatively positioned block, and everything in it, moves by its offsets after it's laid out, leaving the room
    // it took where it was.
    private mutating func moveRelatively(from start: Marks, style: Style, containing: Float) {
        let (right, down) = Self.relativeOffset(style, containing: containing)
        guard right != 0 || down != 0 else {
            return
        }
        var moved = Output(
            boxes: Array(boxes[start.boxes...]), pieces: Array(pieces[start.pieces...]),
            markers: Array(markers[start.markers...]), pictures: Array(pictures[start.pictures...]),
            positioned: Array(positioned[start.positioned...])
        )
        var floated = Output(boxes: Array(floatBoxes[start.floatBoxes...]))
        moved.shift(right: right, down: down)
        floated.shift(right: right, down: down)
        boxes.replaceSubrange(start.boxes..., with: moved.boxes)
        pieces.replaceSubrange(start.pieces..., with: moved.pieces)
        markers.replaceSubrange(start.markers..., with: moved.markers)
        pictures.replaceSubrange(start.pictures..., with: moved.pictures)
        positioned.replaceSubrange(start.positioned..., with: moved.positioned)
        floatBoxes.replaceSubrange(start.floatBoxes..., with: floated.boxes)
    }

    /// Notes a box placed apart, at the place in the flow it would have started.
    mutating func addPositioned(_ item: Positioned) {
        commitWord()
        var item = item
        item.x = blocks[blocks.count - 1].contentX
        // One met partway through a line would start below it.
        item.y = y + positive + negative + (hasContent ? max(0, above + below) : 0)
        positioned.append(item)
    }

    /// Starts a block whose width is already worked out, such as a table, whose content its caller lays out:
    /// where its box goes.
    mutating func startAtomic(style: Style, width: Float) -> (x: Float, y: Float) {
        commitWord()
        endLine()
        let outer = blocks[blocks.count - 1]
        let containing = outer.contentWidth
        let x = outer.contentX + offset(of: width, style: style, in: outer)
        widest = max(widest, x + width + style.margin[1].resolve(containing) + outer.rightInset - left)
        collapse(style.margin[0].resolve(containing))
        settle()
        placeMarkers()
        return (x, y)
    }

    /// Places the markers waiting for a line beside the top of what's laid out here instead, as for a list item that
    /// starts with a table or a flex container.
    mutating func placeMarkers() {
        for var marker in waitingMarkers {
            marker.textTop = y + blocks[blocks.count - 1].strut.above - marker.ascent
            markers.append(marker)
        }
        waitingMarkers.removeAll()
    }

    /// Ends what ``startAtomic(style:width:)`` started: `height` tall, with its `box` and what's in it.
    mutating func endAtomic(style: Style, height: Float, box: PageLayout.Box?, output: Output) {
        if let box {
            boxes.append(box)
        }
        append(output)
        y += height
        collapse(style.margin[2].resolve(containingWidth))
    }

    mutating func finish() {
        commitWord()
        endLine()
    }

    /// What the flow laid out, once it's finished.
    var output: Output {
        Output(boxes: boxes + floatBoxes, pieces: pieces, markers: markers, pictures: pictures, positioned: positioned)
    }

    // MARK: Floats

    /// Makes the box of `node`, which a flow of its own holds, as tall as the floats inside it, as CSS has a float
    /// hold its own floats, unless its height is set.
    mutating func holdFloats(in node: Int, style: Style) {
        guard style.height == .auto, let index = boxes.firstIndex(where: { $0.node == node }) else {
            return
        }
        let bottom = floatBottom + style.padding[2].resolve(0) + style.borderWidth[2]
        if bottom > boxes[index].y + boxes[index].height {
            boxes[index].height = bottom - boxes[index].y
            y = max(y, bottom)
            positive = max(positive, style.margin[2].resolve(0))
        }
    }

    /// Places a float, laid out apart, as far up and to its side as it fits: beside the floats already there, or below
    /// them. One met partway through a line goes under the line.
    mutating func addFloat(_ content: FloatContent) {
        commitWord()
        if hasContent {
            waitingFloats.append(content)
            return
        }
        place(content)
    }

    /// Takes the room a float needs in a flow that's measuring: it's beside the line's content, as wide as it is.
    mutating func addMeasuredFloat(width: Float) {
        commitWord()
        if lineX > 0, !fits(width) {
            endLine()
        }
        lineX += width
        lineEnd = lineX
        startContent()
        afterSpace = false
    }

    private mutating func place(_ content: FloatContent) {
        let block = blocks[blocks.count - 1]
        var top = max(y + positive + negative, lastFloatTop)
        if !content.clear.isEmpty {
            top = max(top, bottom(of: content.clear))
        }
        let height = max(content.height, 0.01)
        var left = block.contentX
        var right = block.contentX + block.contentWidth
        // Each pass moves below at least one float, so it ends.
        for _ in 0...floats.count {
            left = block.contentX
            right = block.contentX + block.contentWidth
            var lowest: Float?
            for other in floats where other.top < top + height && other.bottom > top {
                switch other.side {
                case .left: left = max(left, other.right)
                case .right: right = min(right, other.left)
                }
                lowest = min(lowest ?? other.bottom, other.bottom)
            }
            guard let lowest, right - left < content.width else {
                break
            }
            top = lowest
        }
        let x = content.side == .left ? left : right - content.width
        var output = content.output
        output.shift(right: x, down: top)
        floats.append(PlacedFloat(side: content.side, left: x, right: x + content.width, top: top, bottom: top + content.height))
        lastFloatTop = top
        floatBottom = max(floatBottom, top + content.height)
        floatBoxes += output.boxes
        pieces += output.pieces
        markers += output.markers
        pictures += output.pictures
        positioned += output.positioned
        widest = max(widest, x + content.width + block.rightInset - self.left)
        room = nil
    }

    /// Moves below the floats on `sides`, as `clear` does.
    private mutating func clear(_ sides: Style.Clear) {
        guard !sides.isEmpty else {
            return
        }
        let below = bottom(of: sides)
        if below > y + positive + negative {
            settle()
            y = below
            room = nil
        }
    }

    // How far down the floats on `sides` reach.
    private func bottom(of sides: Style.Clear) -> Float {
        floats.reduce(0) { lowest, placed in
            let side: Style.Clear = placed.side == .left ? .left : .right
            return sides.contains(side) ? max(lowest, placed.bottom) : lowest
        }
    }

    // Where the line being filled starts and how wide it can be, beside the floats at its top. Its height isn't known
    // until it ends, so its block's own text's height stands in.
    private mutating func lineRoom() -> (start: Float, width: Float) {
        if let room {
            return room
        }
        let block = blocks[blocks.count - 1]
        var found = (start: Float(0), width: block.contentWidth)
        if !floats.isEmpty {
            let top = y + positive + negative
            let bottom = top + max(1, block.strut.above + block.strut.below)
            var left = block.contentX
            var right = block.contentX + block.contentWidth
            for placed in floats where placed.top < bottom && placed.bottom > top {
                switch placed.side {
                case .left: left = max(left, placed.right)
                case .right: right = min(right, placed.left)
                }
            }
            found = (left - block.contentX, max(0, right - left))
        }
        room = found
        return found
    }

    // Whether the line has room for `width` more. A box made as wide as its words may round to a hair less than they need,
    // which mustn't send the last of them to another line.
    private mutating func fits(_ width: Float) -> Bool {
        lineX + width <= lineRoom().width + 0.01
    }

    // A line that starts too narrow for what's first on it, beside floats, moves down below them until it fits or
    // has nothing beside it.
    private mutating func moveBelowFloats(toFit width: Float) {
        for _ in 0..<floats.count where lineRoom().width < width {
            let top = y + positive + negative
            let block = blocks[blocks.count - 1]
            let bottom = top + max(1, block.strut.above + block.strut.below)
            guard let next = floats.filter({ $0.top < bottom && $0.bottom > top }).map(\.bottom).min(), next > top else {
                return
            }
            settle()
            y = next
            room = nil
            // What's on the line so far takes no room, such as collapsed spaces, but it starts where the line does.
            let start = blocks[blocks.count - 1].contentX + lineRoom().start
            for index in line.indices {
                line[index].x = start
            }
        }
    }

    /// Notes that the block content is being placed in has some `width` wide, in a flow that's measuring.
    mutating func take(width: Float) {
        let block = blocks[blocks.count - 1]
        widest = max(widest, block.contentX + width + block.rightInset - left)
    }

    mutating func append(_ output: Output) {
        boxes += output.boxes
        pieces += output.pieces
        markers += output.markers
        pictures += output.pictures
        positioned += output.positioned
    }

    // MARK: Working it out

    // How far right of its containing block's content a block `width` wide starts. Auto margins share what's left:
    // both centre it, one pushes it to the other side. Inside `<center>`, or a `<div align>`, it moves with the text.
    private func offset(of width: Float, style: Style, in outer: Block) -> Float {
        let containing = outer.contentWidth
        let free = containing - width
        switch (style.margin[3], style.margin[1]) {
        case (.auto, .auto):
            return max(0, free / 2)
        case let (.auto, right):
            return max(0, free - right.resolve(containing))
        case let (left, right):
            let start = left.resolve(containing)
            guard outer.style.alignsBlocks else {
                return start
            }
            return start + max(0, free - start - right.resolve(containing)) * outer.style.textAlign.share
        }
    }

    // A list item's marker, beside content that starts at `contentX`: a number's text ends a space before it, and a
    // bullet sits a little further out.
    private func marker(_ kind: PageLayout.Marker.Kind, style: Style, before contentX: Float) -> PageLayout.Marker {
        let extent = extent(style)
        let x: Float
        switch kind {
        case let .text(text):
            let widths = fonts.widths(of: style.face)
            let width = text.unicodeScalars.reduce(widths(0x20)) { $0 + widths($1.value) } * style.size
            x = contentX - width
        case .disc, .circle, .square:
            x = contentX - style.size * 0.9
        }
        return PageLayout.Marker(kind: kind, x: x, style: style, ascent: extent.ascent, descent: extent.descent)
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
            blocks[index].contentTop = y
        }
    }

    // The word gathered goes on this line if it fits, or on the next; a word wider than a line overflows it, as does
    // every word where lines don't wrap.
    private mutating func commitWord() {
        guard let first = word.first else {
            return
        }
        if lineX == 0 {
            moveBelowFloats(toFit: wordWidth)
        }
        if runs[first.run].style.whiteSpace.wraps, lineX > 0, !fits(wordWidth) {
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
        lineX += character.lead
        defer {
            lineX += character.trail
            if character.trail > 0, hasContent {
                lineEnd = lineX
            }
        }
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
                x: block.contentX + lineRoom().start + lineX,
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
            if !character.isSpace {
                lineEnd = lineX
            }
            startContent()
            let extent = runs[character.run].extent
            above = max(above, extent.above)
            below = max(below, extent.below)
        }
    }

    // The line has something on it: it's at least as tall as its block's own text would make it, CSS's strut.
    private mutating func startContent() {
        guard !hasContent else {
            return
        }
        hasContent = true
        let strut = blocks[blocks.count - 1].strut
        above = max(above, strut.above)
        below = max(below, strut.below)
    }

    // Finishes the line: a line with something drawn on it, or one a `<br>` or a kept newline forces, takes its height
    // and moves the page down. Its content moves along it as its block's `text-align` says.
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
        let block = blocks[blocks.count - 1]
        let lineRoom = room ?? (0, block.contentWidth)
        let share = block.style.textAlign.share
        let shift = share > 0 ? max(0, lineRoom.width - lineEnd) * share : 0
        if hasContent {
            widest = max(widest, block.contentX + lineRoom.start + lineEnd + block.rightInset - left)
        }
        for var piece in line {
            piece.x += shift
            piece.y = y
            piece.height = height
            piece.textTop = y + above - piece.ascent
            pieces.append(piece)
        }
        for placed in linePictures {
            boxes[placed.box].x += shift
            boxes[placed.box].y = y + above - placed.height
            pictures[placed.picture].x += shift
            pictures[placed.picture].y = boxes[placed.box].y + placed.topInset
        }
        if height > 0 {
            for var marker in waitingMarkers {
                marker.textTop = y + above - marker.ascent
                markers.append(marker)
            }
            waitingMarkers.removeAll()
        }
        y += height
        line.removeAll(keepingCapacity: true)
        linePictures.removeAll(keepingCapacity: true)
        lineX = 0
        lineEnd = 0
        above = 0
        below = 0
        hasContent = false
        afterSpace = true
        room = nil
        // Floats wholly above what's to come can't be beside it.
        if floats.contains(where: { $0.bottom <= y }) {
            floats.removeAll { $0.bottom <= y }
        }
        let waiting = waitingFloats
        waitingFloats.removeAll()
        for content in waiting {
            place(content)
        }
    }

    // HTML's whitespace, which collapses; a no-break space doesn't.
    static func isWhitespace(_ unit: UInt16) -> Bool {
        unit == 0x20 || unit == 0x09 || unit == 0x0A || unit == 0x0C || unit == 0x0D
    }
}
