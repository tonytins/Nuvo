/// Flexbox, simplified: what's in a flex container is laid out in rows, which may wrap, or in one column, and shares the
/// room left over, or gives up what's missing, as `flex` says. What's still left goes where `auto` margins, then
/// `justify-content`, put it, and `align-items` and `align-self` place each item across the row or column. `order`
/// isn't read, so items are in the order they're written.
extension Builder {
    /// What's laid out as one item: an element, or a run of text between elements.
    private struct Item {
        enum Content {
            case element(Int)
            case text([Int])
        }
        var content: Content
        var style: Style
        /// Top, right, bottom, left, in pixels; an `auto` margin is none until there's room for it.
        var margin: [Float]
        /// What its padding and borders take across.
        var insets: Float
        var align: Style.AlignItems
        var isImage: Bool
        /// Whether it's an image whose own size isn't known, so it has no shape to stretch.
        var isShapeless = false
    }

    /// One item's size along its container, for ``flexed(_:into:)``, without its margins, padding, and borders.
    struct FlexSize {
        /// What it asks for, before room is shared.
        var base: Float
        var minimum: Float = 0
        var maximum: Float = .infinity
        var grow: Float = 0
        var shrink: Float = 1
        /// What its margins, padding, and borders take.
        var outside: Float = 0

        /// What it takes when nothing is shared.
        var held: Float { held(base) }

        func held(_ size: Float) -> Float { max(minimum, min(maximum, size)) }
    }

    /// Lays out the flex container `index` in `flow`, or, in a flow that's measuring, takes the room it needs.
    mutating func flex(_ index: Int, style: Style, into flow: inout Flow, depth: Int) {
        var outer = style
        outer.holdsMargins = true
        flow.enterBlock(node: index, style: outer)
        flow.placeMarkers()
        notePaddingWidth(of: index, style: style, in: flow)
        let left = flow.contentX
        let top = flow.y
        let width = flow.containingWidth
        let isLayout = flow.purpose == .layout

        let items = items(in: index, style: style, containing: isLayout ? width : 0, flow: &flow, depth: depth)
        guard isLayout else {
            flow.take(width: measure(items, in: style, width: width, purpose: flow.purpose, depth: depth))
            flow.exitBlock()
            return
        }

        var (output, height) = style.flexDirection.isRow
            ? rows(of: items, in: style, width: width, depth: depth)
            : column(of: items, in: style, width: width, depth: depth)
        output.shift(right: left, down: top)
        flow.append(output)
        flow.y = top + height
        flow.exitBlock()
    }

    // MARK: Items

    // What's placed apart goes into `flow` on the way, where the container's content starts, since it isn't an item.
    private mutating func items(
        in container: Int, style: Style, containing: Float, flow: inout Flow, depth: Int
    ) -> [Item] {
        var items: [Item] = []
        var text: [Int] = []
        func endText() {
            // Text that's only whitespace, as between two elements' lines in the code, isn't an item.
            if text.contains(where: { !texts[$0].allSatisfy(Flow.isWhitespace) }) {
                var own = Style(inheriting: style)
                own.display = .block
                items.append(Item(content: .text(text), style: own, margin: [0, 0, 0, 0], insets: 0, align: style.alignItems, isImage: false))
            }
            text = []
        }
        let inside = children[container]
        for child in inside {
            guard let childStyle = self.style(of: child) else {
                text.append(child)
                continue
            }
            if childStyle.display == .none || childStyle.display == .lineBreak {
                continue
            }
            if childStyle.position.isOutOfFlow {
                positioned(child, style: childStyle, into: &flow, depth: depth)
                continue
            }
            endText()
            var inner = childStyle
            // Its own offsets move it once it's placed.
            inner.position = .static
            inner.floating = nil
            inner.clear = []
            inner.holdsMargins = true
            let margin = childStyle.margin.map { $0.resolve(containing) }
            inner.margin = margin.map { .px($0) }
            inner.padding = childStyle.padding.map { .px($0.resolve(containing)) }
            let insets = inner.padding[1].resolve(0) + inner.padding[3].resolve(0) + inner.borderWidth[1] + inner.borderWidth[3]
            var item = Item(
                content: .element(child), style: inner, margin: margin, insets: insets,
                align: childStyle.alignSelf ?? style.alignItems, isImage: names[child] == "img"
            )
            if item.isImage {
                let own = images[child]
                item.isShapeless = !(own.map { $0.width > 0 && $0.height > 0 } ?? false)
                if let height = stretchedHeight(of: item, in: style) {
                    item.style.height = .px(height)
                }
            }
            items.append(item)
        }
        endText()
        return items
    }

