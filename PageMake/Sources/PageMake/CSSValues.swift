import Foundation

/// The part of the page that shows, in pixels, which CSS's `vh`, `vw`, and their kin are shares of.
public struct Viewport: Sendable, Equatable {
    public var width: Float
    public var height: Float

    public init(width: Float, height: Float) {
        self.width = width
        self.height = height
    }
}

/// A length as written: pixels, a share of what it's measured against, or `auto`.
public enum Length: Sendable, Equatable {
    case px(Float)
    case percent(Float)
    case auto

    /// The length in pixels, `percent` taken of `whole`; `auto` is nothing.
    public func resolve(_ whole: Float) -> Float {
        switch self {
        case let .px(value): value
        case let .percent(share): whole * share / 100
        case .auto: 0
        }
    }

    /// Reads a CSS length, `em` measured against `em` and `rem` against `rem`; a plain number is pixels only when
    /// `bareNumbers` allows, as HTML's own attributes write them, or when it's 0. Without a `viewport`, the units that
    /// are shares of one can't be read.
    public static func parse(
        _ text: String, em: Float, rem: Float = 16, viewport: Viewport? = nil, bareNumbers: Bool = false
    ) -> Length? {
        let value = text.trimmingCharacters(in: .whitespaces).lowercased()
        if value == "auto" {
            return .auto
        }
        var digits = value.prefix { $0.isNumber || $0 == "." || $0 == "-" || $0 == "+" }
        // A trailing dot, as in "10.px", isn't part of the number.
        if digits.hasSuffix("."), digits.count > 1 {
            digits.removeLast()
        }
        guard let number = Float(digits), number.isFinite else {
            return nil
        }
        func share(of side: Float?) -> Length? {
            guard let side, (number * side).isFinite else {
                return nil
            }
            return .px(number * side / 100)
        }
        let unit = value.dropFirst(digits.count).trimmingCharacters(in: .whitespaces)
        switch unit {
        case "px": return .px(number)
        case "%": return .percent(number)
        case "em": return .px(number * em)
        case "rem": return .px(number * rem)
        // The small, large, and dynamic viewports are one here, since no browser bars come and go.
        case "vh", "svh", "lvh", "dvh": return share(of: viewport?.height)
        case "vw", "svw", "lvw", "dvw": return share(of: viewport?.width)
        case "vmin": return share(of: viewport.map { min($0.width, $0.height) })
        case "vmax": return share(of: viewport.map { max($0.width, $0.height) })
        case "ex", "ch": return .px(number * em / 2)
        case "pt": return .px(number * 4 / 3)
        case "pc": return .px(number * 16)
        case "in": return .px(number * 96)
        case "cm": return .px(number * 96 / 2.54)
        case "mm": return .px(number * 96 / 25.4)
        case "q": return .px(number * 96 / 101.6)
        case "" where number == 0 || bareNumbers: return .px(number)
        default: return nil
        }
    }
}

/// A color with its opacity.
public struct Color: Sendable, Equatable, Hashable {
    public var red: UInt8
    public var green: UInt8
    public var blue: UInt8
    public var alpha: UInt8 = 255

    public init(red: UInt8, green: UInt8, blue: UInt8, alpha: UInt8 = 255) {
        self.red = red
        self.green = green
        self.blue = blue
        self.alpha = alpha
    }

    /// This color drawn over `under`, which is opaque, as an opaque color.
    func over(_ under: Color) -> Color {
        let share = Float(alpha) / 255
        func mix(_ top: UInt8, _ bottom: UInt8) -> UInt8 {
            UInt8((Float(top) * share + Float(bottom) * (1 - share)).rounded())
        }
        return Color(red: mix(red, under.red), green: mix(green, under.green), blue: mix(blue, under.blue))
    }

    /// `#rrggbb`, leaving out how opaque it is.
    var hexCode: String {
        let digits = Array("0123456789abcdef")
        return "#" + [red, green, blue].map { "\(digits[Int($0 / 16)])\(digits[Int($0 % 16)])" }.joined()
    }

