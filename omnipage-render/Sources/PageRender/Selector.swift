/// A CSS selector omnipage-render can match: compound selectors of type, class, id, `*`, and `:link`, joined by
/// descendant (space) and child (`>`) combinators.
///
/// Classes and ids match whatever their case, as browsers match them in the quirks mode most older pages are drawn in.
public struct Selector: Sendable, Equatable {
    /// One element's part of a selector, such as `p.note#first`.
    public struct Compound: Sendable, Equatable {
        /// In lower case; `nil` for any element.
        public var tag: String?
        /// In lower case.
        public var id: String?
        /// In lower case.
        public var classes: [String] = []
        /// Whether it's only a link: an `a` with an `href`.
        public var link = false
    }

    public enum Combinator: Sendable, Equatable {
        /// Anywhere inside: a space.
        case descendant
        /// Directly inside: `>`.
        case child
    }

    /// The compounds from right to left: the element matched first, then what it's inside.
    public var compounds: [Compound]
    /// How each compound is joined to the next in `compounds`, right to left.
    public var combinators: [Combinator]
    /// Ids, then classes and pseudo-classes, then types: which of two rules wins.
    public var specificity: Int

    /// The most compounds a selector may have; longer ones are dropped, so matching can't take long.
    static let maximumCompounds = 32

    /// Reads one selector, or gives `nil` for one that can't be matched.
    public init?(_ text: String) {
        let bytes = Array(text.lowercased().utf8)
        var compounds: [Compound] = []
        var combinators: [Combinator] = []
        var pending: Combinator?
        var at = 0
        var ids = 0
        var classes = 0
        var types = 0
        while at < bytes.count {
            let byte = bytes[at]
            if StyleSheet.isWhitespace(byte) {
                if !compounds.isEmpty, pending == nil {
                    pending = .descendant
                }
                at += 1
                continue
            }
            if byte == UInt8(ascii: ">") {
                guard !compounds.isEmpty else {
                    return nil
                }
                pending = .child
                at += 1
                continue
            }
            guard Self.startsCompound(byte) else {
                // A sibling combinator, an attribute selector, or something that isn't a selector at all.
                return nil
            }
            if !compounds.isEmpty {
                guard let combinator = pending else {
                    return nil
                }
                combinators.append(combinator)
            }
            pending = nil

            var compound = Compound()
            var first = true
            while at < bytes.count, Self.startsCompound(bytes[at]) {
                let marker = bytes[at]
                if marker == UInt8(ascii: "*"), first {
                    at += 1
                } else if Self.isNameByte(marker), first {
                    compound.tag = Self.name(bytes, &at)
                    types += 1
                } else if marker == UInt8(ascii: "#") {
                    at += 1
                    guard let id = Self.name(bytes, &at) else {
                        return nil
                    }
                    compound.id = id
                    ids += 1
                } else if marker == UInt8(ascii: ".") {
                    at += 1
                    guard let name = Self.name(bytes, &at) else {
                        return nil
                    }
                    compound.classes.append(name)
                    classes += 1
                } else if marker == UInt8(ascii: ":") {
                    at += 1
                    guard let pseudo = Self.name(bytes, &at), pseudo == "link" else {
                        return nil
                    }
                    compound.link = true
                    classes += 1
                } else {
                    return nil
                }
                first = false
            }
            compounds.append(compound)
            guard compounds.count <= Self.maximumCompounds else {
                return nil
            }
        }
        // Nothing, or a combinator with nothing after it.
        guard !compounds.isEmpty, pending != .child else {
            return nil
        }
        self.compounds = compounds.reversed()
        self.combinators = combinators.reversed()
        specificity = min(ids, 255) << 16 | min(classes, 255) << 8 | min(types, 255)
    }

    /// Whether the element `element` matches, with `parent` giving any element's parent.
    func matches(_ element: Int, info: (Int) -> ElementInfo?, parent: (Int) -> Int?) -> Bool {
        guard let first = info(element), compounds[0].matches(first) else {
            return false
        }
        return matches(from: 1, above: element, info: info, parent: parent)
    }

    // Whether compounds from `index` on match the ancestors of `element`, trying further ancestors for a descendant
    // combinator when nearer ones lead nowhere. It recurses once per compound, never per element.
    private func matches(from index: Int, above element: Int, info: (Int) -> ElementInfo?, parent: (Int) -> Int?) -> Bool {
        guard index < compounds.count else {
            return true
        }
        var candidate = parent(element)
        while let current = candidate, let details = info(current) {
            if compounds[index].matches(details), matches(from: index + 1, above: current, info: info, parent: parent) {
                return true
            }
            if combinators[index - 1] == .child {
                return false
            }
            candidate = parent(current)
        }
        return false
    }

    private static func startsCompound(_ byte: UInt8) -> Bool {
        isNameByte(byte) || byte == UInt8(ascii: "*") || byte == UInt8(ascii: "#") || byte == UInt8(ascii: ".")
            || byte == UInt8(ascii: ":")
    }

    private static func isNameByte(_ byte: UInt8) -> Bool {
        (byte >= UInt8(ascii: "a") && byte <= UInt8(ascii: "z")) || (byte >= UInt8(ascii: "0") && byte <= UInt8(ascii: "9"))
            || byte == UInt8(ascii: "-") || byte == UInt8(ascii: "_") || byte >= 0x80
    }

    private static func name(_ bytes: [UInt8], _ at: inout Int) -> String? {
        let start = at
        while at < bytes.count, isNameByte(bytes[at]) {
            at += 1
        }
        return at > start ? String(decoding: bytes[start..<at], as: UTF8.self) : nil
    }
}

extension Selector.Compound {
    func matches(_ element: ElementInfo) -> Bool {
        if let tag, tag != element.name {
            return false
        }
        if let id, id != element.id {
            return false
        }
        if link, !element.isLink {
            return false
        }
        return classes.allSatisfy(element.classes.contains)
    }
}

/// What selectors look at in an element, in lower case.
public struct ElementInfo: Sendable {
    public var name: String
    public var id: String?
    public var classes: Set<String>
    /// An `a` with an `href`.
    public var isLink: Bool
    /// A table's attributes, which its cells take some of their looks from, such as `cellpadding`; `nil` for any
    /// other element.
    public var tableAttributes: [String: String]?

    public init(name: String, attributes: [String: String]) {
        self.name = name
        id = attributes["id"]?.lowercased()
        classes = Set((attributes["class"] ?? "").lowercased().split(whereSeparator: \.isWhitespace).map(String.init))
        isLink = name == "a" && attributes["href"] != nil
        tableAttributes = name == "table" ? attributes : nil
    }
}
