import Foundation

/// A page laid out: where each element's box is, and where each character of its text goes, in pixels from the
/// page's top-left corner. This is the page map pgmk answers with, and what it draws from, so the two can't
/// drift apart.
///
/// The layout is CSS's normal flow, simplified: blocks stack down the page with their vertical margins collapsed,
/// and take their width, padding, borders, and margins from their style; text, images, and inline elements fill
/// lines, which wrap between words, sit on one baseline, and line up as `text-align` says. List items have markers,
/// and tables are laid out in rows and columns (``Flow`` and `Tables.swift`). Styles come from the ``Cascade``.
public struct PageLayout: Encodable, Sendable {
    /// Where an element is drawn: its border box for a block, and for an inline element, the area of its text on
    /// each line it's on.
    public struct Box: Encodable, Sendable, Equatable {
        public var node: Int
        public var x: Float
        public var y: Float
        public var width: Float
        public var height: Float

        /// How the box is drawn, which the map doesn't carry. An inline element's box draws only its background.
        public var style: Style
        public var drawsBorders: Bool

        enum CodingKeys: String, CodingKey {
            case node, x, y, width, height
        }
    }

    /// A run of text's characters from `start` to `end` (counted in UTF-16, as Nuvo counts them) drawn on one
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

    /// How a node's text looks where it's drawn, for Nuvo's design warnings: its color, the color behind it, its size,
    /// and whether it's bold. A node drawn over different backgrounds has one for each.
    public struct Look: Encodable, Sendable, Hashable {
        public var node: Int
        /// The text's color as it's seen, `#rrggbb`: mixed with what's behind it when it isn't opaque.
        public var color: String
        /// The solid color drawn behind the text, `#rrggbb`; none when a background image is behind it, since what
        /// shows through can't be told.
        public var backdrop: String?
        /// The font's size, in pixels.
        public var size: Float
        public var bold: Bool
    }

    /// A list item's marker, drawn beside its first line. It isn't in the map, since it isn't in the page's text.
    public struct Marker: Sendable, Equatable {
        public enum Kind: Sendable, Equatable {
            case disc
            case circle
            case square
            /// A number, such as `3.` or `iv.`.
            case text(String)
        }

        public var kind: Kind
        /// Where it starts across.
        public var x: Float
        /// The top of its font's ascent on the line it's beside.
        public var textTop: Float = 0
        public var style: Style
        public var ascent: Float
        public var descent: Float
    }

    /// Where an image is drawn: inside its box's padding and borders, which is in ``boxes``.
    public struct Picture: Sendable, Equatable {
        public var node: Int
        public var x: Float
        public var y: Float
        public var width: Float
        public var height: Float
    }

    public var width: Float
    /// How tall the whole page is.
    public var height: Float
    /// What's drawn behind the whole page: the root's background, or the body's, as CSS paints the canvas.
    public var background: Color?
    public var boxes: [PageLayout.Box]
    public var pieces: [Piece]
    public var markers: [Marker]
    public var pictures: [Picture]

    /// What's drawn together, in the order it's drawn: the boxes, then the pictures, markers, and text of each layer
    /// over those of the one before. The page's flow, with its floats, is one layer; each absolutely positioned or
    /// fixed box is another, ordered by `z-index`, those below zero under the flow.
    public struct Layer: Sendable, Equatable {
        public var boxes: Range<Int>
        public var pieces: Range<Int>
        public var markers: Range<Int>
        public var pictures: Range<Int>
        /// How it sticks, when it's a box that sticks to the top.
        public var sticky: Sticky? = nil
    }

    /// A box that sticks to the top as the page is scrolled: where it would be if it didn't, so Nuvo knows what it
    /// will be drawn over.
    public struct Sticky: Encodable, Sendable, Equatable {
        /// Its top, in the flow.
        public var y: Float
        /// How far below the top of what shows it stops: CSS's `top`.
        public var top: Float
    }

    /// A layer as the map has it: its boxes and pieces, each from the first to just past the last.
    private struct MapLayer: Encodable {
        var boxes: [Int]
        var pieces: [Int]
        var sticky: Sticky?
    }

    public var layers: [Layer]

    /// How each node's text looks where it's drawn (``Look``), in the order the nodes are written; `nil`, and left
    /// out of the map, when they weren't asked for.
    public var looks: [Look]?

    /// Each node's text in UTF-16, as pieces count it; empty for an element.
    public let texts: [[UInt16]]