    public static let black = Color(red: 0, green: 0, blue: 0)
    public static let white = Color(red: 255, green: 255, blue: 255)
    public static let transparent = Color(red: 0, green: 0, blue: 0, alpha: 0)

    /// Reads a CSS color: a name, `#rgb`, `#rgba`, `#rrggbb`, `#rrggbbaa`, or `rgb()` and `rgba()`. With `legacy`,
    /// as HTML's `bgcolor` and `color` attributes are read, six hex digits without the `#` are taken too.
    /// `currentColor` is `current`.
    public static func parse(_ text: String, current: Color = .black, legacy: Bool = false) -> Color? {
        let value = text.trimmingCharacters(in: .whitespaces).lowercased()
        if value == "currentcolor" {
            return current
        }
        if let named = names[value] {
            return named
        }
        if value.hasPrefix("#") {
            return hex(String(value.dropFirst()))
        }
        if legacy, value.count == 6, let color = hex(value) {
            return color
        }
        if value.hasPrefix("rgb"), let open = value.firstIndex(of: "("), let close = value.lastIndex(of: ")"), open < close {
            let parts = value[value.index(after: open)..<close]
                .split(whereSeparator: { $0 == "," || $0 == " " || $0 == "/" })
                .map(String.init)
            guard parts.count == 3 || parts.count == 4 else {
                return nil
            }
            func channel(_ part: String) -> UInt8? {
                if part.hasSuffix("%"), let share = Float(part.dropLast()) {
                    return UInt8(clamping: Int((share * 2.55).rounded()))
                }
                return Float(part).map { UInt8(clamping: Int($0.rounded())) }
            }
            guard let red = channel(parts[0]), let green = channel(parts[1]), let blue = channel(parts[2]) else {
                return nil
            }
            var alpha: UInt8 = 255
            if parts.count == 4 {
                if parts[3].hasSuffix("%"), let share = Float(parts[3].dropLast()) {
                    alpha = UInt8(clamping: Int((share * 2.55).rounded()))
                } else if let share = Float(parts[3]) {
                    alpha = UInt8(clamping: Int((share * 255).rounded()))
                } else {
                    return nil
                }
            }
            return Color(red: red, green: green, blue: blue, alpha: alpha)
        }
        return nil
    }

    private static func hex(_ digits: String) -> Color? {
        guard digits.allSatisfy(\.isHexDigit) else {
            return nil
        }
        let values = digits.compactMap { $0.hexDigitValue }.map(UInt8.init)
        switch values.count {
        case 3, 4:
            let doubled = values.map { $0 * 17 }
            return Color(red: doubled[0], green: doubled[1], blue: doubled[2], alpha: values.count == 4 ? doubled[3] : 255)
        case 6, 8:
            let pairs = stride(from: 0, to: values.count, by: 2).map { values[$0] * 16 + values[$0 + 1] }
            return Color(red: pairs[0], green: pairs[1], blue: pairs[2], alpha: values.count == 8 ? pairs[3] : 255)
        default:
            return nil
        }
    }

