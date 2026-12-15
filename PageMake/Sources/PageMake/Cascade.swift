import Foundation

/// Works out each element's ``Style``, as CSS's cascade does: the built-in stylesheet first, then what the page's
/// attributes such as `bgcolor` ask for, then the page's stylesheets, then its `style` attributes, with `!important`
/// above each; within each, the more specific selector, then the later rule, wins.
public struct Cascade: Sendable {
    // Where a declaration comes from; a later one wins.
    private enum Tier: Int, Comparable {
        case builtIn, attributes, page, styleAttribute, importantPage, importantStyleAttribute

        static func < (lhs: Tier, rhs: Tier) -> Bool { lhs.rawValue < rhs.rawValue }
    }

    private struct Entry: Sendable {
        var selector: Selector
        var declarations: [Declaration]
        var page: Bool
        var order: Int
    }

    // Rules by what their selector's rightmost compound needs, so an element is checked only against rules it might
    // match.
    private var byId: [String: [Entry]] = [:]
    private var byClass: [String: [Entry]] = [:]
    private var byTag: [String: [Entry]] = [:]
    private var anything: [Entry] = []
    private let viewport: Viewport

    /// The stylesheet browsers share, simplified to what pgmk draws.
    public static let builtIn = StyleSheet("""
        html, address, blockquote, body, center, dialog, div, figure, figcaption, footer, form, header, hr, legend,
        listing, main, p, plaintext, pre, xmp, search, article, aside, h1, h2, h3, h4, h5, h6, hgroup, nav, section,
        dd, dl, dt, menu, dir, ol, ul, fieldset, details, summary, optgroup { display: block }
        li { display: list-item }
        head, title, meta, link, base, style, script, template, noscript, area, param, source, track,
        datalist, colgroup, col { display: none }
        table { display: table; border-spacing: 2px; border-color: gray }
        caption { display: table-caption; text-align: center }
        thead, tbody, tfoot { display: table-row-group }
        tr { display: table-row }
        td, th { display: table-cell; padding: 1px }
        th { text-align: -webkit-center }
        body { margin: 8px }
        p, dl, figure, pre, listing, xmp, plaintext, blockquote { margin-top: 1em; margin-bottom: 1em }
        blockquote, figure { margin-left: 40px; margin-right: 40px }
        address, cite, dfn, em, i, var { font-style: italic }
        b, strong, th { font-weight: bold }
        h1 { font-size: 2em; margin-top: 0.67em; margin-bottom: 0.67em; font-weight: bold }
        h2 { font-size: 1.5em; margin-top: 0.83em; margin-bottom: 0.83em; font-weight: bold }
        h3 { font-size: 1.17em; margin-top: 1em; margin-bottom: 1em; font-weight: bold }
        h4 { font-size: 1em; margin-top: 1.33em; margin-bottom: 1.33em; font-weight: bold }
        h5 { font-size: 0.83em; margin-top: 1.67em; margin-bottom: 1.67em; font-weight: bold }
        h6 { font-size: 0.67em; margin-top: 2.33em; margin-bottom: 2.33em; font-weight: bold }
        pre, listing, xmp, plaintext, code, kbd, samp, tt { font-family: monospace }
        pre, listing, xmp, plaintext { white-space: pre }
        center { text-align: -webkit-center }
        ul, ol, menu, dir { margin-top: 1em; margin-bottom: 1em; padding-left: 40px }
        ul, menu, dir { list-style-type: disc }
        ol { list-style-type: decimal }
        ul ul, ul ol, ol ul, ol ol, ul menu, menu ul { margin-top: 0; margin-bottom: 0 }
        ul ul, ol ul, menu ul, ul menu { list-style-type: circle }
        ul ul ul, ul ol ul, ol ul ul, ol ol ul { list-style-type: square }
        dd { margin-left: 40px }
        a:link { color: #0000EE; text-decoration: underline }
        u, ins { text-decoration: underline }
        s, strike, del { text-decoration: line-through }
        small, sub, sup { font-size: smaller }
        big { font-size: larger }
        mark { background-color: yellow; color: black }
        hr { border: 1px inset gray; margin: 0.5em auto }
        """)

