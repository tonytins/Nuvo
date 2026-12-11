import Foundation

/// The kinds of type omnipage-render draws in, one font each, after browsers' generic families.
public enum Family: String, Sendable, CaseIterable {
    case serif
    case sans
    case mono
}

/// One font file: a family, upright or italic, regular or bold.
public struct Face: Hashable, Sendable {
    public var family: Family
    public var bold: Bool
    public var italic: Bool

    public init(family: Family, bold: Bool = false, italic: Bool = false) {
        self.family = family
        self.bold = bold
        self.italic = italic
    }

    /// The bundled file it's drawn from. The Liberation fonts match the widths of Times New Roman, Arial, and
    /// Courier New, which most pages of FrontPage's and Dreamweaver's day ask for, so lines wrap where they did.
    var fileName: String {
        let family = switch family {
        case .serif: "Serif"
        case .sans: "Sans"
        case .mono: "Mono"
        }
        let style = switch (bold, italic) {
        case (false, false): "Regular"
        case (true, false): "Bold"
        case (false, true): "Italic"
        case (true, true): "BoldItalic"
        }
        return "Liberation\(family)-\(style)"
    }
}

/// A font's vertical measurements, in ems.
public struct FontMetrics: Sendable, Equatable {
    /// How far its tallest letters reach above the baseline.
    public var ascent: Float
    /// How far its lowest reach below, as a positive number.
    public var descent: Float
    /// The space it asks for between lines.
    public var lineGap: Float

    public init(ascent: Float, descent: Float, lineGap: Float = 0) {
        self.ascent = ascent
        self.descent = descent
        self.lineGap = lineGap
    }

    /// The height of a line of it when CSS says `line-height: normal`.
    public var normalLineHeight: Float { ascent + descent + lineGap }
}

/// What layout needs to know about the fonts: how wide each character is, and how tall each face is.
public protocol Fonts {
    /// How far `scalar` moves the pen in `face`, in ems.
    func advance(of scalar: Unicode.Scalar, in face: Face) -> Float
    func metrics(of face: Face) -> FontMetrics
    /// How far each character moves the pen in `face`, in ems, as one function, so a run of text in one face finds
    /// its font once.
    func widths(of face: Face) -> @Sendable (UInt32) -> Float
}

extension Fonts {
    public func widths(of face: Face) -> @Sendable (UInt32) -> Float {
        let fixed = advance(of: "n", in: face)
        return { _ in fixed }
    }
}

/// The bundled fonts, read from the package's resources.
public struct FontLibrary: Fonts, Sendable {
    private let files: [Face: FontFile]

    /// Where each face's file is, for raylib to rasterize.
    public let paths: [Face: String]

    /// Reads every face, or says which is missing or unreadable.
    public init() throws(RenderError) {
        var files: [Face: FontFile] = [:]
        var paths: [Face: String] = [:]
        for family in Family.allCases {
            for bold in [false, true] {
                for italic in [false, true] {
                    let face = Face(family: family, bold: bold, italic: italic)
                    guard let url = Bundle.module.url(forResource: face.fileName, withExtension: "ttf", subdirectory: "fonts"),
                          let data = try? Data(contentsOf: url),
                          let file = FontFile(data) else {
                        throw .missingFont("\(face.fileName).ttf")
                    }
                    files[face] = file
                    paths[face] = url.path
                }
            }
        }
        self.files = files
        self.paths = paths
    }

    public func advance(of scalar: Unicode.Scalar, in face: Face) -> Float {
        files[face]?.advance(of: scalar.value) ?? 0.5
    }

    public func metrics(of face: Face) -> FontMetrics {
        files[face]?.metrics ?? FontMetrics(ascent: 0.9, descent: 0.2)
    }

    public func widths(of face: Face) -> @Sendable (UInt32) -> Float {
        guard let file = files[face] else {
            return { _ in 0.5 }
        }
        return { file.advance(of: $0) }
    }
}

/// The parts of a TrueType file layout needs: its vertical metrics, and each character's advance. Every read is
/// checked against the file's length, so a damaged file is refused rather than read past its end.
public struct FontFile: Sendable {
    private let bytes: [UInt8]
    private let unitsPerEm: Float
    private let advances: [UInt16]
    private let cmap: CharacterMap
    /// The advances of the first 256 characters, which most pages are mostly made of, looked up once.
    private var latin: [Float] = []

    public let metrics: FontMetrics

    private enum CharacterMap: Sendable {
        /// Format 4: segments of the basic plane. Where the subtable starts.
        case segments(Int)
        /// Format 12: groups of characters anywhere in Unicode. Where the subtable starts.
        case groups(Int)
    }