    enum CodingKeys: String, CodingKey {
        case width, height, boxes, pieces, layers, looks
    }

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(width, forKey: .width)
        try container.encode(height, forKey: .height)
        try container.encode(boxes, forKey: .boxes)
        try container.encode(pieces, forKey: .pieces)
        // Most pages are one layer, which says nothing.
        if layers.count > 1 {
            try container.encode(layers.map { layer in
                MapLayer(
                    boxes: [layer.boxes.lowerBound, layer.boxes.upperBound],
                    pieces: [layer.pieces.lowerBound, layer.pieces.upperBound], sticky: layer.sticky
                )
            }, forKey: .layers)
        }
        try container.encodeIfPresent(looks, forKey: .looks)
    }

    /// Lays out `nodes`, which a ``RenderRequest`` has validated, `width` pixels wide. `linked` holds the text of the
    /// stylesheets the page links to, by their `link` element's node, and `images` the sizes of the images it could
    /// read, by their `img` element's node; an image without one is drawn as a placeholder.
    /// `colorScheme` is the look the stylesheets are read for.
    /// `viewportHeight` is how tall the part of the page that shows is, which a fixed box's `bottom` is measured from, and
    /// `vh` units are shares of.
    /// `scrolled` is how far down the page what shows starts, and `coveredTop` how much of its top is covered, which
    /// sticky boxes are placed by.
    /// `findsLooks` says whether to work out ``looks``, and `backgrounds` holds the addresses of the background images
    /// that can be drawn, for them; `nil` takes every one as drawn.
    public init(
        nodes: [RenderRequest.Node], width: Float, viewportHeight: Float = 0, scrolled: Float = 0,
        coveredTop: Float = 0, linked: [Int: String] = [:],
        colorScheme: ColorScheme = .light, images: [Int: ImageSize] = [:], findsLooks: Bool = true, backgrounds: Set<String>? = nil, fonts: any Fonts
    ) {
        var builder = Builder(
            nodes: nodes, linked: linked, colorScheme: colorScheme, images: images,
            viewport: Viewport(width: width, height: viewportHeight), fonts: fonts
        )
        builder.pageWidth = width
        var flow = Flow(width: width, fonts: fonts)
        builder.lay(builder.roots, into: &flow, depth: 0)
        flow.finish()

        self.width = width
        texts = builder.texts
        var page = flow.output
        let placed = Self.place(
            page.positioned, around: page.boxes, nodes: nodes, width: width, viewportHeight: viewportHeight,
            shown: (top: scrolled + coveredTop, bottom: scrolled + viewportHeight)
        )
        page.positioned = []
        let flowLayer = (z: 0, output: page, sticky: Sticky?.none)
        let ordered = placed.filter { $0.z < 0 } + [flowLayer] + placed.filter { $0.z >= 0 }
        boxes = []
        pieces = []
        markers = []
        pictures = []
        layers = []
        var bottom = flow.height
        for (_, output, sticky) in ordered {
            let starts = (boxes.count, pieces.count, markers.count, pictures.count)
            boxes += output.boxes + Self.inlineBoxes(pieces: output.pieces, nodes: nodes, styles: builder.styles)
            pieces += output.pieces
            markers += output.markers
            pictures += output.pictures
            layers.append(Layer(
                boxes: starts.0..<boxes.count, pieces: starts.1..<pieces.count, markers: starts.2..<markers.count,
                pictures: starts.3..<pictures.count, sticky: sticky
            ))
            bottom = output.boxes.reduce(bottom) { max($0, $1.y + $1.height) }
        }
        height = bottom

        // The canvas takes the root's background, or, when it has none, the body's.
        let root = builder.roots.first { builder.names[$0] == "html" }
        let body = root.flatMap { root in builder.children[root].first { builder.names[$0] == "body" } }
        background = root.flatMap { builder.styles[$0]?.background } ?? body.flatMap { builder.styles[$0]?.background }
        if findsLooks {
            looks = Self.looks(
                pieces: pieces, boxes: boxes, layers: layers, texts: texts, canvas: background, drawn: backgrounds,
                height: height
            )
        }
    }

    /// How each piece of text that has more than spaces in it looks, against what's drawn under its middle: the boxes
    /// of its own layer and those below, the last drawn first, down to the first solid color, over the canvas, which
    /// is over white. A background image under it leaves the backdrop unknown, when it's one of `drawn`, or `drawn`
    /// is `nil`; one that can't be drawn, such as a missing file, is passed over, as it is when the page is drawn.
    static func looks(
        pieces: [Piece], boxes: [Box], layers: [Layer], texts: [[UInt16]], canvas: Color?, drawn: Set<String>?,
        height: Float
    ) -> [Look] {
        func shows(_ image: String?) -> Bool {
            guard let image else {
                return false
            }
            return drawn?.contains(image) ?? true
        }
        // Only boxes that paint something can be behind text, and of those, only the ones across its band of the page,
        // so a long page isn't searched whole for every piece. Each band lists its boxes in the order they're drawn.
        let bandHeight: Float = 256
        // Within the page, so a box with an absurd height doesn't make bands without end.
        let lastBand = height.isFinite ? Int((max(0, min(height, 1e9)) / bandHeight).rounded(.down)) : 0
        func band(_ y: Float) -> Int {
            y.isFinite ? min(lastBand, Int((max(0, min(y, 1e9)) / bandHeight).rounded(.down))) : lastBand
        }
        var painted: [Box] = []
        var bands: [Int: [Int]] = [:]
        var seen: Set<Look> = []
        var found: [Look] = []
        let ground = canvas.map { $0.over(.white) } ?? .white
        for layer in layers {
            for box in boxes[layer.boxes] where box.style.background != nil || shows(box.style.backgroundImage) {
                for at in band(box.y)...band(box.y + box.height) {
                    bands[at, default: []].append(painted.count)
                }
                painted.append(box)
            }
            for piece in pieces[layer.pieces] where piece.width > 0 && hasInk(texts[piece.node], from: piece.start, to: piece.end) {
                let x = piece.x + piece.width / 2
                let y = piece.y + piece.height / 2
                var under: [Color] = []
                var image = false
                for box in (bands[band(y)] ?? []).reversed().lazy.map({ painted[$0] }) where x >= box.x && x < box.x + box.width && y >= box.y && y < box.y + box.height {
                    if shows(box.style.backgroundImage) {
                        image = true
                        break
                    }
                    if let color = box.style.background {
                        under.append(color)
                        if color.alpha == 255 {
                            break
                        }
                    }
                }
                let backdrop = under.reversed().reduce(ground) { $1.over($0) }
                let look = Look(
                    node: piece.node, color: piece.style.color.over(backdrop).hexCode, backdrop: image ? nil : backdrop.hexCode,
                    size: piece.style.size, bold: piece.style.face.bold
                )
                if seen.insert(look).inserted {
                    found.append(look)
                }
            }
        }
        return found.sorted { $0.node < $1.node }
    }

    // Whether there's anything to read from start to end: more than spaces, tabs, line ends, and no-break spaces.
    private static func hasInk(_ text: [UInt16], from start: Int, to end: Int) -> Bool {
        guard start >= 0, start < end, end <= text.count else {
            return false
        }
        return text[start..<end].contains { ![9, 10, 12, 13, 32, 0xA0].contains($0) }
    }

    /// Places the boxes laid out apart, each in the padding box of the element it's in, now that it has its size, or in
    /// the page; a sticky box goes where it would have been, or as far from there as keeps it in `shown`. Others go by
    /// their offsets, or where it would have been in the flow for an offset that's `auto`. What's placed
    /// in one is placed after it. The layers come back in the order they're drawn, `z-index` first, then the page's.
    private static func place(
        _ positioned: [Flow.Positioned], around boxes: [Box], nodes: [RenderRequest.Node], width: Float,
        viewportHeight: Float, shown: (top: Float, bottom: Float)
    ) -> [(z: Int, output: Flow.Output, sticky: Sticky?)] {
        var found: [Int: Box] = [:]
        for box in boxes where found[box.node] == nil {
            found[box.node] = box
        }
        var queue = positioned
        var placed: [(order: [Int], output: Flow.Output, sticky: Sticky?)] = []
        func inside(_ output: Flow.Output, stacking: [Int]) -> [Flow.Positioned] {
            output.positioned.map { item in
                var item = item
                item.stacking = stacking
                return item
            }
        }
        var next = 0
        while next < queue.count {
            let item = queue[next]
            next += 1
            var area = (x: Float(0), y: Float(0), width: width, height: viewportHeight)
            if let containing = item.containing, let box = found[containing] {
                let border = box.style.borderWidth
                area = (box.x + border[3], box.y + border[0], box.width - border[1] - border[3], box.height - border[0] - border[2])
            }
            if item.style.position == .sticky {
                var output = item.output
                output.shift(right: item.x, down: item.y)
                var sticky: Sticky?
                if let box = output.boxes.first(where: { $0.node == item.node }) {
                    let holder = holder(of: item.node, nodes: nodes, in: found)
                    output.shift(down: stuck(box, style: item.style, in: holder, shown: shown, viewportHeight: viewportHeight))
                    sticky = item.style.offsets[0].map { Sticky(y: box.y, top: $0.resolve(viewportHeight)) }
                }
                let order = item.stacking + [item.style.zIndex ?? 0]
                queue += inside(output, stacking: order)
                output.positioned = []
                for box in output.boxes where found[box.node] == nil {
                    found[box.node] = box
                }
                placed.append((order, output, sticky))
                continue
            }
            let offsets = item.style.offsets
            let x = offsets[3].map { area.x + $0.resolve(area.width) }
                ?? offsets[1].map { area.x + area.width - $0.resolve(area.width) - item.width }
                ?? item.x
            let y = offsets[0].map { area.y + $0.resolve(area.height) }
                ?? offsets[2].map { area.y + area.height - $0.resolve(area.height) - item.height }
                ?? item.y
            var output = item.output
            output.shift(right: x, down: y)
            let order = item.stacking + [item.style.zIndex ?? 0]
            let ordersItsOwn = item.style.zIndex != nil || item.style.position == .fixed
            queue += inside(output, stacking: ordersItsOwn ? order : item.stacking)
            output.positioned = []
            for box in output.boxes where found[box.node] == nil {
                found[box.node] = box
            }
            placed.append((order, output, nil))
        }
        // What's inside a box that orders its own goes right after it. Sorting keeps the order they're written in among
        // those with one z-index.
        return placed.enumerated().sorted { first, second in
            let (a, b) = (first.element.order, second.element.order)
            return a == b ? first.offset < second.offset : a.lexicographicallyPrecedes(b)
        }.map { (z: $0.element.order[0], output: $0.element.output, sticky: $0.element.sticky) }
    }

    // The box of the nearest block around a sticky one, which it never leaves.
    private static func holder(of node: Int, nodes: [RenderRequest.Node], in found: [Int: Box]) -> Box? {
        var at = nodes[node].parent
        while let element = at {
            if let box = found[element] {
                return box
            }
            at = nodes[element].parent
        }
        return nil
    }

    // How far a sticky `box` moves to stay in `shown`: down to be under its top, or up to be over its bottom, but never
    // out of the content of the block it's in, `holder`. Where both can't be had, the top wins.
    private static func stuck(
        _ box: Box, style: Style, in holder: Box?, shown: (top: Float, bottom: Float), viewportHeight: Float
    ) -> Float {
        var highest = -Float.infinity
        var lowest = Float.infinity
        if let holder {
            let border = holder.style.borderWidth
            let padding = holder.style.padding.map { $0.resolve(holder.width) }
            // What room there is past its margins, or past its box when its margins hang out of the block.
            let above = box.y - (holder.y + border[0] + padding[0])
            let below = holder.y + holder.height - border[2] - padding[2] - (box.y + box.height)
            highest = -max(0, above - max(0, style.margin[0].resolve(holder.width)))
            lowest = max(0, below - max(0, style.margin[2].resolve(holder.width)))
        }
        var move: Float = 0
        if let bottom = style.offsets[2] {
            move = min(0, max(highest, shown.bottom - bottom.resolve(viewportHeight) - box.height - box.y))
        }
        if let top = style.offsets[0] {
            move = max(move, min(lowest, shown.top + top.resolve(viewportHeight) - box.y))
        }
        return move.isFinite ? move : 0
    }

    /// Drops the advances of pieces outside `top` to `bottom`, so the map carries them only for what's drawn.
    public mutating func keepAdvances(from top: Float, to bottom: Float) {
        for index in pieces.indices where pieces[index].y >= bottom || pieces[index].y + pieces[index].height <= top {
            pieces[index].advances = []
        }
    }

    /// The page's stylesheets in the order it has them: each `<style>`'s text, and the text of each stylesheet a
    /// `<link>` names that Nuvo sent, leaving out those whose `media` isn't for screens in `colorScheme`.
    static func sheets(
        nodes: [RenderRequest.Node], children: [[Int]], linked: [Int: String], colorScheme: ColorScheme
    ) -> [StyleSheet] {
        var sheets: [StyleSheet] = []
        for (index, node) in nodes.enumerated() {
            guard let name = node.name?.lowercased(), name == "style" || name == "link" else {
                continue
            }
            let attributes = node.attributes ?? [:]
            if let media = attributes["media"], !StyleSheet.isForScreens(media.lowercased(), in: colorScheme) {
                continue
            }
            if name == "style" {
                sheets.append(StyleSheet(children[index].compactMap { nodes[$0].text }.joined(), colorScheme: colorScheme))
            } else if let text = linked[index],
                      (attributes["rel"] ?? "").lowercased().split(separator: " ").contains("stylesheet") {
                sheets.append(StyleSheet(text, colorScheme: colorScheme))
            }
        }
        return sheets
    }

    /// The boxes of inline elements: on each line, the union of the text inside them, out to their padding, which
    /// their background covers: above and below on each line, and before the first and after the last. An element
    /// with no text, such as an empty `<b></b>`, has none.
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
                    lines.append(Box(node: element, x: piece.x, y: top, width: piece.width, height: bottom - top, style: style, drawsBorders: false))
                }
                found[element] = lines
                at = nodes[element].parent
            }
        }
        for (element, lines) in found {
            guard let style = styles[element] else {
                continue
            }
            let padding = style.padding.map { $0.resolve(0) }
            var grown = lines
            for index in grown.indices {
                grown[index].y -= padding[0]
                grown[index].height += padding[0] + padding[2]
            }
            if let first = grown.indices.first, let last = grown.indices.last {
                grown[first].x -= padding[3]
                grown[first].width += padding[3]
                grown[last].width += padding[1]
            }
            found[element] = grown
        }
        return found.keys.sorted().flatMap { found[$0] ?? [] }
    }
}