    /// A cascade of the built-in stylesheet and `sheets`, the page's, in the order the page has them, for a page seen
    /// through `viewport`.
    public init(sheets: [StyleSheet], viewport: Viewport) {
        self.viewport = viewport
        var order = 0
        for (page, sheet) in [(false, Self.builtIn)] + sheets.map({ (true, $0) }) {
            for rule in sheet.rules {
                for selector in rule.selectors {
                    let entry = Entry(selector: selector, declarations: rule.declarations, page: page, order: order)
                    order += 1
                    let key = selector.compounds[0]
                    if let id = key.id {
                        byId[id, default: []].append(entry)
                    } else if let first = key.classes.first {
                        byClass[first, default: []].append(entry)
                    } else if let tag = key.tag {
                        byTag[tag, default: []].append(entry)
                    } else {
                        anything.append(entry)
                    }
                }
            }
        }
    }

    /// The style of `element`, whose details and parent `info` and `parent` give, inside one styled `outer`.
    public func style(
        of element: Int,
        attributes: [String: String],
        inside outer: Style,
        info: (Int) -> ElementInfo?,
        parent: (Int) -> Int?
    ) -> Style {
        guard let details = info(element) else {
            return Style(inheriting: outer)
        }
        var candidates = anything
        if let id = details.id {
            candidates += byId[id] ?? []
        }
        for name in details.classes {
            candidates += byClass[name] ?? []
        }
        candidates += byTag[details.name] ?? []

        // Each declaration that applies, with what decides it: tier, specificity, then order.
        var found: [(tier: Tier, specificity: Int, order: Int, declaration: Declaration)] = []
        for entry in candidates where entry.selector.matches(element, info: info, parent: parent) {
            for declaration in entry.declarations {
                let tier: Tier = !entry.page ? .builtIn : declaration.important ? .importantPage : .page
                found.append((tier, entry.selector.specificity, entry.order, declaration))
            }
        }
        // A cell takes some of its looks from its table's attributes, such as `cellpadding`.
        var table: [String: String]?
        if details.name == "td" || details.name == "th" {
            var at = parent(element)
            for _ in 0..<3 {
                guard let index = at, let outer = info(index) else {
                    break
                }
                if outer.name == "table" {
                    table = outer.tableAttributes
                    break
                }
                at = parent(index)
            }
        }
        for declaration in Self.hints(name: details.name, attributes: attributes, table: table) {
            found.append((.attributes, 0, 0, declaration))
        }
        if let inline = attributes["style"] {
            for declaration in Declaration.list(inline) {
                found.append((declaration.important ? .importantStyleAttribute : .styleAttribute, 0, 0, declaration))
            }
        }
        // Stable, so declarations of one rule keep their order, and the last of a property wins.
        let ordered = found.enumerated().sorted { first, second in
            let a = first.element
            let b = second.element
            if a.tier != b.tier {
                return a.tier < b.tier
            }
            if a.specificity != b.specificity {
                return a.specificity < b.specificity
            }
            if a.order != b.order {
                return a.order < b.order
            }
            return first.offset < second.offset
        }
        var values: [String: String] = [:]
        for item in ordered {
            values[item.element.declaration.property] = item.element.declaration.value
        }
        return Self.compute(values, name: details.name, inside: outer, viewport: viewport)
    }

    // MARK: Attributes

    private static let fontSizes: [Float] = [10, 13, 16, 18, 24, 32, 48]