    // How tall an image is in a row whose height is set: it's stretched before its width is found, so it keeps its shape.
    private func stretchedHeight(of item: Item, in style: Style) -> Float? {
        guard style.flexDirection.isRow, !style.flexWraps, style.height != .auto, let height = height(of: style),
              stretchesDown(item), !item.isShapeless
        else {
            return nil
        }
        let padding = item.style.padding[0].resolve(0) + item.style.padding[2].resolve(0)
        let border = item.style.borderWidth[0] + item.style.borderWidth[2]
        return max(0, min(item.style.maxHeight ?? .infinity, height - item.margin[0] - item.margin[2] - padding - border))
    }

    // Whether an item is made as tall as its row.
    private func stretchesDown(_ item: Item) -> Bool {
        item.align == .stretch && item.style.height == .auto && autoMargins(of: item, [0, 2]) == 0
    }

    // How narrow and how wide an item's content can be, whatever width its style asks for.
    private mutating func contentWidths(of item: Item, depth: Int) -> (narrowest: Float, widest: Float) {
        let key = switch item.content {
        case let .element(index): index
        case let .text(nodes): nodes[0]
        }
        if let known = itemMeasures[key] {
            return known
        }
        var bare = item
        bare.style.margin = [.px(0), .px(0), .px(0), .px(0)]
        bare.style.width = .auto
        bare.style.minWidth = nil
        bare.style.maxWidth = nil
        var narrow = Flow(width: 0, purpose: .narrowest, fonts: fonts)
        lay(bare, into: &narrow, depth: depth)
        var wide = Flow(width: Self.unbounded, purpose: .widest, fonts: fonts)
        lay(bare, into: &wide, depth: depth)
        let narrowest = max(0, narrow.widest - item.insets)
        let measure = (narrowest: narrowest, widest: max(narrowest, wide.widest - item.insets))
        itemMeasures[key] = measure
        return measure
    }

    // Lays the item alone into `flow`, with its style for that time.
    private mutating func lay(_ item: Item, into flow: inout Flow, depth: Int) {
        switch item.content {
        case let .element(index):
            let laid = styles[index]
            styles[index] = item.style
            lay([index], into: &flow, depth: depth)
            flow.finish()
            flow.holdFloats(in: index, style: item.style)
            styles[index] = laid
        case let .text(nodes):
            lay(nodes, into: &flow, depth: depth)
            flow.finish()
        }
    }

    // MARK: Measuring

    // How narrow or how wide the container's content can be, for a flow that's measuring.
    private mutating func measure(
        _ items: [Item], in style: Style, width: Float, purpose: Flow.Purpose, depth: Int
    ) -> Float {
        var narrowest: Float = 0
        var widest: Float = 0
        for item in items {
            var (least, most) = contentWidths(of: item, depth: depth)
            if case let .px(pixels) = item.style.width {
                least = boxless(pixels, of: item)
                most = least
            }
            if style.flexDirection.isRow, case let .px(pixels)? = item.style.flexBasis {
                most = max(most, pixels)
            }
            let outside = item.insets + item.margin[1] + item.margin[3]
            let limits = limits(of: item, containing: 0)
            least = max(limits.minimum ?? 0, min(limits.maximum, least)) + outside
            most = max(limits.minimum ?? 0, min(limits.maximum, most)) + outside
            if style.flexDirection.isRow {
                narrowest = style.flexWraps ? max(narrowest, least) : narrowest + least
                widest += most
            } else {
                narrowest = max(narrowest, least)
                widest = max(widest, most)
            }
        }
        if style.flexDirection.isRow {
            let gaps = gap(style.columnGap, of: 0) * Float(max(0, items.count - 1))
            narrowest += style.flexWraps ? 0 : gaps
            widest += gaps
        }
        return purpose == .narrowest ? narrowest : max(narrowest, min(widest, width))
    }

