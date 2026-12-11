import Foundation

/// An image file's kind and size, read from its first bytes rather than its name. The layout needs only the size, so
/// an image omnipage-render can't decode, such as a JPEG, still takes its place on the page, drawn as a placeholder.
public struct ImageFile: Sendable, Equatable {
    public enum Kind: String, Sendable {
        case png, gif, bmp, qoi, jpeg, webp
    }

    public var kind: Kind
    public var width: Int
    public var height: Int

    /// The largest image file read.
    public static let maximumSize = 8 * 1024 * 1024

    /// The type raylib decodes this kind as, or `nil` for a kind its build leaves out: JPEG and WebP.
    public var decoderType: String? {
        switch kind {
        case .png: ".png"
        case .gif: ".gif"
        case .bmp: ".bmp"
        case .qoi: ".qoi"
        case .jpeg, .webp: nil
        }
    }

    /// Reads the file at `path`: its bytes and what they are. `nil` when it's missing, unreadable, larger than
    /// ``maximumSize``, or not an image of a kind it knows.
    public static func read(path: String) -> (file: ImageFile, bytes: [UInt8])? {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: path),
              attributes[.type] as? FileAttributeType == .typeRegular,
              let size = attributes[.size] as? Int, size <= maximumSize,
              let data = FileManager.default.contents(atPath: path), data.count <= maximumSize else {
            return nil
        }
        let bytes = [UInt8](data)
        return read(bytes).map { ($0, bytes) }
    }

    /// What `bytes` are, from their header; `nil` when they're none of the kinds known, or say a size of nothing.
    public static func read(_ bytes: [UInt8]) -> ImageFile? {
        func at(_ index: Int) -> Int? {
            index >= 0 && index < bytes.count ? Int(bytes[index]) : nil
        }
        func big16(_ index: Int) -> Int? {
            guard let high = at(index), let low = at(index + 1) else { return nil }
            return high << 8 | low
        }
        func big32(_ index: Int) -> Int? {
            guard let high = big16(index), let low = big16(index + 2) else { return nil }
            return high << 16 | low
        }
        func little16(_ index: Int) -> Int? {
            guard let low = at(index), let high = at(index + 1) else { return nil }
            return high << 8 | low
        }
        func little32(_ index: Int) -> Int? {
            guard let low = little16(index), let high = little16(index + 2) else { return nil }
            return high << 16 | low
        }
        func starts(with prefix: [UInt8], at offset: Int = 0) -> Bool {
            bytes.count >= offset + prefix.count && Array(bytes[offset..<offset + prefix.count]) == prefix
        }
        func found(_ kind: Kind, _ width: Int?, _ height: Int?) -> ImageFile? {
            guard let width, let height, width > 0, height > 0 else { return nil }
            return ImageFile(kind: kind, width: width, height: height)
        }

        if starts(with: [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) {
            return found(.png, big32(16), big32(20))
        }
        if starts(with: Array("GIF87a".utf8)) || starts(with: Array("GIF89a".utf8)) {
            return found(.gif, little16(6), little16(8))
        }
        if starts(with: Array("BM".utf8)) {
            // The oldest header holds 16-bit sides; the rest 32-bit ones, the height negative when rows go down.
            if little32(14) == 12 {
                return found(.bmp, little16(18), little16(20))
            }
            let height = little32(22).map { $0 >= 1 << 31 ? (1 << 32) - $0 : $0 }
            return found(.bmp, little32(18), height)
        }
        if starts(with: Array("qoif".utf8)) {
            return found(.qoi, big32(4), big32(8))
        }
        if starts(with: Array("RIFF".utf8)), starts(with: Array("WEBP".utf8), at: 8) {
            if starts(with: Array("VP8 ".utf8), at: 12) {
                return found(.webp, little16(26).map { $0 & 0x3FFF }, little16(28).map { $0 & 0x3FFF })
            }
            if starts(with: Array("VP8L".utf8), at: 12), let bits = little32(21) {
                return found(.webp, (bits & 0x3FFF) + 1, (bits >> 14 & 0x3FFF) + 1)
            }
            if starts(with: Array("VP8X".utf8), at: 12),
               let width = little16(24), let widthHigh = at(26), let height = little16(27), let heightHigh = at(29) {
                return found(.webp, (widthHigh << 16 | width) + 1, (heightHigh << 16 | height) + 1)
            }
            return nil
        }
        if starts(with: [0xFF, 0xD8]) {
            // A JPEG's size is in its start-of-frame segment, somewhere after the segments before it.
            var index = 2
            while let marker = at(index + 1), at(index) == 0xFF {
                switch marker {
                case 0xFF:
                    index += 1
                case 0x01, 0xD0...0xD9:
                    index += 2
                case 0xC0...0xCF where marker != 0xC4 && marker != 0xC8 && marker != 0xCC:
                    return found(.jpeg, big16(index + 7), big16(index + 5))
                default:
                    guard let length = big16(index + 2), length >= 2 else {
                        return nil
                    }
                    index += 2 + length
                }
            }
            return nil
        }
        return nil
    }
}