    /// What HTML's presentational attributes ask for, as CSS, which a page's stylesheets override. A cell's `table`
    /// holds its table's attributes.
    static func hints(name: String, attributes: [String: String], table: [String: String]? = nil) -> [Declaration] {
        var hints: [Declaration] = []
        func hint(_ property: String, _ value: String) {
            for (longhand, part) in Shorthands.expand(property: property, value: value) {
                hints.append(Declaration(property: longhand, value: part))
            }
        }
        // A length as HTML's attributes write one: pixels without a unit, or a share.
        func length(_ text: String?) -> String? {
            guard let text = text?.trimmingCharacters(in: .whitespaces), !text.isEmpty else {
                return nil
            }
            if text.hasSuffix("%"), let share = Float(text.dropLast()), share >= 0 {
                return "\(share)%"
            }
            let digits = text.prefix { $0.isNumber || $0 == "." }
            return Float(digits).map { "\($0)px" }
        }
        let cells: Set<String> = ["td", "th"]
        let rows: Set<String> = ["tr", "thead", "tbody", "tfoot"]

        if attributes["hidden"] != nil {
            hint("display", "none")
        }
        if ["body", "table", "tr", "td", "th"].contains(name), let color = attributes["bgcolor"] {
            hint("background-color", color)
        }
        if name == "body", let color = attributes["text"] {
            hint("color", color)
        }
        if name == "font" {
            if let color = attributes["color"] {
                hint("color", color)
            }
            if let face = attributes["face"] {
                hint("font-family", face)
            }
            if let size = attributes["size"]?.trimmingCharacters(in: .whitespaces), let number = Int(size.filter { $0 != "+" }) {
                // 1 to 7, or relative to 3 with a sign.
                let relative = size.hasPrefix("+") || size.hasPrefix("-")
                let index = min(7, max(1, relative ? 3 + number : number)) - 1
                hint("font-size", "\(fontSizes[index])px")
            }
        }
        if ["table", "td", "th", "hr", "col", "img"].contains(name), let width = length(attributes["width"]) {
            hint("width", width)
        }
        if ["table", "td", "th", "tr", "img"].contains(name), let height = length(attributes["height"]) {
            hint("height", height)
        }

        // Alignment: `<div align>` and cells move what's inside them with their text, as `<center>` does; a
        // paragraph's or heading's moves only its text.
        if let align = attributes["align"]?.trimmingCharacters(in: .whitespaces).lowercased(),
           ["left", "right", "center", "middle", "justify"].contains(align) {
            let side = align == "middle" ? "center" : align
            if name == "div" || cells.contains(name) || rows.contains(name) {
                hint("text-align", side == "justify" ? side : "-webkit-\(side)")
            } else if ["p", "h1", "h2", "h3", "h4", "h5", "h6", "caption", "legend"].contains(name) {
                hint("text-align", side)
            } else if (name == "img" || name == "table"), side == "left" || side == "right" {
                // An image or table aligned to a side floats there, with text around it.
                hint("float", side)
            } else if name == "table" || name == "hr" {
                switch side {
                case "center":
                    hint("margin-left", "auto")
                    hint("margin-right", "auto")
                case "right" where name == "hr":
                    hint("margin-left", "auto")
                    hint("margin-right", "0")
                case "left" where name == "hr":
                    hint("margin-left", "0")
                    hint("margin-right", "auto")
                default:
                    break
                }
            }
        }
        if cells.contains(name) || rows.contains(name),
           let valign = attributes["valign"]?.trimmingCharacters(in: .whitespaces).lowercased() {
            hint("vertical-align", valign)
        }
        if cells.contains(name), attributes["nowrap"] != nil {
            hint("white-space", "nowrap")
        }

        if name == "table" {
            if let spacing = length(attributes["cellspacing"]), !spacing.hasSuffix("%") {
                hint("border-spacing", spacing)
            }
            if let border = attributes["border"] {
                // A border without a width, as in `<table border>`, is one pixel wide.
                let width = border.trimmingCharacters(in: .whitespaces).isEmpty ? "1px" : length(border) ?? "1px"
                hint("border-width", width)
                hint("border-style", "outset")
            }
            if let color = attributes["bordercolor"] {
                hint("border-color", color)
            }
        }
        if cells.contains(name), let table {
            if let padding = length(table["cellpadding"]), !padding.hasSuffix("%") {
                hint("padding", padding)
            }
            if let border = table["border"], length(border) != "0.0px" {
                hint("border", "1px inset")
                hint("border-color", table["bordercolor"] ?? "gray")
            }
        }

        if name == "br", let clear = attributes["clear"]?.trimmingCharacters(in: .whitespaces).lowercased() {
            hint("clear", clear)
        }
        if name == "img", let border = length(attributes["border"]), !border.hasSuffix("%") {
            hint("border", "\(border) solid")
        }
        if name == "hr" {
            if let color = attributes["color"] {
                hint("border-color", color)
                hint("background-color", color)
            }
            if attributes["noshade"] != nil {
                hint("border-style", "solid")
                hint("background-color", attributes["color"] ?? "gray")
            }
            if let size = attributes["size"].flatMap({ Int($0.trimmingCharacters(in: .whitespaces)) }), size > 1 {
                hint("height", "\(size - 2)px")
            }
        }

        if let type = attributes["type"]?.trimmingCharacters(in: .whitespaces), ["ol", "ul", "li"].contains(name) {
            // Case matters: `a` is lower-case letters and `A` capitals.
            let style: String? = switch type {
            case "1": "decimal"
            case "a": "lower-alpha"
            case "A": "upper-alpha"
            case "i": "lower-roman"
            case "I": "upper-roman"
            default: ["disc", "circle", "square", "none"].contains(type.lowercased()) ? type.lowercased() : nil
            }
            if let style {
                hint("list-style-type", style)
            }
        }
        return hints
    }