    /// CSS's named colors.
    static let names: [String: Color] = {
        let table: [(String, UInt32)] = [
            ("aliceblue", 0xF0F8FF), ("antiquewhite", 0xFAEBD7), ("aqua", 0x00FFFF), ("aquamarine", 0x7FFFD4),
            ("azure", 0xF0FFFF), ("beige", 0xF5F5DC), ("bisque", 0xFFE4C4), ("black", 0x000000),
            ("blanchedalmond", 0xFFEBCD), ("blue", 0x0000FF), ("blueviolet", 0x8A2BE2), ("brown", 0xA52A2A),
            ("burlywood", 0xDEB887), ("cadetblue", 0x5F9EA0), ("chartreuse", 0x7FFF00), ("chocolate", 0xD2691E),
            ("coral", 0xFF7F50), ("cornflowerblue", 0x6495ED), ("cornsilk", 0xFFF8DC), ("crimson", 0xDC143C),
            ("cyan", 0x00FFFF), ("darkblue", 0x00008B), ("darkcyan", 0x008B8B), ("darkgoldenrod", 0xB8860B),
            ("darkgray", 0xA9A9A9), ("darkgreen", 0x006400), ("darkgrey", 0xA9A9A9), ("darkkhaki", 0xBDB76B),
            ("darkmagenta", 0x8B008B), ("darkolivegreen", 0x556B2F), ("darkorange", 0xFF8C00), ("darkorchid", 0x9932CC),
            ("darkred", 0x8B0000), ("darksalmon", 0xE9967A), ("darkseagreen", 0x8FBC8F), ("darkslateblue", 0x483D8B),
            ("darkslategray", 0x2F4F4F), ("darkslategrey", 0x2F4F4F), ("darkturquoise", 0x00CED1),
            ("darkviolet", 0x9400D3), ("deeppink", 0xFF1493), ("deepskyblue", 0x00BFFF), ("dimgray", 0x696969),
            ("dimgrey", 0x696969), ("dodgerblue", 0x1E90FF), ("firebrick", 0xB22222), ("floralwhite", 0xFFFAF0),
            ("forestgreen", 0x228B22), ("fuchsia", 0xFF00FF), ("gainsboro", 0xDCDCDC), ("ghostwhite", 0xF8F8FF),
            ("gold", 0xFFD700), ("goldenrod", 0xDAA520), ("gray", 0x808080), ("green", 0x008000),
            ("greenyellow", 0xADFF2F), ("grey", 0x808080), ("honeydew", 0xF0FFF0), ("hotpink", 0xFF69B4),
            ("indianred", 0xCD5C5C), ("indigo", 0x4B0082), ("ivory", 0xFFFFF0), ("khaki", 0xF0E68C),
            ("lavender", 0xE6E6FA), ("lavenderblush", 0xFFF0F5), ("lawngreen", 0x7CFC00), ("lemonchiffon", 0xFFFACD),
            ("lightblue", 0xADD8E6), ("lightcoral", 0xF08080), ("lightcyan", 0xE0FFFF),
            ("lightgoldenrodyellow", 0xFAFAD2), ("lightgray", 0xD3D3D3), ("lightgreen", 0x90EE90),
            ("lightgrey", 0xD3D3D3), ("lightpink", 0xFFB6C1), ("lightsalmon", 0xFFA07A), ("lightseagreen", 0x20B2AA),
            ("lightskyblue", 0x87CEFA), ("lightslategray", 0x778899), ("lightslategrey", 0x778899),
            ("lightsteelblue", 0xB0C4DE), ("lightyellow", 0xFFFFE0), ("lime", 0x00FF00), ("limegreen", 0x32CD32),
            ("linen", 0xFAF0E6), ("magenta", 0xFF00FF), ("maroon", 0x800000), ("mediumaquamarine", 0x66CDAA),
            ("mediumblue", 0x0000CD), ("mediumorchid", 0xBA55D3), ("mediumpurple", 0x9370DB),
            ("mediumseagreen", 0x3CB371), ("mediumslateblue", 0x7B68EE), ("mediumspringgreen", 0x00FA9A),
            ("mediumturquoise", 0x48D1CC), ("mediumvioletred", 0xC71585), ("midnightblue", 0x191970),
            ("mintcream", 0xF5FFFA), ("mistyrose", 0xFFE4E1), ("moccasin", 0xFFE4B5), ("navajowhite", 0xFFDEAD),
            ("navy", 0x000080), ("oldlace", 0xFDF5E6), ("olive", 0x808000), ("olivedrab", 0x6B8E23),
            ("orange", 0xFFA500), ("orangered", 0xFF4500), ("orchid", 0xDA70D6), ("palegoldenrod", 0xEEE8AA),
            ("palegreen", 0x98FB98), ("paleturquoise", 0xAFEEEE), ("palevioletred", 0xDB7093), ("papayawhip", 0xFFEFD5),
            ("peachpuff", 0xFFDAB9), ("peru", 0xCD853F), ("pink", 0xFFC0CB), ("plum", 0xDDA0DD),
            ("powderblue", 0xB0E0E6), ("purple", 0x800080), ("rebeccapurple", 0x663399), ("red", 0xFF0000),
            ("rosybrown", 0xBC8F8F), ("royalblue", 0x4169E1), ("saddlebrown", 0x8B4513), ("salmon", 0xFA8072),
            ("sandybrown", 0xF4A460), ("seagreen", 0x2E8B57), ("seashell", 0xFFF5EE), ("sienna", 0xA0522D),
            ("silver", 0xC0C0C0), ("skyblue", 0x87CEEB), ("slateblue", 0x6A5ACD), ("slategray", 0x708090),
            ("slategrey", 0x708090), ("snow", 0xFFFAFA), ("springgreen", 0x00FF7F), ("steelblue", 0x4682B4),
            ("tan", 0xD2B48C), ("teal", 0x008080), ("thistle", 0xD8BFD8), ("tomato", 0xFF6347),
            ("turquoise", 0x40E0D0), ("violet", 0xEE82EE), ("wheat", 0xF5DEB3), ("white", 0xFFFFFF),
            ("whitesmoke", 0xF5F5F5), ("yellow", 0xFFFF00), ("yellowgreen", 0x9ACD32),
        ]
        var names = Dictionary(uniqueKeysWithValues: table.map { name, rgb in
            (name, Color(red: UInt8(rgb >> 16 & 0xFF), green: UInt8(rgb >> 8 & 0xFF), blue: UInt8(rgb & 0xFF)))
        })
        names["transparent"] = .transparent
        return names
    }()
}