/// An image's own size, in pixels, which pgmk reads from its file.
public struct ImageSize: Sendable, Equatable {
    public var width: Float
    public var height: Float

    public init(width: Float, height: Float) {
        self.width = width
        self.height = height
    }
}

/// Walks a page's nodes into flows, working out each element's style the first time it's met. A table walks its
/// cells more than once, to measure them and then to lay them out, so the walk is separate from the page's flow.
struct Builder {
    let nodes: [RenderRequest.Node]
    /// Each element's name in lower case; `nil` for text.
    let names: [String?]
    let children: [[Int]]
    let roots: [Int]
    /// Each node's text in UTF-16; empty for an element.
    let texts: [[UInt16]]
    let images: [Int: ImageSize]
    let fonts: any Fonts
    private let cascade: Cascade
    private var infos: [ElementInfo?]
    /// Each element's style, once it's met. A box laid out apart has another for that time.
    var styles: [Style?]

    // Selectors look only at an element and what it's inside, so elements with the same name and attributes, in
    // parents that are alike in the same way, have the same style; each such kind is worked out once.
    private struct Kind: Hashable {
        var parent: Int
        var name: String
        var attributes: [String: String]
    }
    private var kinds: [Kind: Int] = [:]
    private var kindStyles: [Style] = []
    private var kindOf: [Int]