    // MARK: Computing

    private static let keywordSizes: [String: Float] = [
        "xx-small": 9, "x-small": 10, "small": 13, "medium": 16, "large": 18, "x-large": 24, "xx-large": 32,
        "xxx-large": 48,
    ]

    /// The style `values` give an element named `name` inside one styled `outer`. A value that can't be read is
    /// skipped, leaving what's inherited or initial.
    static func compute(_ values: [String: String], name: String, inside outer: Style, viewport: Viewport) -> Style {
        var style = Style(inheriting: outer)
        func value(_ property: String) -> String? {
            guard let raw = values[property]?.trimmingCharacters(in: .whitespaces) else {
                return nil
            }
            return raw.lowercased() == "inherit" ? nil : raw
        }
        func inherits(_ property: String) -> Bool {
            values[property]?.trimmingCharacters(in: .whitespaces).lowercased() == "inherit"
        }

        func length(_ text: String, em: Float) -> Length? {
            Length.parse(text, em: em, viewport: viewport)
        }

        // The size first, since ems in everything else are measured against it.
        if let size = value("font-size")?.lowercased() {
            if let keyword = keywordSizes[size] {
                style.size = keyword
            } else if size == "smaller" {
                style.size = outer.size / 1.2
            } else if size == "larger" {
                style.size = outer.size * 1.2
            } else if let length = length(size, em: outer.size), length != .auto {
                let pixels = length.resolve(outer.size)
                if pixels >= 0 {
                    style.size = min(pixels, 1000)
                }
            }
        }
        if let family = value("font-family") {
            style.face.family = Self.family(family)
            // Browsers draw the generic monospace smaller, at 13 pixels where other text is 16, unless a size is given.
            if family.lowercased() == "monospace", values["font-size"] == nil, outer.face.family != .mono {
                style.size = outer.size * 13 / 16
            }
        }
        let em = style.size

        if let weight = value("font-weight")?.lowercased() {
            switch weight {
            case "bold", "bolder": style.face.bold = true
            case "normal", "lighter": style.face.bold = false
            default:
                if let number = Int(weight) {
                    style.face.bold = number >= 600
                }
            }
        }
        if let italic = value("font-style")?.lowercased() {
            style.face.italic = italic == "italic" || italic.hasPrefix("oblique")
        }
        if let line = value("line-height")?.lowercased() {
            if line == "normal" {
                style.lineHeight = .normal
            } else if let factor = Float(line), factor >= 0 {
                style.lineHeight = .factor(factor)
            } else if let length = length(line, em: em), length != .auto {
                style.lineHeight = .px(max(0, length.resolve(em)))
            }
        }
        if let color = value("color").flatMap({ Color.parse($0, current: outer.color, legacy: true) }) {
            style.color = color
        }
        if let decoration = value("text-decoration-line")?.lowercased() {
            var lines: Style.Decoration = decoration.contains("none") ? [] : style.decoration
            if decoration.contains("underline") { lines.insert(.underline) }
            if decoration.contains("line-through") { lines.insert(.lineThrough) }
            if decoration.contains("overline") { lines.insert(.overline) }
            style.decoration = lines
        }
        if let align = value("text-align")?.lowercased() {
            let legacy = align.hasPrefix("-webkit-") || align.hasPrefix("-moz-") || align.hasPrefix("-internal-")
            let side = legacy ? String(align.drop { $0 != "-" }.dropFirst().drop { $0 != "-" }.dropFirst()) : align
            let known: Style.TextAlign? = switch side {
            case "left", "start": .left
            case "right", "end": .right
            case "center": .center
            case "justify": .justify
            default: nil
            }
            if let known {
                style.textAlign = known
                style.alignsBlocks = legacy && known != .justify
            }
        }
        if let space = value("white-space")?.lowercased() {
            switch space {
            case "normal": style.whiteSpace = .normal
            case "nowrap": style.whiteSpace = .nowrap
            case "pre": style.whiteSpace = .pre
            case "pre-wrap", "break-spaces": style.whiteSpace = .preWrap
            case "pre-line": style.whiteSpace = .preLine
            default: break
            }
        }
        if let type = value("list-style-type")?.lowercased() {
            switch type {
            case "none": style.listStyle = .none
            case "disc": style.listStyle = .disc
            case "circle": style.listStyle = .circle
            case "square": style.listStyle = .square
            case "decimal", "decimal-leading-zero": style.listStyle = .decimal
            case "lower-alpha", "lower-latin": style.listStyle = .lowerAlpha
            case "upper-alpha", "upper-latin": style.listStyle = .upperAlpha
            case "lower-roman": style.listStyle = .lowerRoman
            case "upper-roman": style.listStyle = .upperRoman
            default: break
            }
        }
        if let spacing = value("border-spacing").flatMap({ Shorthands.words($0).first }),
           let length = length(spacing, em: em), case let .px(pixels) = length {
            style.borderSpacing = max(0, pixels)
        }

        // What isn't inherited.
        if let display = value("display")?.lowercased() {
            switch display {
            case "none": style.display = .none
            case "inline", "inline-block", "inline-flex", "inline-grid", "inline-table", "contents", "ruby": style.display = .inline
            case "list-item": style.display = .listItem
            case "flex": style.display = .flex
            case "table": style.display = .table
            case "table-row-group", "table-header-group", "table-footer-group": style.display = .rowGroup
            case "table-row": style.display = .row
            case "table-cell": style.display = .cell
            case "table-caption": style.display = .caption
            case "table-column", "table-column-group": style.display = .none
            default: style.display = .block
            }
        } else if inherits("display") {
            style.display = outer.display
        }
        if name == "br", style.display != .none {
            style.display = .lineBreak
        }
        if let background = value("background-color").flatMap({ Color.parse($0, current: style.color, legacy: true) }) {
            style.background = background.alpha == 0 ? nil : background
        } else if inherits("background-color") {
            style.background = outer.background
        }
        for (index, side) in Shorthands.sides.enumerated() {
            if let margin = value("margin-\(side)").flatMap({ length($0, em: em) }) {
                style.margin[index] = margin
            } else if inherits("margin-\(side)") {
                style.margin[index] = outer.margin[index]
            }
            if let padding = value("padding-\(side)").flatMap({ length($0, em: em) }), padding != .auto {
                if padding.resolve(0) >= 0 {
                    style.padding[index] = padding
                }
            } else if inherits("padding-\(side)") {
                style.padding[index] = outer.padding[index]
            }
            let borderStyle = value("border-\(side)-style")?.lowercased() ?? "none"
            if borderStyle != "none", borderStyle != "hidden" {
                let width = value("border-\(side)-width")?.lowercased() ?? "medium"
                switch width {
                case "thin": style.borderWidth[index] = 1
                case "medium": style.borderWidth[index] = 3
                case "thick": style.borderWidth[index] = 5
                default:
                    if let length = length(width, em: em), case let .px(pixels) = length {
                        style.borderWidth[index] = max(0, pixels)
                    }
                }
                let color = value("border-\(side)-color").flatMap { Color.parse($0, current: style.color, legacy: true) }
                style.borderColor[index] = color ?? style.color
            }
        }
        if let width = value("width").flatMap({ length($0, em: em) }), width.resolve(0) >= 0 {
            style.width = width
        }
        if let height = value("height").flatMap({ length($0, em: em) }), height.resolve(0) >= 0 {
            style.height = height
        }
        if let align = value("vertical-align")?.lowercased() {
            switch align {
            case "top", "text-top", "baseline": style.verticalAlign = .top
            case "middle": style.verticalAlign = .middle
            case "bottom", "text-bottom": style.verticalAlign = .bottom
            default: break
            }
        } else if ["td", "th", "tr", "thead", "tbody", "tfoot"].contains(name) {
            // Cells take their row's, and rows their group's, as browsers' own stylesheet has them.
            style.verticalAlign = outer.verticalAlign
        }
        if let maximum = value("max-width")?.lowercased(), maximum != "none",
           let length = length(maximum, em: em), length != .auto {
            style.maxWidth = length
        }
        if let shadows = value("box-shadow") {
            style.shadows = Self.shadows(shadows, em: em, viewport: viewport, current: style.color)
        }
        switch value("float")?.lowercased() {
        case "left": style.floating = .left
        case "right": style.floating = .right
        default: break
        }
        switch value("position")?.lowercased() {
        case "relative": style.position = .relative
        case "sticky", "-webkit-sticky": style.position = .sticky
        case "absolute": style.position = .absolute
        case "fixed": style.position = .fixed
        default: break
        }
        for (index, side) in Shorthands.sides.enumerated() {
            if let offset = value(side).flatMap({ length($0, em: em) }), offset != .auto {
                style.offsets[index] = offset
            }
        }
        if let z = value("z-index").flatMap({ Int($0.trimmingCharacters(in: .whitespaces)) }) {
            style.zIndex = z
        }
        if name == "br" {
            style.floating = nil
            style.position = .static
        }
        // A box placed apart doesn't float, and, like a float, is a block.
        if style.position.isOutOfFlow {
            style.floating = nil
        }
        if style.floating != nil || style.position.isOutOfFlow, style.display == .inline {
            style.display = .block
        }
        // An item of a flex container is a block, and never floats.
        if outer.display == .flex {
            style.floating = nil
            if style.display == .inline {
                style.display = .block
            }
        }
        switch value("clear")?.lowercased() {
        case "left": style.clear = .left
        case "right": style.clear = .right
        case "both", "all": style.clear = .both
        default: break
        }
        if let minimum = value("min-width")?.lowercased(), let length = length(minimum, em: em),
           length != .auto, length.resolve(0) >= 0 {
            style.minWidth = length
        }
        // A share of a height isn't known until it's laid out, so it holds nothing, as `auto` would.
        if let minimum = value("min-height").flatMap({ length($0, em: em) }), case let .px(pixels) = minimum, pixels > 0 {
            style.minHeight = pixels
        }
        if let maximum = value("max-height").flatMap({ length($0, em: em) }), case let .px(pixels) = maximum, pixels >= 0 {
            style.maxHeight = pixels
        }
        switch value("flex-direction")?.lowercased() {
        case "row-reverse": style.flexDirection = .rowReversed
        case "column": style.flexDirection = .column
        case "column-reverse": style.flexDirection = .columnReversed
        default: break
        }
        style.flexWraps = ["wrap", "wrap-reverse"].contains(value("flex-wrap")?.lowercased())
        // `normal` is none in a flex container.
        func gap(_ property: String) -> Length? {
            value(property).flatMap { length($0, em: em) }.flatMap { $0 != .auto && $0.resolve(1) >= 0 ? $0 : nil }
        }
        style.rowGap = gap("row-gap") ?? .px(0)
        style.columnGap = gap("column-gap") ?? .px(0)
        style.justifyContent = value("justify-content").flatMap { Self.justify($0, style.flexDirection) } ?? .start
        style.alignItems = value("align-items").flatMap(Self.align) ?? .stretch
        style.alignSelf = value("align-self").flatMap(Self.align)
        // Held to a number far beyond any page's, so shares of them stay finite.
        if let grow = value("flex-grow").flatMap(Float.init), grow.isFinite, grow >= 0 {
            style.flexGrow = min(grow, 1_000_000)
        }
        if let shrink = value("flex-shrink").flatMap(Float.init), shrink.isFinite, shrink >= 0 {
            style.flexShrink = min(shrink, 1_000_000)
        }
        if let basis = value("flex-basis").flatMap({ length($0, em: em) }), basis != .auto, basis.resolve(1) >= 0 {
            style.flexBasis = basis
        }
        if let image = value("background-image") {
            style.backgroundImage = Self.address(image)
        }
        switch value("background-repeat")?.lowercased() {
        case "repeat-x": style.backgroundRepeat = .across
        case "repeat-y": style.backgroundRepeat = .down
        case "no-repeat": style.backgroundRepeat = .once
        default: break
        }
        return style
    }