    // A table's width, unlike other boxes', takes in its padding and borders; this is an item's without them.
    private func boxless(_ width: Float, of item: Item) -> Float {
        item.style.display == .table ? max(0, width - item.insets) : width
    }

    // A share can't hold an item that's being measured, since there's nothing yet to take it of.
    private func limits(of item: Item, containing: Float) -> (minimum: Float?, maximum: Float) {
        func pixels(_ length: Length?) -> Float? {
            if case .percent? = length, containing <= 0 { nil } else { length?.resolve(containing) }
        }
        return (pixels(item.style.minWidth), pixels(item.style.maxWidth).map { max(0, $0) } ?? .infinity)
    }

    // MARK: Rows

    private mutating func rows(of items: [Item], in style: Style, width: Float, depth: Int) -> (Flow.Output, height: Float) {
        var sizes: [FlexSize] = []
        for item in items {
            let content = contentWidths(of: item, depth: depth)
            let limits = limits(of: item, containing: width)
            let asked = item.style.width == .auto ? nil : boxless(item.style.width.resolve(width), of: item)
            let basis = item.style.flexBasis.map { $0.resolve(width) } ?? asked ?? content.widest
            sizes.append(FlexSize(
                base: min(max(0, basis), Self.unbounded),
                // Unless it says otherwise, an item is never narrower than its longest word, or than the width it asks for.
                minimum: limits.minimum ?? min(content.narrowest, asked ?? .infinity),
                maximum: limits.maximum,
                grow: item.style.flexGrow,
                shrink: item.style.flexShrink,
                outside: item.insets + item.margin[1] + item.margin[3]
            ))
        }

        let gap = gap(style.columnGap, of: width)
        var lines: [Range<Int>] = []
        var start = 0
        var taken: Float = 0
        for at in items.indices {
            let size = sizes[at].held + sizes[at].outside
            // Shares that add up to the whole, such as three of 33.333%, may come out a hair over it.
            if at > start {
                taken += gap
            }
            if style.flexWraps, at > start, taken + size > width + 0.01 {
                lines.append(start..<at)
                start = at
                taken = 0
            }
            taken += size
        }
        if start < items.count {
            lines.append(start..<items.count)
        }

        struct Laid {
            var item: Item
            var output: Flow.Output
            var x: Float
            var width: Float
            var height: Float
            /// From the top of its margin box to its first line's baseline, for one aligned by it.
            var baseline: Float?
        }
        var laid: [[Laid]] = []
        var heights: [Float] = []
        var baselines: [Float] = []
        for line in lines {
            let room = width - gap * Float(line.count - 1)
            let widths = Self.flexed(Array(sizes[line]), into: room)
            var free = room
            for (at, content) in zip(line, widths) {
                free -= content + sizes[at].outside
            }
            // Margins that are `auto` share the room that's left.
            let autos = line.reduce(0) { $0 + autoMargins(of: items[$1], [1, 3]) }
            let auto = autos > 0 ? max(0, free) / Float(autos) : 0
            let spread = autos > 0 ? (before: 0, between: 0) : Self.spread(free, among: line.count, as: style.justifyContent)

            var x = spread.before
            var row: [Laid] = []
            for (at, content) in zip(line, widths) {
                let item = items[at]
                var own = item
                own.style.width = .px(content + (item.style.display == .table ? item.insets : 0))
                own.style.minWidth = nil
                own.style.maxWidth = nil
                let outerWidth = content + sizes[at].outside
                let (output, height) = layApart(own, width: outerWidth, inside: style, depth: depth)
                x += auto * Float(autoMargins(of: item, [3]))
                row.append(Laid(
                    item: item, output: output, x: style.flexDirection.isReversed ? width - x - outerWidth : x,
                    width: outerWidth, height: height,
                    baseline: item.align == .baseline && autoMargins(of: item, [0, 2]) == 0
                        ? baseline(of: output, item, height: height) : nil
                ))
                x += outerWidth + auto * Float(autoMargins(of: item, [1])) + gap + spread.between
            }
            laid.append(row)
            // Items on one baseline may need more room than the tallest of them.
            let above = row.compactMap(\.baseline).max() ?? 0
            let below = row.compactMap { item in item.baseline.map { item.height - $0 } }.max() ?? 0
            baselines.append(above)
            heights.append(max(row.map(\.height).max() ?? 0, above + below))
        }

        let rowGap = self.gap(style.rowGap, of: pixels(style.height))
        // Rows share out the height the container asks for; one that doesn't wrap takes all of it.
        if !lines.isEmpty, let asked = height(of: style) {
            if style.flexWraps {
                let more = max(0, asked - heights.reduce(0, +) - rowGap * Float(heights.count - 1)) / Float(heights.count)
                heights = heights.map { $0 + more }
            } else {
                heights[0] = style.height == .auto ? max(asked, heights[0]) : asked
            }
        }

        var all = Flow.Output()
        var y: Float = 0
        for (at, row) in laid.enumerated() {
            let height = heights[at]
            for var placed in row {
                let room = height - placed.height
                let autos = autoMargins(of: placed.item, [0, 2])
                var down = y
                if autos > 0 {
                    down += max(0, room) / Float(autos) * Float(autoMargins(of: placed.item, [0]))
                } else if let baseline = placed.baseline {
                    down += baselines[at] - baseline
                } else if stretchesDown(placed.item) {
                    stretch(&placed.output, of: placed.item, by: room)
                } else {
                    down += Self.offset(of: placed.item.align, in: room)
                }
                var output = finished(placed.output, placed.item, containing: width)
                output.shift(right: placed.x, down: down)
                all.append(output)
            }
            y += height + rowGap
        }
        // There's none after the last.
        return (all, laid.isEmpty ? 0 : y - rowGap)
    }

