import Foundation

/// One line of `omnipage-render --serve`'s input: a page's tree, how wide to lay it out, which part of it to draw, and
/// where to write the picture.
///
/// OmniPage reads the HTML and sends its elements and runs of text as one list in the order they're written, each
/// naming its parent by its place in the list. omnipage-render never reads HTML itself.
public struct RenderRequest: Codable, Sendable, Equatable {
    /// An element, with its `name` and `attributes`, or a run of text, with its `text` as it's drawn (references
    /// worked out).
    public struct Node: Codable, Sendable, Equatable {
        public var name: String?
        /// By name, in lower case, with references in their values worked out; the first of two with one name.
        public var attributes: [String: String]?
        public var text: String?
        /// The node it's in, by its place in the list; it always comes earlier, and is an element.
        public var parent: Int?

        public init(name: String? = nil, attributes: [String: String]? = nil, text: String? = nil, parent: Int? = nil) {
            self.name = name
            self.attributes = attributes
            self.text = text
            self.parent = parent
        }
    }

    public var nodes: [Node]
    /// The text of each stylesheet a `<link>` names, by the link's node, as a string; OmniPage reads them, since
    /// omnipage-render reads nothing but its requests.
    public var stylesheets: [String: String]?
    /// The file of each image an `<img>` names that OmniPage found beside the page, by the image's node, as a string.
    /// omnipage-render reads only these files, and draws the rest as placeholders.
    public var images: [String: String]?
    /// How wide the page is laid out, in pixels.
    public var width: Float
    /// How far down the page the picture starts: how far it's scrolled.
    public var top: Float?
    /// How tall the picture is: the part of the page that shows.
    public var height: Float
    /// Where to write the PNG.
    public var output: String

    public init(
        nodes: [Node], stylesheets: [String: String]? = nil, images: [String: String]? = nil, width: Float,
        top: Float? = nil, height: Float, output: String
    ) {
        self.nodes = nodes
        self.stylesheets = stylesheets
        self.images = images
        self.width = width
        self.top = top
        self.height = height
        self.output = output
    }

    /// The largest side of a picture, in pixels.
    public static let maximumSide: Float = 8192

    /// The most nodes a page may have, far beyond the longest page OmniPage draws, so a runaway request is refused.
    public static let maximumNodes = 1_000_000

    /// The linked stylesheets by node, once ``validate()`` has checked them.
    public var linked: [Int: String] {
        Dictionary(uniqueKeysWithValues: (stylesheets ?? [:]).compactMap { key, text in Int(key).map { ($0, text) } })
    }

    /// The images' files by node, once ``validate()`` has checked them.
    public var imageFiles: [Int: String] {
        Dictionary(uniqueKeysWithValues: (images ?? [:]).compactMap { key, path in Int(key).map { ($0, path) } })
    }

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
            if node.attributes != nil, node.name == nil {
                throw .invalidRequest("node \(index) is text, which has no attributes")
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
        for key in (stylesheets ?? [:]).keys {
            guard let index = Int(key), index >= 0, index < nodes.count, nodes[index].name != nil else {
                throw .invalidRequest("it has a stylesheet for \"\(key)\", which isn't one of its elements")
            }
        }
        for (key, path) in images ?? [:] {
            guard let index = Int(key), index >= 0, index < nodes.count, nodes[index].name?.lowercased() == "img" else {
                throw .invalidRequest("it has an image for \"\(key)\", which isn't one of its img elements")
            }
            guard path.hasPrefix("/") || path.dropFirst().hasPrefix(":") else {
                throw .invalidRequest("the image for node \(index) isn't a full path: \(path)")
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