    /// The shadows `box-shadow` lists: two to four lengths and a color each. An `inset` shadow, drawn inside the box,
    /// is left out, and so is one that can't be read.
    static func shadows(_ value: String, em: Float, viewport: Viewport? = nil, current: Color) -> [Style.Shadow] {
        StyleSheet.split(value, on: UInt8(ascii: ",")).compactMap { part in
            var lengths: [Float] = []
            var color: Color?
            for word in Shorthands.words(part) {
                if word.lowercased() == "inset" {
                    return nil
                } else if let length = Length.parse(word, em: em, viewport: viewport), case let .px(pixels) = length {
                    lengths.append(pixels)
                } else if let parsed = Color.parse(word, current: current) {
                    color = parsed
                } else {
                    return nil
                }
            }
            guard (2...4).contains(lengths.count) else {
                return nil
            }
            return Style.Shadow(
                x: lengths[0], y: lengths[1], blur: lengths.count > 2 ? max(0, lengths[2]) : 0,
                spread: lengths.count > 3 ? lengths[3] : 0, color: color ?? current
            )
        }
    }

    /// Where `justify-content` packs items, as their direction counts it; `nil` for a value that can't be read. Only the
    /// last word is, since `safe` and `unsafe` before it just say what spills out.
    static func justify(_ value: String, _ direction: Style.FlexDirection) -> Style.JustifyContent? {
        switch value.lowercased().split(whereSeparator: \.isWhitespace).last {
        case "flex-start", "normal", "stretch": .start
        case "flex-end": .end
        case "center": .center
        case "space-between": .spaceBetween
        case "space-around": .spaceAround
        case "space-evenly": .spaceEvenly
        // These are the page's own, whichever way the items go. A column has no left or right, so they're its top.
        case "start", "left": direction.isReversed ? .end : .start
        case "end": direction.isReversed ? .start : .end
        case "right": direction.isReversed == direction.isRow ? .start : .end
        default: nil
        }
    }

