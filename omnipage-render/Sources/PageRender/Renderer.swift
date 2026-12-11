import Foundation
import Raylib

/// Lays out pages and draws them into PNGs, in a hidden raylib window that stays open between pages, so fonts and
/// the GL context are made once.
///
/// raylib has one window per process, so make one renderer, on the main thread, and `close()` it when done.
@MainActor
public final class Renderer {
    /// The size glyphs are rasterized at. Text is drawn from them at any size, smaller through mipmaps.
    private static let atlasSize = 48
    /// The most characters kept in a font at once; past it, the font is made again with only the page's.
    private static let maximumCodepoints = 8192

    private let library: FontLibrary
    private var isOpen = false
    /// The faces raylib has made so far, each with the characters it has.
    private var loaded: [Face: (font: Font, codepoints: Set<Int32>)] = [:]

    /// How long the last page took to lay out, to draw, and to write, for `OMNIPAGE_RENDER_TIMING`.
    public private(set) var lastTimes: (layout: Duration, draw: Duration, write: Duration) = (.zero, .zero, .zero)

    /// Reads the fonts and opens the hidden window, which needs a display even though nothing shows.
    public init() throws(RenderError) {
        library = try FontLibrary()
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
        for (font, _) in loaded.values {
            UnloadFont(font)
        }
        loaded = [:]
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
        var layout = PageLayout(nodes: request.nodes, width: request.width, linked: request.linked, fonts: library)
        let laidOut = clock.now

        let top = request.top ?? 0
        let bottom = top + request.height
        let shown = layout.pieces.filter { $0.y < bottom && $0.y + $0.height > top && $0.width > 0 }
        var fonts: [Face: Font] = [:]
        for face in Set(shown.map(\.style.face)) {
            fonts[face] = try font(face, for: shown.filter { $0.style.face == face }, texts: layout.texts)
        }

        let width = Int(request.width.rounded(.up))
        let height = Int(request.height.rounded(.up))
        let target = LoadRenderTexture(width, height)
        guard IsRenderTextureValid(target) else {
            throw .drawingFailed("raylib couldn't make a \(width) by \(height) picture")
        }
        defer { UnloadRenderTexture(target) }

        BeginTextureMode(target)
        // What a browser draws behind a page that sets no background of its own.
        ClearBackground(Self.color(layout.background ?? .white))
        // Boxes come parents first, so what's inside is drawn over what it's in; then the text over all of them.
        for box in layout.boxes where box.y < bottom && box.y + box.height > top {
            draw(box, top: top)
        }
        for piece in shown {
            if let font = fonts[piece.style.face] {
                draw(piece, of: layout.texts[piece.node], font: font, top: top)
            }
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
        layout.keepAdvances(from: top, to: bottom)
        lastTimes = (laidOut - started, drawn - laidOut, clock.now - drawn)
        return layout
    }

    private func draw(_ box: PageLayout.Box, top: Float) {
        let y = box.y - top
        if let background = box.style.background {
            DrawRectangleRec(Rectangle(x: box.x, y: y, width: box.width, height: box.height), Self.color(background))
        }
        guard box.isBlock else {
            return
        }
        // Each side as a solid line, whatever its style.
        let widths = box.style.borderWidth
        let colors = box.style.borderColor.map(Self.color)
        if widths[0] > 0 {
            DrawRectangleRec(Rectangle(x: box.x, y: y, width: box.width, height: widths[0]), colors[0])
        }
        if widths[2] > 0 {
            DrawRectangleRec(Rectangle(x: box.x, y: y + box.height - widths[2], width: box.width, height: widths[2]), colors[2])
        }
        if widths[3] > 0 {
            DrawRectangleRec(Rectangle(x: box.x, y: y, width: widths[3], height: box.height), colors[3])
        }
        if widths[1] > 0 {
            DrawRectangleRec(Rectangle(x: box.x + box.width - widths[1], y: y, width: widths[1], height: box.height), colors[1])
        }
    }

    private func draw(_ piece: PageLayout.Piece, of units: [UInt16], font: Font, top: Float) {
        let style = piece.style
        let color = Self.color(style.color)
        // raylib sizes text by its ascent and descent together, where CSS sizes it by its em.
        let size = piece.ascent + piece.descent
        var x = piece.x
        for (offset, advance) in piece.advances.enumerated() {
            let index = piece.start + offset
            defer { x += advance }
            guard advance > 0, index < units.count, let scalar = Self.scalar(at: index, in: units),
                  !scalar.properties.isWhitespace else {
                continue
            }
            DrawTextCodepoint(font, Int(scalar.value), Vector2(x: x, y: piece.textTop - top), size, color)
        }

        let thickness = max(1, (style.size / 16).rounded())
        let baseline = piece.textTop + piece.ascent - top
        var lines: [Float] = []
        if style.decoration.contains(.underline) {
            lines.append(baseline + style.size * 0.1)
        }
        if style.decoration.contains(.lineThrough) {
            lines.append(baseline - style.size * 0.3)
        }
        if style.decoration.contains(.overline) {
            lines.append(piece.textTop - top)
        }
        for y in lines {
            DrawRectangleRec(Rectangle(x: piece.x, y: y, width: piece.width, height: thickness), color)
        }
    }

    private static func color(_ color: Color) -> Raylib.Color {
        Raylib.Color(r: color.red, g: color.green, b: color.blue, a: color.alpha)
    }

    private static func scalar(at index: Int, in units: [UInt16]) -> Unicode.Scalar? {
        let unit = units[index]
        if UTF16.isLeadSurrogate(unit), index + 1 < units.count, UTF16.isTrailSurrogate(units[index + 1]) {
            return UTF16.decode(UTF16.EncodedScalar([unit, units[index + 1]]))
        }
        return Unicode.Scalar(unit)
    }

    // The face, with every character its pieces use. It's made again when they use one it hasn't, so a page drawn as
    // it's typed in rarely makes it again.
    private func font(_ face: Face, for pieces: [PageLayout.Piece], texts: [[UInt16]]) throws(RenderError) -> Font {
        var wanted = Set<Int32>([0x20, 0x3F])
        for piece in pieces {
            let units = texts[piece.node]
            for index in piece.start..<min(piece.end, units.count) {
                if let scalar = Self.scalar(at: index, in: units), scalar.value >= 0x20 {
                    wanted.insert(Int32(scalar.value))
                }
            }
        }
        if let known = loaded[face], wanted.isSubset(of: known.codepoints) {
            return known.font
        }
        guard let path = library.paths[face] else {
            throw .missingFont(face.fileName)
        }

        var union = (loaded[face]?.codepoints ?? []).union(wanted)
        if union.count > Self.maximumCodepoints {
            union = wanted
        }
        var list = union.sorted()
        var font = LoadFontEx(path, Self.atlasSize, &list, list.count)
        guard IsFontValid(font) else {
            throw .missingFont(path)
        }
        GenTextureMipmaps(&font.texture)
        SetTextureFilter(font.texture, .trilinear)
        if let old = loaded[face] {
            UnloadFont(old.font)
        }
        loaded[face] = (font, union)
        return font
    }
}
