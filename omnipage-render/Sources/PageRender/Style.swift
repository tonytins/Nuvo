/// How an element is drawn, from a built-in stylesheet after the one browsers share. The page's own styles aren't read
/// yet.
public struct Style: Sendable, Equatable {
    public enum Display: Sendable, Equatable {
        /// Not drawn, nor anything inside it.
        case none
        /// Starts on a line of its own and takes the width it's given.
        case block
        /// Flows in a line with text.
        case inline
        /// Ends the line, as `<br>` does.
        case lineBreak
    }

    /// A color, opaque.
    public struct Color: Sendable, Equatable {
        public var red: UInt8
        public var green: UInt8
        public var blue: UInt8

        public static let black = Color(red: 0, green: 0, blue: 0)
        /// Browsers' color for a link not yet visited.
        public static let link = Color(red: 0, green: 0, blue: 238)
    }

    public var display: Display = .inline
    /// The font's size, in pixels.
    public var size: Float = 16
    public var color: Color = .black
    public var underline = false
    public var marginTop: Float = 0
    public var marginBottom: Float = 0
    public var marginLeft: Float = 0
    public var marginRight: Float = 0
    public var paddingLeft: Float = 0

    /// How tall a line of this text is.
    public var lineHeight: Float { size * 1.2 }

    /// The page's own style, which everything inherits from.
    public static let page = Style(display: .block)

    // What isn't drawn: the head and what's in it, and scripts.
    private static let hidden: Set<String> = [
        "head", "title", "meta", "link", "base", "style", "script", "template", "noscript", "area", "param", "source",
        "track", "datalist",
    ]

    private static let blocks: Set<String> = [
        "html", "body", "address", "article", "aside", "blockquote", "center", "details", "dialog", "dd", "div", "dl",
        "dt", "fieldset", "figcaption", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header",
        "hgroup", "hr", "legend", "li", "main", "menu", "nav", "ol", "p", "pre", "section", "summary", "ul",
        // Tables are drawn as blocks until they're laid out as tables.
        "table", "caption", "thead", "tbody", "tfoot", "tr", "td", "th",
    ]

    // Headings' sizes, relative to the text around them, and their margins, relative to their own size.
    private static let headings: [String: (size: Float, margin: Float)] = [
        "h1": (2, 0.67), "h2": (1.5, 0.83), "h3": (1.17, 1), "h4": (1, 1.33), "h5": (0.83, 1.67), "h6": (0.67, 2.33),
    ]

    /// The style of an element named `name` (in lower case), inside one styled `outer`: what's inherited, then the
    /// element's own.
    public init(for name: String, inside outer: Style) {
        self.init(size: outer.size, color: outer.color, underline: outer.underline)
        if Self.hidden.contains(name) {
            display = .none
        } else if Self.blocks.contains(name) {
            display = .block
        } else if name == "br" {
            display = .lineBreak
        }

        switch name {
        case "body":
            (marginTop, marginBottom, marginLeft, marginRight) = (8, 8, 8, 8)
        case "p", "dl", "pre", "figure":
            (marginTop, marginBottom) = (size, size)
        case "ul", "ol", "menu":
            (marginTop, marginBottom) = (size, size)
            paddingLeft = 40
        case "blockquote":
            (marginTop, marginBottom, marginLeft, marginRight) = (size, size, 40, 40)
        case "dd":
            marginLeft = 40
        case "a":
            color = .link
            underline = true
        default:
            if let heading = Self.headings[name] {
                size = outer.size * heading.size
                (marginTop, marginBottom) = (size * heading.margin, size * heading.margin)
            }
        }
    }

    init(display: Display = .inline, size: Float = 16, color: Color = .black, underline: Bool = false) {
        self.display = display
        self.size = size
        self.color = color
        self.underline = underline
    }
}
