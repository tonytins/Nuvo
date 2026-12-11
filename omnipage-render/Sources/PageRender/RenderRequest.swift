import Foundation

/// One line of `omnipage-render --serve`'s input: a page's tree, how wide to lay it out, which part of it to draw, and
/// where to write the picture.
///
/// OmniPage reads the HTML and sends its elements and runs of text as one list in the order they're written, each
/// naming its parent by its place in the list. omnipage-render never reads HTML itself.
public struct RenderRequest: Codable, Sendable, Equatable {
    /// An element, with its `name`, or a run of text, with its `text` as it's drawn (references worked out).
    public struct Node: Codable, Sendable, Equatable {
        public var name: String?
        public var text: String?
        /// The node it's in, by its place in the list; it always comes earlier, and is an element.
        public var parent: Int?

        public init(name: String? = nil, text: String? = nil, parent: Int? = nil) {
            self.name = name
            self.text = text
            self.parent = parent
        }
    }

    public var nodes: [Node]
    /// How wide the page is laid out, in pixels.
    public var width: Float
    /// How far down the page the picture starts: how far it's scrolled.
    public var top: Float?
    /// How tall the picture is: the part of the page that shows.
    public var height: Float
    /// Where to write the PNG.
    public var output: String

    public init(nodes: [Node], width: Float, top: Float? = nil, height: Float, output: String) {
        self.nodes = nodes
        self.width = width
        self.top = top
        self.height = height
        self.output = output
    }

    /// The largest side of a picture, in pixels.
    public static let maximumSide: Float = 8192

    /// The most nodes a page may have, far beyond the longest page OmniPage draws, so a runaway request is refused.
    public static let maximumNodes = 1_000_000

    /// Refuses a request that doesn't make sense, before anything is laid out.
    public func validate() throws(RenderError) {
        guard !output.isEmpty else {
            throw .invalidRequest("it doesn't say where to write the picture (output)")
        }
        guard width.isFinite, (1...Self.maximumSide).contains(width) else {
            throw .invalidRequest("its width is \(width); it must be from 1 to \(Int(Self.maximumSide))")
        }
        guard height.isFinite, (1...Self.maximumSide).contains(height) else {
            throw .invalidRequest("its height is \(height); it must be from 1 to \(Int(Self.maximumSide))")
        }
        if let top, !top.isFinite || top < 0 {
            throw .invalidRequest("its top is \(top); it must be 0 or more")
        }
        guard nodes.count <= Self.maximumNodes else {
            throw .invalidRequest("it has \(nodes.count) nodes, more than the \(Self.maximumNodes) omnipage-render takes")
        }
        for (index, node) in nodes.enumerated() {
            guard (node.name == nil) != (node.text == nil) else {
                throw .invalidRequest("node \(index) must have a name or a text, not both or neither")
            }
            if let parent = node.parent {
                guard parent >= 0, parent < index else {
                    throw .invalidRequest("node \(index) is in node \(parent), which doesn't come before it")
                }
                guard nodes[parent].name != nil else {
                    throw .invalidRequest("node \(index) is in node \(parent), which is text")
                }
            }
        }
    }
}

/// Why a page couldn't be drawn.
public enum RenderError: Error, LocalizedError, Equatable {
    /// The request doesn't make sense.
    case invalidRequest(String)
    /// raylib couldn't open its window, usually because there's no display.
    case noDisplay
    /// The font omnipage-render draws with is missing or unreadable.
    case missingFont(String)
    /// raylib couldn't make or save the picture.
    case drawingFailed(String)

    public var errorDescription: String? {
        switch self {
        case let .invalidRequest(reason):
            "The request can't be drawn: \(reason)."
        case .noDisplay:
            "Couldn't open a window to draw in. omnipage-render needs a display, such as an Xvfb one, even though its window stays hidden."
        case let .missingFont(name):
            "Couldn't load the font \(name), which omnipage-render draws with; it should be beside the program."
        case let .drawingFailed(reason):
            "Couldn't draw the page: \(reason)."
        }
    }
}
