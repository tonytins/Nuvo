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

    /// The stylesheet browsers share, simplified to what omnipage-render draws.
    public static let builtIn = StyleSheet("""
        html, address, blockquote, body, center, dialog, div, figure, figcaption, footer, form, header, hr, legend,
        listing, main, p, plaintext, pre, xmp, search, article, aside, h1, h2, h3, h4, h5, h6, hgroup, nav, section,
        dd, dl, dt, menu, ol, ul, li, fieldset, details, summary, optgroup,
        table, caption, thead, tbody, tfoot, tr, td, th, colgroup, col { display: block }
        head, title, meta, link, base, style, script, template, noscript, area, param, source, track,
        datalist { display: none }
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
        ul, ol, menu { margin-top: 1em; margin-bottom: 1em; padding-left: 40px }
        ul ul, ul ol, ol ul, ol ol, ul menu, menu ul { margin-top: 0; margin-bottom: 0 }
        dd { margin-left: 40px }
        a:link { color: #0000EE; text-decoration: underline }
        u, ins { text-decoration: underline }
        s, strike, del { text-decoration: line-through }
        small, sub, sup { font-size: smaller }
        big { font-size: larger }
        mark { background-color: yellow; color: black }
        hr { border: 1px inset gray; margin-top: 0.5em; margin-bottom: 0.5em }
        """)

    /// A cascade of the built-in stylesheet and `sheets`, the page's, in the order the page has them.
    public init(sheets: [StyleSheet]) {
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
        for declaration in Self.hints(name: details.name, attributes: attributes) {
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
        return Self.compute(values, name: details.name, inside: outer)
    }

    // MARK: Attributes

    private static let fontSizes: [Float] = [10, 13, 16, 18, 24, 32, 48]

    /// What HTML's presentational attributes ask for, as CSS, which a page's stylesheets override.
    static func hints(name: String, attributes: [String: String]) -> [Declaration] {
        var hints: [Declaration] = []
        if attributes["hidden"] != nil {
            hints.append(Declaration(property: "display", value: "none"))
        }
        if ["body", "table", "tr", "td", "th"].contains(name), let color = attributes["bgcolor"] {
            hints.append(Declaration(property: "background-color", value: color))
        }
        if name == "body", let color = attributes["text"] {
            hints.append(Declaration(property: "color", value: color))
        }
        if name == "font" {
            if let color = attributes["color"] {
                hints.append(Declaration(property: "color", value: color))
            }
            if let face = attributes["face"] {
                hints.append(Declaration(property: "font-family", value: face))
            }
            if let size = attributes["size"]?.trimmingCharacters(in: .whitespaces), let number = Int(size.filter { $0 != "+" }) {
                // 1 to 7, or relative to 3 with a sign.
                let relative = size.hasPrefix("+") || size.hasPrefix("-")
                let index = min(7, max(1, relative ? 3 + number : number)) - 1
                hints.append(Declaration(property: "font-size", value: "\(fontSizes[index])px"))
            }
        }
        if ["table", "td", "th", "hr", "col"].contains(name), let width = attributes["width"]?.trimmingCharacters(in: .whitespaces) {
            let value = Float(width).map { "\($0)px" } ?? width
            hints.append(Declaration(property: "width", value: value))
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
    static func compute(_ values: [String: String], name: String, inside outer: Style) -> Style {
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

        // The size first, since ems in everything else are measured against it.
        if let size = value("font-size")?.lowercased() {
            if let keyword = keywordSizes[size] {
                style.size = keyword
            } else if size == "smaller" {
                style.size = outer.size / 1.2
            } else if size == "larger" {
                style.size = outer.size * 1.2
            } else if let length = Length.parse(size, em: outer.size), length != .auto {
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
            } else if let length = Length.parse(line, em: em), length != .auto {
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

        // What isn't inherited.
        if let display = value("display")?.lowercased() {
            switch display {
            case "none": style.display = .none
            case "inline", "inline-block", "inline-flex", "inline-grid", "inline-table", "contents", "ruby": style.display = .inline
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
            if let margin = value("margin-\(side)").flatMap({ Length.parse($0, em: em) }) {
                style.margin[index] = margin
            } else if inherits("margin-\(side)") {
                style.margin[index] = outer.margin[index]
            }
            if let padding = value("padding-\(side)").flatMap({ Length.parse($0, em: em) }), padding != .auto {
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
                    if let length = Length.parse(width, em: em), case let .px(pixels) = length {
                        style.borderWidth[index] = max(0, pixels)
                    }
                }
                let color = value("border-\(side)-color").flatMap { Color.parse($0, current: style.color, legacy: true) }
                style.borderColor[index] = color ?? style.color
            }
        }
        if let width = value("width").flatMap({ Length.parse($0, em: em) }), width.resolve(0) >= 0 {
            style.width = width
        }
        if let maximum = value("max-width")?.lowercased(), maximum != "none",
           let length = Length.parse(maximum, em: em), length != .auto {
            style.maxWidth = length
        }
        return style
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