/// Expands shorthand properties to the longhands the cascade works with.
enum Shorthands {
    static let sides = ["top", "right", "bottom", "left"]

    /// The longhands `property: value` sets; a longhand, or a property pgmk doesn't know, as it is.
    static func expand(property: String, value: String) -> [(property: String, value: String)] {
        let parts = words(value)
        switch property {
        case "margin", "padding":
            return boxSides(parts).map { ("\(property)-\($0.side)", $0.value) }
        case "border-width", "border-style", "border-color":
            let kind = property.dropFirst("border-".count)
            return boxSides(parts).map { ("border-\($0.side)-\(kind)", $0.value) }
        case "border":
            return sides.flatMap { border("border-\($0)", parts) }
        case "border-top", "border-right", "border-bottom", "border-left":
            return border(property, parts)
        case "background":
            // The color, the image, and how it repeats are drawn; the shorthand sets what it leaves out back to
            // CSS's initial values. Where the image goes is always the top left.
            let color = parts.first { Color.parse($0) != nil } ?? "transparent"
            let image = parts.first { $0.lowercased().hasPrefix("url(") } ?? "none"
            let repeats = ["repeat", "repeat-x", "repeat-y", "no-repeat"]
            let repeating = parts.first { repeats.contains($0.lowercased()) } ?? "repeat"
            return [("background-color", color), ("background-image", image), ("background-repeat", repeating)]
        case "flex":
            return flex(parts)
        case "flex-flow":
            // What it leaves out goes back to its initial value.
            let wraps = parts.first { $0.lowercased().contains("wrap") }
            return [("flex-direction", parts.first { $0 != wraps } ?? "row"), ("flex-wrap", wraps ?? "nowrap")]
        case "gap", "grid-gap":
            // Between rows, then between columns; one is both.
            guard (1...2).contains(parts.count) else {
                return []
            }
            return [("row-gap", parts[0]), ("column-gap", parts[parts.count - 1])]
        case "grid-row-gap", "grid-column-gap":
            return [(String(property.dropFirst("grid-".count)), value)]
        case "font":
            return font(value)
        case "text-decoration":
            return [("text-decoration-line", value)]
        case "list-style":
            // Only the marker's type is drawn; a type left out goes back to disc, and `none` takes it away.
            let types = ["disc", "circle", "square", "decimal", "decimal-leading-zero", "lower-alpha", "lower-latin",
                         "upper-alpha", "upper-latin", "lower-roman", "upper-roman", "none"]
            return [("list-style-type", parts.first { types.contains($0.lowercased()) } ?? "disc")]
        default:
            return [(property, value)]
        }
    }