    /// Reads a font, or gives `nil` for a file that isn't one it can read.
    public init?(_ data: Data) {
        let bytes = [UInt8](data)
        self.bytes = bytes
        func table(_ tag: String) -> (offset: Int, length: Int)? {
            guard let count = Self.u16(bytes, 4) else {
                return nil
            }
            let wanted = Array(tag.utf8)
            for index in 0..<Int(count) {
                let record = 12 + index * 16
                guard record + 16 <= bytes.count else {
                    return nil
                }
                if Array(bytes[record..<record + 4]) == wanted,
                   let offset = Self.u32(bytes, record + 8), let length = Self.u32(bytes, record + 12),
                   Int(offset) + Int(length) <= bytes.count {
                    return (Int(offset), Int(length))
                }
            }
            return nil
        }

        guard let head = table("head"), let hhea = table("hhea"), let hmtx = table("hmtx"), let cmapTable = table("cmap"),
              let units = Self.u16(bytes, head.offset + 18), units > 0,
              let ascender = Self.i16(bytes, hhea.offset + 4), let descender = Self.i16(bytes, hhea.offset + 6),
              let lineGap = Self.i16(bytes, hhea.offset + 8), let metricCount = Self.u16(bytes, hhea.offset + 34),
              metricCount > 0, Int(metricCount) * 4 <= hmtx.length else {
            return nil
        }
        unitsPerEm = Float(units)
        metrics = FontMetrics(
            ascent: Float(ascender) / unitsPerEm,
            descent: Float(-descender) / unitsPerEm,
            lineGap: Float(max(0, lineGap)) / unitsPerEm
        )
        advances = (0..<Int(metricCount)).map { Self.u16(bytes, hmtx.offset + $0 * 4) ?? 0 }

        // The Unicode subtables, the full one first.
        guard let subtableCount = Self.u16(bytes, cmapTable.offset + 2) else {
            return nil
        }
        var segments: Int?
        var groups: Int?
        for index in 0..<Int(subtableCount) {
            let record = cmapTable.offset + 4 + index * 8
            guard let platform = Self.u16(bytes, record), let encoding = Self.u16(bytes, record + 2),
                  let offset = Self.u32(bytes, record + 4) else {
                return nil
            }
            let start = cmapTable.offset + Int(offset)
            guard platform == 0 || (platform == 3 && (encoding == 1 || encoding == 10)), let format = Self.u16(bytes, start) else {
                continue
            }
            if format == 12 {
                groups = start
            } else if format == 4 {
                segments = segments ?? start
            }
        }
        if let groups {
            cmap = .groups(groups)
        } else if let segments {
            cmap = .segments(segments)
        } else {
            return nil
        }
        latin = (0..<256).map { lookUpAdvance(of: UInt32($0)) }
    }

    /// How far `character` moves the pen, in ems; a character the font hasn't takes its missing glyph's.
    public func advance(of character: UInt32) -> Float {
        character < latin.count ? latin[Int(character)] : lookUpAdvance(of: character)
    }

    private func lookUpAdvance(of character: UInt32) -> Float {
        let glyph = glyph(for: character)
        let advance = glyph < advances.count ? advances[glyph] : advances[advances.count - 1]
        return Float(advance) / unitsPerEm
    }

    /// The glyph `character` is drawn with, or 0, the missing glyph.
    func glyph(for character: UInt32) -> Int {
        switch cmap {
        case let .groups(start):
            guard let count = Self.u32(bytes, start + 12) else {
                return 0
            }
            // Groups are in order; a binary search finds the one that might hold it.
            var low = 0
            var high = Int(count) - 1
            while low <= high {
                let middle = (low + high) / 2
                let group = start + 16 + middle * 12
                guard let first = Self.u32(bytes, group), let last = Self.u32(bytes, group + 4),
                      let glyph = Self.u32(bytes, group + 8) else {
                    return 0
                }
                if character < first {
                    high = middle - 1
                } else if character > last {
                    low = middle + 1
                } else {
                    return Int(glyph + (character - first))
                }
            }
            return 0
        case let .segments(start):
            guard character <= 0xFFFF, let doubled = Self.u16(bytes, start + 6) else {
                return 0
            }
            let count = Int(doubled) / 2
            let ends = start + 14
            let starts = ends + count * 2 + 2
            let deltas = starts + count * 2
            let rangeOffsets = deltas + count * 2
            // Segments are in order of their ends; a binary search finds the first that ends at or after it.
            var low = 0
            var high = count
            while low < high {
                let middle = (low + high) / 2
                guard let end = Self.u16(bytes, ends + middle * 2) else {
                    return 0
                }
                if UInt32(end) < character {
                    low = middle + 1
                } else {
                    high = middle
                }
            }
            if low < count {
                let segment = low
                guard let first = Self.u16(bytes, starts + segment * 2), character >= UInt32(first),
                      let delta = Self.u16(bytes, deltas + segment * 2),
                      let rangeOffset = Self.u16(bytes, rangeOffsets + segment * 2) else {
                    return 0
                }
                if rangeOffset == 0 {
                    return Int((character + UInt32(delta)) & 0xFFFF)
                }
                let at = rangeOffsets + segment * 2 + Int(rangeOffset) + Int(character - UInt32(first)) * 2
                guard let glyph = Self.u16(bytes, at), glyph != 0 else {
                    return 0
                }
                return Int((UInt32(glyph) + UInt32(delta)) & 0xFFFF)
            }
            return 0
        }
    }

    private static func u16(_ bytes: [UInt8], _ at: Int) -> UInt16? {
        guard at >= 0, at + 2 <= bytes.count else {
            return nil
        }
        return UInt16(bytes[at]) << 8 | UInt16(bytes[at + 1])
    }

    private static func i16(_ bytes: [UInt8], _ at: Int) -> Int16? {
        u16(bytes, at).map { Int16(bitPattern: $0) }
    }

    private static func u32(_ bytes: [UInt8], _ at: Int) -> UInt32? {
        guard let high = u16(bytes, at), let low = u16(bytes, at + 2) else {
            return nil
        }
        return UInt32(high) << 16 | UInt32(low)
    }
}