    // MARK: Columns

    private mutating func column(of items: [Item], in style: Style, width: Float, depth: Int) -> (Flow.Output, height: Float) {
        let asked = height(of: style)
        var outputs: [Flow.Output] = []
        var sizes: [FlexSize] = []
        var lefts: [Float] = []
        for item in items {
            var own = item
            let limits = limits(of: item, containing: width)
            let outside = item.insets + item.margin[1] + item.margin[3]
            let autos = autoMargins(of: item, [1, 3])
            let isStretched = item.align == .stretch && autos == 0
            var content = item.style.width == .auto ? width - outside : boxless(item.style.width.resolve(width), of: item)
            if item.style.width == .auto, !isStretched {
                // It's as wide as its content.
                let measure = contentWidths(of: item, depth: depth)
                content = min(max(measure.narrowest, content), measure.widest)
            }
            content = max(0, max(limits.minimum ?? 0, min(limits.maximum, content)))
            // Images and tables without a width take their own, unless they're stretched.
            let keepsOwn = item.style.width == .auto
                && (item.style.display == .table || item.isImage) && (!isStretched || item.isShapeless)
            if !keepsOwn {
                own.style.width = .px(content + (item.style.display == .table ? item.insets : 0))
                own.style.minWidth = nil
                own.style.maxWidth = nil
            }
            let (output, height) = layApart(own, width: keepsOwn ? width : content + outside, inside: style, depth: depth)
            outputs.append(output)
            let outerWidth = keepsOwn ? ownWidth(output, of: item) : content + outside
            lefts.append(
                autos > 0
                    ? max(0, width - outerWidth) / Float(autos) * Float(autoMargins(of: item, [3]))
                    : Self.offset(of: item.align, in: width - outerWidth)
            )

            // A share of a height that isn't set is none. An item is never shorter than what's in it, which couldn't
            // be cut off.
            let basis: Float? = switch item.style.flexBasis {
            case let .px(pixels)?: pixels
            case let .percent(share)? where style.height != .auto: (asked ?? 0) * share / 100
            default: nil
            }
            let natural = max(0, height)
            let vertical = height - contentHeight(output, of: item)
            sizes.append(FlexSize(
                base: max(0, min(basis.map { $0 + vertical } ?? natural, Self.unbounded)), minimum: natural,
                grow: item.isImage ? 0 : item.style.flexGrow, shrink: item.style.flexShrink
            ))
        }

        let gap = gap(style.rowGap, of: pixels(style.height))
        let gaps = gap * Float(max(0, items.count - 1))
        let needed = sizes.reduce(gaps) { $0 + $1.held }
        let room = style.height == .auto ? max(asked ?? 0, needed) : asked ?? needed
        let heights = Self.flexed(sizes, into: room - gaps)
        let free = heights.reduce(room - gaps, -)
        // As in a row, `auto` margins take the room first.
        let autos = items.reduce(0) { $0 + autoMargins(of: $1, [0, 2]) }
        let auto = autos > 0 ? max(0, free) / Float(autos) : 0
        let spread = autos > 0 ? (before: 0, between: 0) : Self.spread(free, among: items.count, as: style.justifyContent)
        var all = Flow.Output()
        var y = spread.before
        for at in items.indices {
            var output = outputs[at]
            if !items[at].isImage {
                stretch(&output, of: items[at], by: heights[at] - sizes[at].minimum)
            }
            output = finished(output, items[at], containing: width)
            y += auto * Float(autoMargins(of: items[at], [0]))
            output.shift(right: lefts[at], down: style.flexDirection.isReversed ? room - y - heights[at] : y)
            all.append(output)
            y += heights[at] + auto * Float(autoMargins(of: items[at], [2])) + gap + spread.between
        }
        return (all, max(room, heights.reduce(gaps, +)))
    }

