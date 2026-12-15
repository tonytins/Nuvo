/// The look a page is drawn in, which its stylesheets ask for with `prefers-color-scheme`.
public enum ColorScheme: String, Codable, Sendable {
    case light, dark
}

/// A stylesheet's rules, read as browsers read CSS: what can't be read is skipped, never refused, so a stylesheet
/// with mistakes still applies everything else in it.
///
/// Selectors may be made of type, class, id, and universal selectors, `:link`, and descendant and child combinators.
/// A selector with anything else, such as an attribute selector, `:hover`, or a sibling combinator, is dropped, since
/// it can't be matched yet. `@media` rules apply when they may be for a screen in the page's look; other at-rules are skipped.
public struct StyleSheet: Sendable {
    public struct Rule: Sendable {
        public var selectors: [Selector]
        public var declarations: [Declaration]
    }

    public var rules: [Rule] = []

    /// Reads `css`. Shorthands, such as `margin`, are expanded to their longhands as they're read.
    /// `@media` blocks for the other look than `colorScheme` are left out.
    public init(_ css: String, colorScheme: ColorScheme = .light) {
        let bytes = Self.withoutComments(Array(css.utf8))
        var at = 0
        // How many @media blocks that apply are open, so their closing braces are known.
        var openMedia = 0
        while true {
            Self.skipWhitespace(bytes, &at)
            guard at < bytes.count else {
                break
            }
            if bytes[at] == UInt8(ascii: "}") {
                // A media block that applies ends; a stray brace is skipped.
                openMedia = max(0, openMedia - 1)
                at += 1
                continue
            }
            if bytes[at] == UInt8(ascii: "@") {
                let preludeStart = at
                guard let stop = Self.find(bytes, from: at, anyOf: [UInt8(ascii: "{"), UInt8(ascii: ";")]) else {
                    break
                }
                let prelude = Self.text(bytes, preludeStart..<stop).lowercased()
                at = stop + 1
                if bytes[stop] == UInt8(ascii: "{") {
                    if prelude.hasPrefix("@media"), Self.isForScreens(String(prelude.dropFirst(6)), in: colorScheme) {
                        openMedia += 1
                    } else {
                        at = Self.endOfBlock(bytes, from: at)
                    }
                }
                continue
            }

            guard let open = Self.find(bytes, from: at, anyOf: [UInt8(ascii: "{")]) else {
                break
            }
            let selectorText = Self.text(bytes, at..<open)
            let close = Self.endOfBlock(bytes, from: open + 1)
            let body = Self.text(bytes, (open + 1)..<max(open + 1, close - 1))
            at = close
            let selectors = Self.split(selectorText, on: UInt8(ascii: ",")).compactMap(Selector.init)
            // A list with a selector that can't be read is dropped whole, as browsers do.
            guard !selectors.isEmpty, selectors.count == Self.split(selectorText, on: UInt8(ascii: ",")).count else {
                continue
            }
            let declarations = Declaration.list(body)
            if !declarations.isEmpty {
                rules.append(Rule(selectors: selectors, declarations: declarations))
            }
        }
    }

    /// Whether a media query list in lower case, such as `screen and (min-width: 600px)`, may be for a screen in the
    /// look given. Only a type such as `print`, or a `prefers-color-scheme` for the other look, rules a query out;
    /// other features aren't checked.
    static func isForScreens(_ query: String, in colorScheme: ColorScheme) -> Bool {
        let queries = query.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
        guard !queries.isEmpty else {
            return true
        }
        return queries.contains { part in
            let words = part.split(whereSeparator: { $0.isWhitespace || "():".contains($0) }).map(String.init)
            if words.first == "not" {
                return false
            }
            let type = words.first == "only" ? words.dropFirst().first : words.first
            guard type == nil || type == "screen" || type == "all" || type == "and" || part.hasPrefix("(") else {
                return false
            }
            return suits(words, colorScheme)
        }
    }

    // Whether a query's words may ask for the look given. One joined with `or`, or with a `not` inside, may apply in
    // either look, so it isn't ruled out.
    private static func suits(_ words: [String], _ colorScheme: ColorScheme) -> Bool {
        guard !words.contains("or"), !words.contains("not") else {
            return true
        }
        return words.indices.filter { words[$0] == "prefers-color-scheme" }.allSatisfy { at in
            // Without a value, it asks only whether there's a look at all.
            let value = at + 1 < words.count ? words[at + 1] : "and"
            return value == "and" || value == colorScheme.rawValue
        }
    }

    // MARK: Reading