    /// List items' numbers, worked out a list at a time.
    private var numbers: [Int: Int] = [:]
    /// Tables' rows and cells, and the narrowest and widest tables and cells can be, worked out once each.
    var grids: [Int: Grid] = [:]
    var measures: [Int: (narrowest: Float, widest: Float)] = [:]
    /// Floats' narrowest and widest margin boxes, worked out once each.
    var floatMeasures: [Int: (narrowest: Float, widest: Float)] = [:]
    /// How narrow and how wide the content of each item in a flex container can be, by its first node.
    var itemMeasures: [Int: (narrowest: Float, widest: Float)] = [:]
    /// How wide the padding box of each positioned block met so far is, for what's placed in it.
    var paddingWidths: [Int: Float] = [:]
    /// The boxes placed apart, which are laid out as static blocks in their own flows but still hold what's placed in
    /// them.
    var placedApart: Set<Int> = []
    /// How wide the page is laid out: what a fixed box, or one with no positioned block around it, is placed in.
    var pageWidth: Float = 0

    /// How deep tables, floats, and flex containers are laid out apart from the flow they're in. Each level lays out the
    /// next by calling back into the walk, so it's bounded; those deeper still are laid out as blocks.
    static let maximumNesting = 16

    /// The size an image that can't be read, and has no size of its own, takes.
    static let placeholderSide: Float = 16