    /// How `align-items` or `align-self` places an item; `nil` for `auto`, and for a value that can't be read.
    static func align(_ value: String) -> Style.AlignItems? {
        switch value.lowercased().split(whereSeparator: \.isWhitespace).last {
        case "stretch", "normal": .stretch
        case "flex-start", "start", "self-start": .start
        case "flex-end", "end", "self-end": .end
        case "center": .center
        case "baseline": .baseline
        default: nil
        }
    }

    /// The address in a `url()`, without its quotes, or `nil` for anything else, such as `none` or a gradient.
    static func address(_ value: String) -> String? {
        let value = value.trimmingCharacters(in: .whitespaces)
        guard value.lowercased().hasPrefix("url("), value.hasSuffix(")") else {
            return nil
        }
        var address = value.dropFirst(4).dropLast().trimmingCharacters(in: .whitespaces)
        if address.count >= 2, let first = address.first, first == "\"" || first == "'", address.last == first {
            address = String(address.dropFirst().dropLast())
        }
        return address.isEmpty ? nil : address
    }

    /// The family a `font-family` list is drawn in: the first name in it that's known, or serif, as browsers fall back
    /// to.
    static func family(_ list: String) -> Family {
        for name in list.split(separator: ",") {
            let font = name.trimmingCharacters(in: .whitespaces)
                .trimmingCharacters(in: CharacterSet(charactersIn: "\"'"))
                .lowercased()
            switch font {
            case "serif", "times", "times new roman", "georgia", "garamond", "palatino", "palatino linotype",
                 "book antiqua", "cambria", "liberation serif", "dejavu serif", "baskerville", "cursive", "fantasy":
                return .serif
            case "sans-serif", "arial", "helvetica", "helvetica neue", "verdana", "tahoma", "trebuchet ms", "geneva",
                 "segoe ui", "calibri", "lucida grande", "lucida sans unicode", "arial black", "impact",
                 "comic sans ms", "liberation sans", "dejavu sans", "open sans", "roboto", "inter", "system-ui",
                 "-apple-system", "blinkmacsystemfont", "ui-sans-serif", "noto sans", "ubuntu", "cantarell":
                return .sans
            case "monospace", "courier", "courier new", "consolas", "monaco", "menlo", "lucida console",
                 "liberation mono", "dejavu sans mono", "ui-monospace", "sfmono-regular", "fira code", "fira mono",
                 "source code pro":
                return .mono
            default:
                continue
            }
        }
        return .serif
    }
}