    // MARK: Working it out

    /// What goes before the first of `count` items, and between each, of the room left `free` along their container. When
    /// they need more than there is, they spill out of the end, or of both when they're centred.
    static func spread(_ free: Float, among count: Int, as justify: Style.JustifyContent) -> (before: Float, between: Float) {
        let count = Float(count)
        let shared = max(0, free)
        return switch justify {
        case .start: (0, 0)
        case .center: (free / 2, 0)
        case .end: (free, 0)
        case .spaceBetween: (0, count > 1 ? shared / (count - 1) : 0)
        case .spaceAround: (shared / max(1, count) / 2, shared / max(1, count))
        case .spaceEvenly: (shared / (count + 1), shared / (count + 1))
        }
    }

    // How far across its container an item goes, with `room` left beside it.
    private static func offset(of align: Style.AlignItems, in room: Float) -> Float {
        switch align {
        case .stretch, .start, .baseline: 0
        case .center: room / 2
        case .end: room
        }
    }

    // From the top of an item's margin box, `height` tall, to the baseline of its first line, of text or of a picture in
    // a line; an item without one sits on its bottom edge.
    private func baseline(of output: Flow.Output, _ item: Item, height: Float) -> Float {
        let text = output.pieces.first { $0.height > 0 }.map { $0.textTop + $0.ascent }
        let picture = output.boxes.first { names[$0.node] == "img" && !$0.style.display.isBlock }.map { $0.y + $0.height }
        return [text, picture].compactMap { $0 }.min() ?? height - item.margin[2]
    }

    /// Lays out `item` alone in a flow of its own from 0, 0, `width` wide with its margins, inside a container styled
    /// `style`; with it, how tall its margin box is.
    private mutating func layApart(
        _ item: Item, width: Float, inside style: Style, depth: Int
    ) -> (Flow.Output, height: Float) {
        var outer = style
        outer.alignsBlocks = false
        var flow = Flow(width: width, style: outer, fonts: fonts)
        guard case let .element(index) = item.content else {
            lay(item, into: &flow, depth: depth)
            return (flow.output, flow.height)
        }
        // It's laid out as a static block, but still holds what's placed in it.
        if styles[index]?.position != .static {
            placedApart.insert(index)
        }
        lay(item, into: &flow, depth: depth)
        let height = flow.boxes.first { $0.node == index }.map { $0.y + $0.height + item.margin[2] } ?? flow.height
        return (flow.output, height)
    }

    // What the item holds, moved by its own offsets in a container `containing` wide; a sticky one's is placed once the
    // page is laid out.
    private func finished(_ output: Flow.Output, _ item: Item, containing: Float) -> Flow.Output {
        guard case let .element(index) = item.content, let style = styles[index] else {
            return output
        }
        switch style.position {
        case .sticky:
            return output.sticking(index, style: style)
        case .relative:
            let offset = Flow.relativeOffset(style, containing: containing)
            var moved = output
            moved.shift(right: offset.right, down: offset.down)
            return moved
        default:
            return output
        }
    }

    // How wide an item that took its own width came out, with its margins.
    private func ownWidth(_ output: Flow.Output, of item: Item) -> Float {
        guard case let .element(index) = item.content, let box = output.boxes.first(where: { $0.node == index }) else {
            return 0
        }
        return box.width + item.margin[1] + item.margin[3]
    }