    init(
        nodes: [RenderRequest.Node], linked: [Int: String], colorScheme: ColorScheme, images: [Int: ImageSize],
        viewport: Viewport, fonts: any Fonts
    ) {
        self.nodes = nodes
        self.images = images
        self.fonts = fonts
        names = nodes.map { $0.name?.lowercased() }
        var children = [[Int]](repeating: [], count: nodes.count)
        var roots: [Int] = []
        for (index, node) in nodes.enumerated() {
            if let parent = node.parent, parent >= 0, parent < index {
                children[parent].append(index)
            } else {
                roots.append(index)
            }
        }
        self.children = children
        self.roots = roots
        texts = nodes.map { $0.text.map { Array($0.utf16) } ?? [] }
        cascade = Cascade(
            sheets: PageLayout.sheets(nodes: nodes, children: children, linked: linked, colorScheme: colorScheme),
            viewport: viewport
        )
        infos = [ElementInfo?](repeating: nil, count: nodes.count)
        styles = [Style?](repeating: nil, count: nodes.count)
        kindOf = [Int](repeating: -1, count: nodes.count)
    }

    /// The style of the element `index`, worked out the first time; `nil` for text. Its parent's is worked out
    /// first, since walks go down the page.
    mutating func style(of index: Int) -> Style? {
        if let known = styles[index] {
            return known
        }
        guard let name = names[index] else {
            return nil
        }
        let node = nodes[index]
        let outer = node.parent.flatMap { styles[$0] } ?? Style.page
        let attributes = node.attributes ?? [:]
        infos[index] = ElementInfo(name: name, attributes: attributes)
        let kind = Kind(parent: node.parent.map { kindOf[$0] } ?? -1, name: name, attributes: attributes)
        let style: Style
        if let known = kinds[kind] {
            style = kindStyles[known]
            kindOf[index] = known
        } else {
            let infos = infos
            let nodes = nodes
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
        return style
    }

    /// Lays `roots`, and what's inside them, into `flow`, `depth` tables and floats deep.
    mutating func lay(_ roots: [Int], into flow: inout Flow, depth: Int) {
        // Walked with a stack, not recursion, so a page nested thousands deep can't overflow the call stack.
        enum Step {
            case enter(Int)
            case exit(Int)
        }
        var steps: [Step] = roots.reversed().map { .enter($0) }
        while let step = steps.popLast() {
            switch step {
            case let .enter(index):
                guard let style = style(of: index) else {
                    let outer = nodes[index].parent.flatMap { styles[$0] } ?? Style.page
                    flow.add(text: texts[index], node: index, style: outer, skippingLeadingNewline: startsPreformatted(index))
                    continue
                }
                if style.display == .none {
                    continue
                }
                if style.position.isOutOfFlow, depth < Self.maximumNesting {
                    positioned(index, style: style, into: &flow, depth: depth + 1)
                    continue
                }
                if let side = style.floating, depth < Self.maximumNesting {
                    float(index, style: style, side: side, into: &flow, depth: depth + 1)
                    continue
                }
                if names[index] == "img" {
                    image(index, style: style, into: &flow)
                    continue
                }
                switch style.display {
                case .lineBreak:
                    flow.lineBreak(style: style)
                    continue
                case .inline:
                    flow.startInline(room: Self.inlineRoom(style, side: 3, containing: flow.containingWidth))
                case .table where depth < Self.maximumNesting:
                    table(index, style: style, into: &flow, depth: depth + 1)
                    continue
                case .flex where depth < Self.maximumNesting:
                    flex(index, style: style, into: &flow, depth: depth + 1)
                    continue
                case .listItem:
                    flow.enterBlock(node: index, style: style, marker: marker(of: index, style: style))
                default:
                    // Blocks, and parts of tables outside one, or in one nested too deep, as blocks.
                    flow.enterBlock(node: index, style: style)
                }
                notePaddingWidth(of: index, style: style, in: flow)
                steps.append(.exit(index))
                steps.append(contentsOf: children[index].reversed().map { .enter($0) })
            case let .exit(index):
                if styles[index]?.display.isBlock == true {
                    flow.exitBlock()
                } else if let style = styles[index], style.display == .inline {
                    flow.endInline(room: Self.inlineRoom(style, side: 1, containing: flow.containingWidth))
                }
            }
        }
    }

    /// Notes how wide the box just entered is, if it may hold boxes placed apart.
    mutating func notePaddingWidth(of index: Int, style: Style, in flow: Flow) {
        if style.position != .static || placedApart.contains(index), style.display.isBlock,
           let box = flow.boxes.last, box.node == index {
            paddingWidths[index] = max(0, box.width - style.borderWidth[1] - style.borderWidth[3])
        }
    }

    /// The room an inline element takes on one side, 1 for right or 3 for left: its margin, border, and padding.
    static func inlineRoom(_ style: Style, side: Int, containing: Float) -> Float {
        style.margin[side].resolve(containing) + style.borderWidth[side] + style.padding[side].resolve(containing)
    }

    // MARK: Floats

    /// Lays out the float `index` in a flow of its own, as wide as its style says or, when it says nothing, as wide
    /// as its content needs up to the room there is, CSS's shrink-to-fit; then places it in `flow`. A flow that's
    /// measuring takes only its width.
    private mutating func float(_ index: Int, style: Style, side: Style.Side, into flow: inout Flow, depth: Int) {
        let outer = nodes[index].parent.flatMap { styles[$0] } ?? Style.page
        let containing: Float = flow.purpose == .layout ? flow.containingWidth : 0
        // Laid out as the block it is in a flow as wide as its margin box, so shares are worked out here, against the
        // block it's in, and auto margins are none, as CSS has them for floats.
        var inner = style
        inner.floating = nil
        inner.holdsMargins = true
        if style.position == .sticky {
            // It's placed once the page is laid out, but still holds what's placed in it.
            inner.position = .static
            placedApart.insert(index)
        }
        inner.margin = style.margin.map { $0 == .auto ? .px(0) : .px($0.resolve(containing)) }
        inner.padding = style.padding.map { .px($0.resolve(containing)) }
        if case .percent = style.width {
            inner.width = flow.purpose == .layout ? .px(style.width.resolve(containing)) : .auto
        }
        inner.maxWidth = style.maxWidth.map { .px($0.resolve(containing)) }
        inner.minWidth = style.minWidth.map { .px($0.resolve(containing)) }

        let margins = inner.margin[1].resolve(0) + inner.margin[3].resolve(0)
        let insets = inner.padding[1].resolve(0) + inner.padding[3].resolve(0) + inner.borderWidth[1] + inner.borderWidth[3]
        let width: Float
        if case let .px(pixels) = inner.width, names[index] != "img" {
            var content = pixels
            if case let .px(maximum)? = inner.maxWidth {
                content = min(content, maximum)
            }
            if case let .px(minimum)? = inner.minWidth {
                content = max(content, minimum)
            }
            // A table's width is its whole box's.
            width = max(0, content) + (inner.display == .table ? 0 : insets) + margins
        } else {
            let measure = measureFloat(index, style: inner, outer: outer, depth: depth)
            width = switch flow.purpose {
            case .narrowest: measure.narrowest
            case .widest: measure.widest
            case .layout: min(max(measure.narrowest, containing), measure.widest)
            }
        }
        guard flow.purpose == .layout else {
            flow.addMeasuredFloat(width: width)
            return
        }

        var own = Flow(width: width, style: outer, fonts: fonts)
        let laid = styles[index]
        styles[index] = inner
        lay([index], into: &own, depth: depth)
        own.finish()
        own.holdFloats(in: index, style: inner)
        styles[index] = laid
        // Its margin box, which is what's beside the flow; what overflows a height it sets is drawn, but takes no room.
        let height = own.boxes.first { $0.node == index }.map { $0.y + $0.height + inner.margin[2].resolve(0) } ?? own.height
        flow.addFloat(Flow.FloatContent(
            side: side, clear: style.clear, width: width, height: height,
            output: style.position == .sticky ? own.output.sticking(index, style: style) : own.output
        ))
    }

    // MARK: Positioned boxes

    /// Lays out the absolutely positioned or fixed box `index` in a flow of its own, as wide as its style says, as
    /// wide as its `left` and `right` leave, or shrunk to its content, and notes it in `flow` to be placed once the
    /// page is laid out. It takes no room in the flow, nor in one that's measuring.
    mutating func positioned(_ index: Int, style: Style, into flow: inout Flow, depth: Int) {
        guard flow.purpose == .layout else {
            return
        }
        let containing = containingBlock(of: index, style: style)
        let width = containing.flatMap { paddingWidths[$0] } ?? pageWidth
        let outer = nodes[index].parent.flatMap { styles[$0] } ?? Style.page
        var inner = style
        inner.position = .static
        inner.holdsMargins = true
        inner.margin = style.margin.map { $0 == .auto ? .px(0) : .px($0.resolve(width)) }
        inner.padding = style.padding.map { .px($0.resolve(width)) }
        if case .percent = style.width {
            inner.width = .px(style.width.resolve(width))
        }
        inner.maxWidth = style.maxWidth.map { .px($0.resolve(width)) }
        inner.minWidth = style.minWidth.map { .px($0.resolve(width)) }

        let margins = inner.margin[1].resolve(0) + inner.margin[3].resolve(0)
        let insets = inner.padding[1].resolve(0) + inner.padding[3].resolve(0) + inner.borderWidth[1] + inner.borderWidth[3]
        let left = style.offsets[3]?.resolve(width)
        let right = style.offsets[1]?.resolve(width)
        var outerWidth: Float
        if case let .px(pixels) = inner.width, names[index] != "img" {
            outerWidth = pixels + (inner.display == .table ? 0 : insets) + margins
        } else if let left, let right, names[index] != "img" {
            outerWidth = width - left - right
        } else {
            let measure = measureFloat(index, style: inner, outer: outer, depth: depth)
            outerWidth = min(max(measure.narrowest, width - (left ?? 0) - (right ?? 0)), measure.widest)
        }
        // max- and min-width hold the content's width, as they do in the flow, and win over what's worked out above.
        var content = outerWidth - (inner.display == .table ? 0 : insets) - margins
        if case let .px(maximum)? = inner.maxWidth {
            content = min(content, maximum)
        }
        if case let .px(minimum)? = inner.minWidth {
            content = max(content, minimum)
        }
        outerWidth = max(0, content) + (inner.display == .table ? 0 : insets) + margins
        if inner.width == .auto, names[index] != "img" {
            inner.width = .px(max(0, content))
        }

        placedApart.insert(index)
        var own = Flow(width: outerWidth, style: outer, fonts: fonts)
        let laid = styles[index]
        styles[index] = inner
        lay([index], into: &own, depth: depth)
        own.finish()
        own.holdFloats(in: index, style: inner)
        styles[index] = laid
        let height = own.boxes.first { $0.node == index }.map { $0.y + $0.height + inner.margin[2].resolve(0) } ?? own.height
        flow.addPositioned(Flow.Positioned(
            node: index, output: own.output, width: outerWidth, height: height, x: 0, y: 0, style: style,
            containing: containing
        ))
    }

    /// The element an absolutely positioned box is placed in: the nearest around it that's positioned, or `nil` for
    /// the page, which a fixed box is always placed in, as on a page that isn't scrolled.
    private func containingBlock(of index: Int, style: Style) -> Int? {
        guard style.position == .absolute else {
            return nil
        }
        var at = nodes[index].parent
        while let element = at {
            if let outer = styles[element], outer.position != .static || placedApart.contains(element), outer.display.isBlock {
                return element
            }
            at = nodes[element].parent
        }
        return nil
    }

    // How narrow and how wide a float's margin box can be: its content laid out as narrow as it goes, then on as few
    // lines as it can. Its style is `inner`, which doesn't float, for the time it's measured.
    private mutating func measureFloat(_ index: Int, style inner: Style, outer: Style, depth: Int) -> (narrowest: Float, widest: Float) {
        if let known = floatMeasures[index] {
            return known
        }
        let laid = styles[index]
        styles[index] = inner
        var narrow = Flow(width: 0, style: outer, purpose: .narrowest, fonts: fonts)
        lay([index], into: &narrow, depth: depth)
        narrow.finish()
        var wide = Flow(width: Self.unbounded, style: outer, purpose: .widest, fonts: fonts)
        lay([index], into: &wide, depth: depth)
        wide.finish()
        styles[index] = laid
        let measure = (narrowest: narrow.widest, widest: max(narrow.widest, wide.widest))
        floatMeasures[index] = measure
        return measure
    }

    // HTML drops a newline right after `<pre>`'s start tag, which is the start of its first run of text.
    private func startsPreformatted(_ text: Int) -> Bool {
        guard let parent = nodes[text].parent, ["pre", "listing", "textarea"].contains(names[parent]) else {
            return false
        }
        return children[parent].first == text
    }

    // An image takes the size its style or attributes give it, keeping its own shape where only one side is given,
    // then is held to its `max-width` and `max-height`.
    private func image(_ index: Int, style: Style, into flow: inout Flow) {
        let containing = flow.containingWidth
        let own = images[index].flatMap { $0.width > 0 && $0.height > 0 ? $0 : nil }
        var width: Float? = style.width == .auto ? nil : style.width.resolve(containing)
        var height: Float? = if case let .px(pixels) = style.height { pixels } else { nil }
        switch (width, height, own) {
        case let (given?, nil, own?):
            height = given * own.height / own.width
        case let (nil, given?, own?):
            width = given * own.width / own.height
        case let (nil, nil, own?):
            width = own.width
            height = own.height
        default:
            break
        }
        var drawnWidth = width ?? height ?? Self.placeholderSide
        var drawnHeight = height ?? width ?? Self.placeholderSide
        if let maximum = style.maxWidth?.resolve(containing), drawnWidth > maximum, drawnWidth > 0 {
            drawnHeight *= max(0, maximum) / drawnWidth
            drawnWidth = max(0, maximum)
        }
        if let maximum = style.maxHeight, drawnHeight > maximum, drawnHeight > 0 {
            drawnWidth *= maximum / drawnHeight
            drawnHeight = maximum
        }
        drawnWidth = min(max(0, drawnWidth), RenderRequest.maximumSide * 4)
        drawnHeight = min(max(0, drawnHeight), RenderRequest.maximumSide * 4)
        if style.display.isBlock {
            flow.addBlockImage(node: index, style: style, width: drawnWidth, height: drawnHeight)
        } else {
            flow.addImage(node: index, style: style, width: drawnWidth, height: drawnHeight)
        }
    }

    // MARK: Lists

    private mutating func marker(of item: Int, style: Style) -> PageLayout.Marker.Kind? {
        switch style.listStyle {
        case .none: nil
        case .disc: .disc
        case .circle: .circle
        case .square: .square
        default: .text(Self.format(number(of: item), as: style.listStyle) + ".")
        }
    }

    // A list item's number: the one after the item before it, or its `value`; the first is its list's `start`, and
    // in a `reversed` list they count down.
    private mutating func number(of item: Int) -> Int {
        if let known = numbers[item] {
            return known
        }
        guard let list = nodes[item].parent else {
            return 1
        }
        let attributes = nodes[list].attributes ?? [:]
        let items = children[list].filter { names[$0] == "li" || $0 == item }
        let ordered = names[list] == "ol"
        let reversed = ordered && attributes["reversed"] != nil
        let start = ordered ? attributes["start"].flatMap { Int($0.trimmingCharacters(in: .whitespaces)) } : nil
        var next = start ?? (reversed ? items.count : 1)
        for child in items {
            if let value = nodes[child].attributes?["value"].flatMap({ Int($0.trimmingCharacters(in: .whitespaces)) }) {
                next = value
            }
            numbers[child] = next
            next = reversed ? next &- 1 : next &+ 1
        }
        return numbers[item] ?? 1
    }

    /// `number` written as `style` writes it; as a plain number where letters or Roman numerals can't write it.
    static func format(_ number: Int, as style: Style.ListStyle) -> String {
        switch style {
        case .lowerAlpha, .upperAlpha:
            guard number > 0 else {
                return String(number)
            }
            var letters: [Character] = []
            var rest = number
            while rest > 0 {
                rest -= 1
                letters.append(Character(Unicode.Scalar(UInt8(97 + rest % 26))))
                rest /= 26
            }
            let text = String(letters.reversed())
            return style == .upperAlpha ? text.uppercased() : text
        case .lowerRoman, .upperRoman:
            guard (1...3999).contains(number) else {
                return String(number)
            }
            let numerals: [(Int, String)] = [
                (1000, "m"), (900, "cm"), (500, "d"), (400, "cd"), (100, "c"), (90, "xc"), (50, "l"), (40, "xl"),
                (10, "x"), (9, "ix"), (5, "v"), (4, "iv"), (1, "i"),
            ]
            var text = ""
            var rest = number
            for (value, numeral) in numerals {
                while rest >= value {
                    text += numeral
                    rest -= value
                }
            }
            return style == .upperRoman ? text.uppercased() : text
        default:
            return String(number)
        }
    }
}
