import Foundation
import Raylib

/// Lays out pages and draws them into PNGs, in a hidden raylib window that stays open between pages, so the font
/// and the GL context are made once.
///
/// raylib has one window per process, so make one renderer, on the main thread, and `close()` it when done.
@MainActor
public final class Renderer {
    /// The size glyphs are rasterized at. Text is drawn from them at any size, smaller through mipmaps.
    private static let atlasSize = 32
    /// The most characters kept in the font at once; past it, the font is made again with only the page's.
    private static let maximumCodepoints = 8192

    private let fontPath: String
    private var isOpen = false
    private var font: Font?
    private var codepoints: Set<Int32> = []
    /// Each loaded character's advance at ``atlasSize``, so layout can measure without touching raylib.
    private var advances: [UInt32: Float] = [:]

    /// How long the last page took to lay out, to draw, and to write, for `OMNIPAGE_RENDER_TIMING`.
    public private(set) var lastTimes: (layout: Duration, draw: Duration, write: Duration) = (.zero, .zero, .zero)

    /// Opens the hidden window, which needs a display even though nothing shows.
    public init() throws(RenderError) {
        guard let url = Bundle.module.url(forResource: "OpenSans-Regular", withExtension: "ttf", subdirectory: "fonts"),
              FileManager.default.isReadableFile(atPath: url.path) else {
            throw .missingFont("OpenSans-Regular.ttf")
        }
        fontPath = url.path
        SetTraceLogLevel(.error)
        SetConfigFlags([.windowHidden])
        InitWindow(1, 1, "omnipage-render")
        guard IsWindowReady() else {
            throw .noDisplay
        }
        isOpen = true
    }

    /// Closes the window. The renderer draws nothing after.
    public func close() {
        guard isOpen else {
            return
        }
        if let font {
            UnloadFont(font)
        }
        font = nil
        CloseWindow()
        isOpen = false
    }

    /// Lays out the page `request` carries, draws the part it asks for into its output, and returns the layout.
    public func render(_ request: RenderRequest) throws(RenderError) -> PageLayout {
        guard isOpen else {
            throw .drawingFailed("the renderer is closed")
        }
        try request.validate()
        let clock = ContinuousClock()
        let started = clock.now
        let font = try loadFont(for: request.nodes)

        let advances = advances
        let fallback = advances[0x3F] ?? Float(Self.atlasSize) / 2
        let atlas = Float(font.baseSize)
        var layout = PageLayout(nodes: request.nodes, width: request.width) { scalar, size in
            (advances[scalar.value] ?? fallback) * size / atlas
        }

        let laidOut = clock.now
        let width = Int(request.width.rounded(.up))
        let height = Int(request.height.rounded(.up))
        let target = LoadRenderTexture(width, height)
        guard IsRenderTextureValid(target) else {
            throw .drawingFailed("raylib couldn't make a \(width) by \(height) picture")
        }
        defer { UnloadRenderTexture(target) }

        let top = request.top ?? 0
        BeginTextureMode(target)
        // What a browser draws behind a page that sets no background of its own.
        ClearBackground(.white)
        for piece in layout.pieces where piece.y < top + request.height && piece.y + piece.height > top {
            draw(piece, of: layout.texts[piece.node], font: font, top: top)
        }
        EndTextureMode()

        let drawn = clock.now
        var image = LoadImageFromTexture(target.texture)
        defer { UnloadImage(image) }
        // A render texture is stored bottom row first.
        ImageFlipVertical(&image)
        guard ExportImage(image, request.output) else {
            throw .drawingFailed("raylib couldn't write \(request.output)")
        }
        layout.keepAdvances(from: top, to: top + request.height)
        lastTimes = (laidOut - started, drawn - laidOut, clock.now - drawn)
        return layout
    }

    private func draw(_ piece: PageLayout.Piece, of units: [UInt16], font: Font, top: Float) {
        let color = Color(r: piece.style.color.red, g: piece.style.color.green, b: piece.style.color.blue, a: 255)
        var x = piece.x
        for (offset, advance) in piece.advances.enumerated() {
            let index = piece.start + offset
            defer { x += advance }
            guard advance > 0, index < units.count, let scalar = Self.scalar(at: index, in: units),
                  !scalar.properties.isWhitespace else {
                continue
            }
            DrawTextCodepoint(font, Int(scalar.value), Vector2(x: x, y: piece.textTop - top), piece.style.size, color)
        }
        if piece.style.underline, piece.width > 0 {
            let thickness = max(1, (piece.style.size / 16).rounded())
            let y = piece.textTop + piece.style.size * 1.05 - top
            DrawRectangleRec(Rectangle(x: piece.x, y: y, width: piece.width, height: thickness), color)
        }
    }

    private static func scalar(at index: Int, in units: [UInt16]) -> Unicode.Scalar? {
        let unit = units[index]
        if UTF16.isLeadSurrogate(unit), index + 1 < units.count, UTF16.isTrailSurrogate(units[index + 1]) {
            return UTF16.decode(UTF16.EncodedScalar([unit, units[index + 1]]))
        }
        return Unicode.Scalar(unit)
    }

    // The font, with every character the page uses. It's made again when a page uses one it hasn't, so a page drawn
    // as it's typed in rarely makes it again.
    private func loadFont(for nodes: [RenderRequest.Node]) throws(RenderError) -> Font {
        var wanted = Set<Int32>([0x20, 0x3F])
        for node in nodes {
            guard let text = node.text else {
                continue
            }
            for scalar in text.unicodeScalars where scalar.value >= 0x20 {
                wanted.insert(Int32(scalar.value))
            }
        }
        if let font, wanted.isSubset(of: codepoints) {
            return font
        }

        var union = codepoints.union(wanted)
        if union.count > Self.maximumCodepoints {
            union = wanted
        }
        var list = union.sorted()
        var loaded = LoadFontEx(fontPath, Self.atlasSize, &list, list.count)
        guard IsFontValid(loaded) else {
            throw .missingFont(fontPath)
        }
        GenTextureMipmaps(&loaded.texture)
        SetTextureFilter(loaded.texture, .trilinear)
        if let font {
            UnloadFont(font)
        }
        font = loaded
        codepoints = union

        advances = [:]
        for codepoint in list {
            let glyph = GetGlyphInfo(loaded, Int(codepoint))
            // As raylib's DrawTextEx moves the pen.
            let advance = glyph.advanceX == 0 ? GetGlyphAtlasRec(loaded, Int(codepoint)).width : Float(glyph.advanceX)
            advances[UInt32(codepoint)] = advance
        }
        return loaded
    }
}
