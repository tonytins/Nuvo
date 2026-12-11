/// How an element is drawn, worked out by the ``Cascade`` from the built-in stylesheet, the page's own, and its
/// attributes.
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

    /// CSS's `line-height`, kept as written so a factor is inherited as a factor, as CSS inherits it.
    public enum LineHeight: Sendable, Equatable {
        case normal
        case factor(Float)
        case px(Float)
    }

    /// The lines drawn through text.
    public struct Decoration: OptionSet, Sendable, Hashable {
        public let rawValue: UInt8
        public init(rawValue: UInt8) {
            self.rawValue = rawValue
        }

        public static let underline = Decoration(rawValue: 1)
        public static let lineThrough = Decoration(rawValue: 2)
        public static let overline = Decoration(rawValue: 4)
    }

    public var display: Display = .inline
    public var face = Face(family: .serif)
    /// The font's size, in pixels.
    public var size: Float = 16
    public var lineHeight: LineHeight = .normal
    public var color: Color = .black
    public var decoration: Decoration = []
    /// What's drawn behind it; `nil` for nothing.
    public var background: Color?
    /// Top, right, bottom, left.
    public var margin: [Length] = [.px(0), .px(0), .px(0), .px(0)]
    public var padding: [Length] = [.px(0), .px(0), .px(0), .px(0)]
    /// In pixels; a side whose style is `none` has none.
    public var borderWidth: [Float] = [0, 0, 0, 0]
    public var borderColor: [Color] = [.black, .black, .black, .black]
    /// The content's width; `auto` takes what's given.
    public var width: Length = .auto
    public var maxWidth: Length?

    /// The page's own style, which everything inherits from.
    public static let page = Style(display: .block)

    public init(display: Display = .inline) {
        self.display = display
    }

    /// What `outer` passes on to what's inside it: CSS's inherited properties, and the lines through its text.
    public init(inheriting outer: Style) {
        face = outer.face
        size = outer.size
        lineHeight = outer.lineHeight
        color = outer.color
        decoration = outer.decoration
    }

    /// How tall a line of this text is, in pixels, in a font measured `metrics`.
    public func lineHeight(_ metrics: FontMetrics) -> Float {
        switch lineHeight {
        case .normal: metrics.normalLineHeight * size
        case let .factor(factor): factor * size
        case let .px(pixels): pixels
        }
    }
}