    /// A value's words, split at spaces outside parentheses and quotes, so `rgb(0, 0, 0)` stays one.
    static func words(_ value: String) -> [String] {
        StyleSheet.split(value.replacingOccurrences(of: "\t", with: " ").replacingOccurrences(of: "\n", with: " "), on: UInt8(ascii: " "))
    }

    // One to four values for top, right, bottom, and left, as margin and padding take them.
    private static func boxSides(_ parts: [String]) -> [(side: String, value: String)] {
        let values: [String]
        switch parts.count {
        case 1: values = [parts[0], parts[0], parts[0], parts[0]]
        case 2: values = [parts[0], parts[1], parts[0], parts[1]]
        case 3: values = [parts[0], parts[1], parts[2], parts[1]]
        case 4: values = parts
        default: return []
        }
        return zip(sides, values).map { ($0, $1) }
    }

    // flex: none, auto, or [grow [shrink]] and [basis], in either order; one that can't be read sets nothing.
    private static func flex(_ parts: [String]) -> [(property: String, value: String)] {
        func all(_ grow: String, _ shrink: String, _ basis: String) -> [(property: String, value: String)] {
            [("flex-grow", grow), ("flex-shrink", shrink), ("flex-basis", basis)]
        }
        if parts.count == 1 {
            switch parts[0].lowercased() {
            case "none": return all("0", "0", "auto")
            case "initial": return all("0", "1", "auto")
            case "inherit": return all("inherit", "inherit", "inherit")
            default: break
            }
        }
        var factors: [String] = []
        var basis: String?
        for part in parts {
            if factors.count < 2, let factor = Float(part) {
                guard factor.isFinite, factor >= 0 else {
                    return []
                }
                factors.append(part)
            } else if basis == nil, part.lowercased() == "content"
                || Length.parse(part, em: 16, viewport: Viewport(width: 0, height: 0)) != nil {
                basis = part
            } else {
                return []
            }
        }
        guard !parts.isEmpty else {
            return []
        }
        // With a factor and no basis, an item starts from nothing; with only a basis, it grows and shrinks.
        return all(factors.first ?? "1", factors.count > 1 ? factors[1] : "1", basis ?? "0%")
    }

    private static let borderStyles: Set<String> = [
        "none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset",
    ]

    // A border side's width, style, and color, in any order; what's left out goes back to its initial value.
    private static func border(_ side: String, _ parts: [String]) -> [(property: String, value: String)] {
        var width = "medium"
        var style = "none"
        var color = "currentcolor"
        for part in parts {
            let lower = part.lowercased()
            if borderStyles.contains(lower) {
                style = lower
            } else if ["thin", "medium", "thick"].contains(lower) || Length.parse(lower, em: 16, viewport: Viewport(width: 0, height: 0)) != nil {
                width = lower
            } else {
                color = part
            }
        }
        return [("\(side)-width", width), ("\(side)-style", style), ("\(side)-color", color)]
    }

    // font: [style] [variant] [weight] size[/line-height] family.
    private static func font(_ value: String) -> [(property: String, value: String)] {
        let parts = words(value)
        var result: [(String, String)] = [
            ("font-style", "normal"), ("font-weight", "normal"), ("line-height", "normal"),
        ]
        for (index, part) in parts.enumerated() {
            let lower = part.lowercased()
            if ["italic", "oblique"].contains(lower) {
                result[0].1 = lower
            } else if ["bold", "bolder", "lighter"].contains(lower) || (Int(lower).map { $0 >= 100 && $0 <= 900 } ?? false) {
                result[1].1 = lower
            } else if ["normal", "small-caps"].contains(lower) {
                continue
            } else {
                // The size, perhaps with a line height, then the family, which is the rest.
                let size = lower.split(separator: "/", maxSplits: 1).map(String.init)
                result.append(("font-size", size[0]))
                if size.count == 2 {
                    result[2].1 = size[1]
                }
                let family = parts[(index + 1)...].joined(separator: " ")
                if !family.isEmpty {
                    result.append(("font-family", family))
                }
                return result
            }
        }
        // No size, so it isn't a font shorthand CSS accepts; a system font name such as `caption` falls here too.
        return []
    }
}