    static func withoutComments(_ bytes: [UInt8]) -> [UInt8] {
        var result: [UInt8] = []
        result.reserveCapacity(bytes.count)
        var at = 0
        var quote: UInt8?
        while at < bytes.count {
            let byte = bytes[at]
            if let open = quote {
                result.append(byte)
                if byte == UInt8(ascii: "\\"), at + 1 < bytes.count {
                    result.append(bytes[at + 1])
                    at += 2
                    continue
                }
                if byte == open {
                    quote = nil
                }
                at += 1
            } else if byte == UInt8(ascii: "/"), at + 1 < bytes.count, bytes[at + 1] == UInt8(ascii: "*") {
                var end = at + 2
                while end + 1 < bytes.count, !(bytes[end] == UInt8(ascii: "*") && bytes[end + 1] == UInt8(ascii: "/")) {
                    end += 1
                }
                // A comment is a space, so it can't join what's either side of it.
                result.append(UInt8(ascii: " "))
                at = min(bytes.count, end + 2)
            } else {
                if byte == UInt8(ascii: "\"") || byte == UInt8(ascii: "'") {
                    quote = byte
                }
                result.append(byte)
                at += 1
            }
        }
        return result
    }

    static func skipWhitespace(_ bytes: [UInt8], _ at: inout Int) {
        while at < bytes.count, isWhitespace(bytes[at]) {
            at += 1
        }
    }

    static func isWhitespace(_ byte: UInt8) -> Bool {
        byte == 0x20 || byte == 0x09 || byte == 0x0A || byte == 0x0C || byte == 0x0D
    }

    /// The first of `stops` at or after `from`, outside quotes, or `nil`.
    static func find(_ bytes: [UInt8], from: Int, anyOf stops: [UInt8]) -> Int? {
        var at = from
        var quote: UInt8?
        while at < bytes.count {
            let byte = bytes[at]
            if let open = quote {
                if byte == UInt8(ascii: "\\") {
                    at += 1
                } else if byte == open {
                    quote = nil
                }
            } else if stops.contains(byte) {
                return at
            } else if byte == UInt8(ascii: "\"") || byte == UInt8(ascii: "'") {
                quote = byte
            }
            at += 1
        }
        return nil
    }

    /// Just past the `}` that closes a block whose `{` is just before `from`, counting nested blocks; the end when
    /// it's never closed.
    static func endOfBlock(_ bytes: [UInt8], from: Int) -> Int {
        var depth = 1
        var at = from
        var quote: UInt8?
        while at < bytes.count {
            let byte = bytes[at]
            if let open = quote {
                if byte == UInt8(ascii: "\\") {
                    at += 1
                } else if byte == open {
                    quote = nil
                }
            } else if byte == UInt8(ascii: "{") {
                depth += 1
            } else if byte == UInt8(ascii: "}") {
                depth -= 1
                if depth == 0 {
                    return at + 1
                }
            } else if byte == UInt8(ascii: "\"") || byte == UInt8(ascii: "'") {
                quote = byte
            }
            at += 1
        }
        return bytes.count
    }

    static func text(_ bytes: [UInt8], _ range: Range<Int>) -> String {
        let clamped = max(0, range.lowerBound)..<min(bytes.count, max(range.lowerBound, range.upperBound))
        return String(decoding: bytes[clamped], as: UTF8.self)
    }

    /// `text` split on `separator` where it's outside quotes and parentheses, each part trimmed.
    static func split(_ text: String, on separator: UInt8) -> [String] {
        let bytes = Array(text.utf8)
        var parts: [String] = []
        var start = 0
        var depth = 0
        var quote: UInt8?
        var at = 0
        while at < bytes.count {
            let byte = bytes[at]
            if let open = quote {
                if byte == UInt8(ascii: "\\") {
                    at += 1
                } else if byte == open {
                    quote = nil
                }
            } else if byte == UInt8(ascii: "\"") || byte == UInt8(ascii: "'") {
                quote = byte
            } else if byte == UInt8(ascii: "(") {
                depth += 1
            } else if byte == UInt8(ascii: ")") {
                depth = max(0, depth - 1)
            } else if byte == separator, depth == 0 {
                parts.append(Self.text(bytes, start..<at))
                start = at + 1
            }
            at += 1
        }
        parts.append(Self.text(bytes, start..<bytes.count))
        return parts.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
    }
}

/// One property and its value, as written, with longhands for shorthands.
public struct Declaration: Sendable, Equatable {
    /// In lower case.
    public var property: String
    public var value: String
    public var important: Bool

    public init(property: String, value: String, important: Bool = false) {
        self.property = property
        self.value = value
        self.important = important
    }

    /// Reads a block of declarations, such as a rule's or a `style` attribute's, expanding shorthands. One that can't
    /// be read is skipped.
    public static func list(_ text: String) -> [Declaration] {
        var result: [Declaration] = []
        for part in StyleSheet.split(text, on: UInt8(ascii: ";")) {
            guard let colon = part.firstIndex(of: ":") else {
                continue
            }
            let property = part[..<colon].trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
            var value = part[part.index(after: colon)...].trimmingCharacters(in: .whitespacesAndNewlines)
            var important = false
            if let bang = value.range(of: "!", options: .backwards),
               value[bang.upperBound...].trimmingCharacters(in: .whitespaces).lowercased() == "important" {
                important = true
                value = value[..<bang.lowerBound].trimmingCharacters(in: .whitespaces)
            }
            guard !property.isEmpty, !value.isEmpty else {
                continue
            }
            result += Shorthands.expand(property: property, value: value).map {
                Declaration(property: $0.property, value: $0.value, important: important)
            }
        }
        return result
    }
}
