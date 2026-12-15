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
        /// A block with a marker beside its first line, as `<li>` is.
        case listItem
        /// A flex container, laid out in rows or a column from what's inside it.
        case flex
        /// A table, laid out in rows and columns from what's inside it.
        case table
        /// Holds rows, as `<thead>`, `<tbody>`, and `<tfoot>` do.
        case rowGroup
        case row
        case cell
        case caption

        /// Whether it starts on a line of its own.
        public var isBlock: Bool {
            switch self {
            case .block, .listItem, .flex, .table, .rowGroup, .row, .cell, .caption: true
            case .none, .inline, .lineBreak: false
            }
        }
    }

    /// Where a line's text sits between its block's sides.
    public enum TextAlign: Sendable, Equatable {
        case left
        case right
        case center
        /// Justified text, drawn as text to the left, since pgmk doesn't stretch spaces.
        case justify

        /// How much of a line's free space goes before it.
        var share: Float {
            switch self {
            case .left, .justify: 0
            case .center: 0.5
            case .right: 1
            }
        }
    }

    /// CSS's `white-space`: whether spaces and newlines are kept, and whether lines wrap.
    public enum WhiteSpace: Sendable, Equatable {
        case normal
        case nowrap
        case pre
        case preWrap
        case preLine

        /// Whether runs of spaces and tabs collapse into one.
        var collapsesSpaces: Bool { self == .normal || self == .nowrap || self == .preLine }
        /// Whether a newline in the text ends the line.
        var keepsNewlines: Bool { self == .pre || self == .preWrap || self == .preLine }
        /// Whether lines wrap at their block's side.
        var wraps: Bool { self != .nowrap && self != .pre }
    }

    /// CSS's `position`.
    public enum Position: Sendable, Equatable {
        case `static`
        case relative
        /// In the flow, but kept in sight as the page is scrolled, as far as the block it's in goes.
        case sticky
        case absolute
        case fixed

        /// Whether it's taken out of the flow and placed apart.
        var isOutOfFlow: Bool { self == .absolute || self == .fixed }
    }

    /// A side a box floats to, or is cleared of.
    public enum Side: Sendable, Equatable {
        case left
        case right
    }

    /// The sides of floats a box moves below, as CSS's `clear` says.
    public struct Clear: OptionSet, Sendable, Hashable {
        public let rawValue: UInt8
        public init(rawValue: UInt8) {
            self.rawValue = rawValue
        }

        public static let left = Clear(rawValue: 1)
        public static let right = Clear(rawValue: 2)
        public static let both: Clear = [.left, .right]
    }

    /// Which way a flex container's items go, as CSS's `flex-direction` says.
    public enum FlexDirection: Sendable, Equatable {
        case row
        case rowReversed
        case column
        case columnReversed

        var isRow: Bool { self == .row || self == .rowReversed }
        var isReversed: Bool { self == .rowReversed || self == .columnReversed }
    }

    /// How a flex container's items sit along it, as CSS's `justify-content` says: `start` is where they're packed
    /// from, the right or the bottom in a reversed one.
    public enum JustifyContent: Sendable, Equatable {
        case start
        case center
        case end
        case spaceBetween
        case spaceAround
        case spaceEvenly
    }

    /// How an item sits across its flex container, as CSS's `align-items` and `align-self` say.
    public enum AlignItems: Sendable, Equatable {
        case stretch
        case start
        case center
        case end
        case baseline
    }

    /// A shadow outside a box, as `box-shadow` gives one.
    public struct Shadow: Sendable, Equatable {
        public var x: Float
        public var y: Float
        public var blur: Float
        public var spread: Float
        public var color: Color
    }

    /// How a background image repeats, as CSS's `background-repeat` says.
    public enum BackgroundRepeat: Sendable, Equatable {
        case both
        case across
        case down
        case once
    }

    /// The marker beside a list item.
    public enum ListStyle: Sendable, Equatable {
        case none
        case disc
        case circle
        case square
        case decimal
        case lowerAlpha
        case upperAlpha
        case lowerRoman
        case upperRoman
    }

    /// Where a table cell's content sits in its row.
    public enum VerticalAlign: Sendable, Equatable {
        case top
        case middle
        case bottom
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
    public var textAlign: TextAlign = .left
    /// Whether blocks inside are centred, or pushed to a side, with the text: what `<center>` and HTML's `align`
    /// attribute do, beyond CSS's `text-align`.
    public var alignsBlocks = false
    public var whiteSpace: WhiteSpace = .normal
    public var listStyle: ListStyle = .disc
    /// The space between a table's cells, across and down, in pixels.
    public var borderSpacing: Float = 0
    /// What's drawn behind it; `nil` for nothing.
    public var background: Color?
    /// The address a `background-image`'s `url()` gives, as written without its quotes; `nil` for none. It's drawn
    /// only when the request names a file for it.
    public var backgroundImage: String?
    public var backgroundRepeat: BackgroundRepeat = .both
    /// The shadows outside its box, the first drawn over the rest.
    public var shadows: [Shadow] = []
    /// Top, right, bottom, left.
    public var margin: [Length] = [.px(0), .px(0), .px(0), .px(0)]
    public var padding: [Length] = [.px(0), .px(0), .px(0), .px(0)]
    /// In pixels; a side whose style is `none` has none.
    public var borderWidth: [Float] = [0, 0, 0, 0]
    public var borderColor: [Color] = [.black, .black, .black, .black]
    /// The content's width; `auto` takes what's given.
    public var width: Length = .auto
    public var maxWidth: Length?
    /// Wins over `maxWidth`, as in CSS.
    public var minWidth: Length?
    /// The content's height; `auto` takes what the content needs. A share of a height that isn't set is `auto`.
    public var height: Length = .auto
    /// The least height of a block's content, in pixels, which wins over `height`.
    public var minHeight: Float = 0
    /// The most height an image takes, in pixels. A block's isn't held to one: what wouldn't fit can't be cut off
    /// yet, and would be drawn over what comes after it.
    public var maxHeight: Float?
    public var verticalAlign: VerticalAlign = .middle
    /// CSS's `float`; `nil` for none. A floating box is a block, whatever its `display`.
    public var floating: Side?
    public var clear: Clear = []
    public var position: Position = .static
    /// `top`, `right`, `bottom`, and `left`; `nil` for `auto`.
    public var offsets: [Length?] = [nil, nil, nil, nil]
    /// `nil` for `auto`.
    public var zIndex: Int?

    public var flexDirection: FlexDirection = .row
    /// Whether a flex container's row goes on to another when it's full.
    public var flexWraps = false
    /// The room between a flex container's rows, and between its items side by side. A share of a height that isn't set
    /// is none.
    public var rowGap: Length = .px(0)
    public var columnGap: Length = .px(0)
    public var justifyContent: JustifyContent = .start
    public var alignItems: AlignItems = .stretch
    /// How it sits in the flex container it's in; `nil` for `auto`, as the container's `align-items` says.
    public var alignSelf: AlignItems?
    /// An item's share of the room left over in its flex container, and of what's missing.
    public var flexGrow: Float = 0
    public var flexShrink: Float = 1
    /// An item's size along its flex container before room is shared; `nil` for `auto`, its `width` or `height`.
    public var flexBasis: Length?
    /// Whether the margins of what's first and last in it stay inside it, as in a box laid out apart from the flow
    /// around it; otherwise they collapse with its own. Set by the layout, not by CSS.
    var holdsMargins = false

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
        textAlign = outer.textAlign
        alignsBlocks = outer.alignsBlocks
        whiteSpace = outer.whiteSpace
        listStyle = outer.listStyle
        borderSpacing = outer.borderSpacing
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