    // How many of the item's margins on `sides` are `auto`; the style it's laid out with has them worked out.
    private func autoMargins(of item: Item, _ sides: [Int]) -> Int {
        guard case let .element(index) = item.content, let style = styles[index] else {
            return 0
        }
        return sides.reduce(0) { $0 + (style.margin[$1] == .auto ? 1 : 0) }
    }

    // A gap in pixels, held to a number far beyond any page's, so many of them still add up to one.
    private func gap(_ gap: Length, of whole: Float?) -> Float {
        min(gap.resolve(whole ?? 0), Self.unbounded)
    }

    private func pixels(_ length: Length) -> Float? {
        if case let .px(pixels) = length { pixels } else { nil }
    }

    // The height a container's style asks of its content, in pixels, if it does.
    private func height(of style: Style) -> Float? {
        if case let .px(pixels) = style.height {
            return max(pixels, style.minHeight)
        }
        return style.minHeight > 0 ? style.minHeight : nil
    }

    private func contentHeight(_ output: Flow.Output, of item: Item) -> Float {
        guard case let .element(index) = item.content, let box = output.boxes.first(where: { $0.node == index }) else {
            return 0
        }
        let padding = item.style.padding
        return box.height - padding[0].resolve(0) - padding[2].resolve(0) - item.style.borderWidth[0] - item.style.borderWidth[2]
    }

    // Only the item's own box changes, or its picture: what's inside it stays at its top.
    private func stretch(_ output: inout Flow.Output, of item: Item, by more: Float) {
        guard case let .element(index) = item.content, let at = output.boxes.firstIndex(where: { $0.node == index }) else {
            return
        }
        guard item.isImage else {
            output.boxes[at].height = max(item.style.minHeight, output.boxes[at].height + more, 0)
            return
        }
        guard !item.isShapeless, let picture = output.pictures.firstIndex(where: { $0.node == index }) else {
            return
        }
        let height = output.pictures[picture].height
        let stretched = max(0, min(item.style.maxHeight ?? .infinity, height + more))
        output.pictures[picture].height = stretched
        output.boxes[at].height += stretched - height
    }

    /// The sizes of `items` side by side in `room`: those that grow share what's left over, or those that shrink give up
    /// what's missing, each held to its limits, with what that frees or takes shared again among the rest.
    static func flexed(_ items: [FlexSize], into room: Float) -> [Float] {
        var sizes = items.map(\.held)
        let outside = items.reduce(0) { $0 + $1.outside }
        let grows = sizes.reduce(outside, +) < room
        var settled = items.map { item in
            grows ? item.grow == 0 || item.base > item.held : item.shrink == 0 || item.base < item.held
        }
        func free() -> Float {
            items.indices.reduce(room - outside) { $0 - (settled[$1] ? sizes[$1] : items[$1].base) }
        }
        let first = free()
        // Each pass settles at least one item. Real pages take a few; a page made to take thousands stops here, with every
        // item inside its limits but the room not shared out exactly.
        for _ in 0..<min(items.count, 100) {
            let open = items.indices.filter { !settled[$0] }
            guard !open.isEmpty else {
                break
            }
            let factors = open.reduce(0) { $0 + (grows ? items[$1].grow : items[$1].shrink) }
            var left = free()
            // Factors that add up to less than 1 share only that much of the room.
            if factors < 1, abs(first * factors) < abs(left) {
                left = first * factors
            }
            // Wider items give up more than narrow ones.
            let weights = open.map { grows ? items[$0].grow : items[$0].shrink * items[$0].base }
            let total = weights.reduce(0, +)
            var over: Float = 0
            var asked = sizes
            for (at, weight) in zip(open, weights) {
                let size = total > 0 ? items[at].base + left * weight / total : items[at].base
                asked[at] = size.isFinite ? size : items[at].held
                sizes[at] = items[at].held(asked[at])
                over += sizes[at] - asked[at]
            }
            for at in open where abs(over) < 0.001 || (over > 0 ? sizes[at] > asked[at] : sizes[at] < asked[at]) {
                settled[at] = true
            }
        }
        return sizes
    }
}
