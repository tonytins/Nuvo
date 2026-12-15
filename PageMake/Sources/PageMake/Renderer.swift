import Foundation
import Logging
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

    /// An image read for the last page, kept while its file is unchanged so typing doesn't read it again.
    private struct LoadedImage {
        var modified: Date?
        var size: Int?
        var file: ImageFile
        /// `nil` for an image raylib can't decode, or one too large to draw, which is drawn as a placeholder.
        var texture: Texture2D?
    }
    private var images: [String: LoadedImage] = [:]
    /// The size of the picture being drawn, which shadows are cut to.
    private var canvas = (width: 0, height: 0)
    /// The largest side of an image drawn, and the most pixels of images one page draws; past them, placeholders.
    private static let maximumImageSide = 8192
    private static let maximumImagePixels = 64 * 1024 * 1024

    /// How long the last page took to lay out, to draw, and to write, for `PGMK_TIMING`.
    public private(set) var lastTimes: (layout: Duration, draw: Duration, write: Duration) = (.zero, .zero, .zero)

    /// Reads the fonts and opens the hidden window, which needs a display even though nothing shows.
    public init() throws(RenderError) {
        library = try FontLibrary()
        // raylib writes its messages on standard output, where pgmk answers, so they go through the log instead.
        // Set before the window, as SetTraceLogCallback asks.
        let raylibLog = Logger(label: "raylib")
        SetTraceLogCallback { level, message in
            raylibLog.log(level: Self.logLevel(level), "\(message)")
        }
        SetTraceLogLevel(.error)
        SetConfigFlags([.windowHidden])
        InitWindow(1, 1, "pgmk")
        guard IsWindowReady() else {
            throw .noDisplay
        }
        isOpen = true
    }

    /// The swift-log level for a raylib one; `.fatal`, after which raylib ends the program, is `.critical`.
    nonisolated static func logLevel(_ level: TraceLogLevel) -> Logger.Level {
        switch level {
        case .trace, .all: .trace
        case .debug: .debug
        case .warning: .warning
        case .error: .error
        case .fatal: .critical
        default: .info
        }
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
        for case let texture? in images.values.map(\.texture) {
            UnloadTexture(texture)
        }
        images = [:]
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
        let backgroundFiles = request.backgroundImages ?? [:]
        loadImages(Set(request.imageFiles.values).union(backgroundFiles.values))
        let textures = request.imageFiles.compactMapValues { images[$0]?.texture }
        let backgrounds = backgroundFiles.compactMapValues { images[$0]?.texture }
        var sizes: [Int: ImageSize] = [:]
        for (node, path) in request.imageFiles {
            if let file = images[path]?.file {
                sizes[node] = ImageSize(width: Float(file.width), height: Float(file.height))
            }
        }
        var layout = PageLayout(
            nodes: request.nodes, width: request.width, viewportHeight: request.height,
            scrolled: request.top ?? 0, coveredTop: request.coveredTop ?? 0, linked: request.linked,
            colorScheme: request.colorScheme ?? .light, images: sizes, findsLooks: request.looks == true, backgrounds: Set(backgrounds.keys), fonts: library
        )
        let laidOut = clock.now

        let top = request.top ?? 0
        let bottom = top + request.height
        func isShown(_ piece: PageLayout.Piece) -> Bool {
            piece.y < bottom && piece.y + piece.height > top && piece.width > 0
        }
        func isShown(_ marker: PageLayout.Marker) -> Bool {
            marker.textTop < bottom && marker.textTop + marker.ascent + marker.descent > top
        }
        let shown = layout.pieces.filter(isShown)
        let shownMarkers = layout.markers.filter(isShown)
        var fonts: [Face: Font] = [:]
        for face in Set(shown.map(\.style.face) + shownMarkers.map(\.style.face)) {
            var extra = Set<Int32>()
            for marker in shownMarkers where marker.style.face == face {
                if case let .text(text) = marker.kind {
                    extra.formUnion(text.unicodeScalars.map { Int32($0.value) })
                }
            }
            fonts[face] = try font(face, for: shown.filter { $0.style.face == face }, texts: layout.texts, extra: extra)
        }

        let width = Int(request.width.rounded(.up))
        let height = Int(request.height.rounded(.up))
        let target = LoadRenderTexture(width, height)
        guard IsRenderTextureValid(target) else {
            throw .drawingFailed("raylib couldn't make a \(width) by \(height) picture")
        }
        defer { UnloadRenderTexture(target) }
        canvas = (width, height)

        BeginTextureMode(target)
        // What a browser draws behind a page that sets no background of its own.
        ClearBackground(Self.color(layout.background ?? .white))
        // A layer at a time, each over the one before. In each, boxes come parents first, so what's inside is drawn over
        // what it's in; then the text over all of them.
        for layer in layout.layers {
            for box in layout.boxes[layer.boxes] where box.y < bottom && box.y + box.height > top {
                draw(box, top: top, backgrounds: backgrounds)
            }
            for picture in layout.pictures[layer.pictures] where picture.y < bottom && picture.y + picture.height > top {
                draw(picture, texture: textures[picture.node], top: top)
            }
            for marker in layout.markers[layer.markers] where isShown(marker) {
                if let font = fonts[marker.style.face] {
                    draw(marker, font: font, top: top)
                }
            }
            for piece in layout.pieces[layer.pieces] where isShown(piece) {
                if let font = fonts[piece.style.face] {
                    draw(piece, of: layout.texts[piece.node], font: font, top: top)
                }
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

    private func draw(_ box: PageLayout.Box, top: Float, backgrounds: [String: Texture2D]) {
        let y = box.y - top
        if box.drawsBorders {
            // The first shadow is drawn over the rest.
            for shadow in box.style.shadows.reversed() {
                draw(shadow, around: Rectangle(x: box.x, y: y, width: box.width, height: box.height), canvas: canvas)
            }
        }
        if let background = box.style.background {
            DrawRectangleRec(Rectangle(x: box.x, y: y, width: box.width, height: box.height), Self.color(background))
        }
        if let address = box.style.backgroundImage, let texture = backgrounds[address] {
            drawBackground(texture, in: box, y: y)
        }
        guard box.drawsBorders else {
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

    /// The most layers a shadow's blur is drawn in.
    private nonisolated static let shadowSteps = 16

    // A shadow outside a box, as CSS draws one: the box's shape, moved and spread, blurred. The blur is drawn as layers,
    // each a little larger, rounder, and fainter, so together they fade as a Gaussian blur does, over the blur radius
    // each side of the shape's edge. What's inside the box isn't drawn, as CSS clips a shadow to its outside: the
    // layers are drawn four times, cut to the strips above, below, left, and right of it.
    private func draw(_ shadow: Style.Shadow, around box: Rectangle, canvas: (width: Int, height: Int)) {
        let layers = Self.shadowLayers(shadow)
        guard !layers.isEmpty else {
            return
        }
        let left = Int(box.x.rounded()), top = Int(box.y.rounded())
        let right = Int((box.x + box.width).rounded()), bottom = Int((box.y + box.height).rounded())
        let strips = [
            (0, 0, canvas.width, top),
            (0, bottom, canvas.width, canvas.height - bottom),
            (0, top, left, bottom - top),
            (right, top, canvas.width - right, bottom - top),
        ]
        for (x, y, width, height) in strips {
            let x0 = max(0, x), y0 = max(0, y)
            let x1 = min(canvas.width, x + width), y1 = min(canvas.height, y + height)
            guard x1 > x0, y1 > y0 else {
                continue
            }
            BeginScissorMode(x0, y0, x1 - x0, y1 - y0)
            for layer in layers {
                let rectangle = Rectangle(
                    x: box.x + shadow.x - layer.grow, y: box.y + shadow.y - layer.grow,
                    width: box.width + 2 * layer.grow, height: box.height + 2 * layer.grow
                )
                guard rectangle.width > 0, rectangle.height > 0 else {
                    continue
                }
                var color = Self.color(shadow.color)
                color.a = UInt8(clamping: Int((layer.alpha * 255).rounded()))
                // A square grown outward has corners as round as it grew.
                let radius = max(0, layer.grow - shadow.spread) + max(0, shadow.spread)
                let roundness = radius > 0 ? min(1, 2 * radius / min(rectangle.width, rectangle.height)) : 0
                DrawRectangleRounded(rectangle, roundness, 8, color)
            }
            EndScissorMode()
        }
    }

    /// A shadow's layers, outermost first: how far each grows the box, and its alpha. Each covers those inside it, so
    /// where `k` layers cover, the shadow is as dark as a Gaussian blur makes it at that distance from the edge.
    nonisolated static func shadowLayers(_ shadow: Style.Shadow) -> [(grow: Float, alpha: Float)] {
        let alpha = Float(shadow.color.alpha) / 255
        guard alpha > 0 else {
            return []
        }
        guard shadow.blur > 0 else {
            return [(shadow.spread, alpha)]
        }
        let steps = min(shadowSteps, max(2, Int(shadow.blur.rounded(.up))))
        let band = 2 * shadow.blur / Float(steps)
        // CSS blurs with a standard deviation of half the blur radius.
        let deviation = shadow.blur / 2
        var layers: [(grow: Float, alpha: Float)] = []
        var covered: Float = 0
        for step in 0..<steps {
            let outer = shadow.blur - Float(step) * band
            let distance = step == steps - 1 ? -shadow.blur : outer - band / 2
            // How dark the blur is this far outside the edge: the share of a Gaussian beyond it.
            let spread: Float = deviation * Float(2).squareRoot()
            let beyond: Float = erf(-distance / spread)
            let target: Float = alpha * 0.5 * (1 + beyond)
            let own = covered < 1 ? max(0, 1 - (1 - target) / (1 - covered)) : 0
            layers.append((shadow.spread + outer, own))
            covered = max(covered, target)
        }
        return layers
    }

    // A background image at its own size from the padding box's top left, repeated as its style says and cut off at
    // the padding box's edges. Repeating is the texture's own wrapping: one draw, however small the image.
    private func drawBackground(_ texture: Texture2D, in box: PageLayout.Box, y: Float) {
        let borders = box.drawsBorders ? box.style.borderWidth : [0, 0, 0, 0]
        let area = Rectangle(
            x: box.x + borders[3], y: y + borders[0],
            width: box.width - borders[1] - borders[3], height: box.height - borders[0] - borders[2])
        let imageWidth = Float(texture.width)
        let imageHeight = Float(texture.height)
        let across = box.style.backgroundRepeat == .both || box.style.backgroundRepeat == .across
        let down = box.style.backgroundRepeat == .both || box.style.backgroundRepeat == .down
        let width = across ? area.width : min(area.width, imageWidth)
        let height = down ? area.height : min(area.height, imageHeight)
        guard width > 0, height > 0 else {
            return
        }
        SetTextureWrap(texture, .repeat)
        DrawTexturePro(
            texture, Rectangle(x: 0, y: 0, width: width, height: height),
            Rectangle(x: area.x, y: area.y, width: width, height: height), Vector2(x: 0, y: 0), 0, Self.color(.white))
    }

    // An image scaled to its place, or, for one that couldn't be read, a pale box where it goes.
    private func draw(_ picture: PageLayout.Picture, texture: Texture2D?, top: Float) {
        let place = Rectangle(x: picture.x, y: picture.y - top, width: picture.width, height: picture.height)
        guard let texture else {
            DrawRectangleRec(place, Self.color(Self.placeholderFill))
            DrawRectangleLinesEx(place, 1, Self.color(Self.placeholderEdge))
            return
        }
        let whole = Rectangle(x: 0, y: 0, width: Float(texture.width), height: Float(texture.height))
        DrawTexturePro(texture, whole, place, Vector2(x: 0, y: 0), 0, Self.color(.white))
    }

    /// What a placeholder for an image that can't be drawn is drawn in: a pale grey with a darker edge, as browsers
    /// draw a missing image's box.
    private static let placeholderFill = Color(red: 0xF0, green: 0xF0, blue: 0xF0)
    private static let placeholderEdge = Color(red: 0xA0, green: 0xA0, blue: 0xA0)

    // A bullet is a shape, sized to the text, about the middle of its lower-case letters; a number is text.
    private func draw(_ marker: PageLayout.Marker, font: Font, top: Float) {
        let style = marker.style
        let color = Self.color(style.color)
        let baseline = marker.textTop + marker.ascent - top
        let side = style.size * 0.35
        let centre = Vector2(x: marker.x + side / 2, y: baseline - style.size * 0.27)
        switch marker.kind {
        case .disc:
            DrawCircleV(centre, side / 2, color)
        case .circle:
            DrawRing(centre, max(0, side / 2 - max(1, style.size / 16)), side / 2, 0, 360, 24, color)
        case .square:
            DrawRectangleRec(Rectangle(x: centre.x - side / 2, y: centre.y - side / 2, width: side, height: side), color)
        case let .text(text):
            let widths = library.widths(of: style.face)
            var x = marker.x
            for scalar in text.unicodeScalars {
                DrawTextCodepoint(font, Int(scalar.value), Vector2(x: x, y: marker.textTop - top), marker.ascent + marker.descent, color)
                x += widths(scalar.value) * style.size
            }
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
    private func font(_ face: Face, for pieces: [PageLayout.Piece], texts: [[UInt16]], extra: Set<Int32>) throws(RenderError) -> Font {
        var wanted = Set<Int32>([0x20, 0x3F]).union(extra)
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

    // Reads the images a page names, keeping those already read whose files haven't changed, and lets go of the rest.
    // An image that can't be read has no size, and one that can't be decoded, or is too large, no texture.
    private func loadImages(_ paths: Set<String>) {
        var kept: [String: LoadedImage] = [:]
        var pixels = 0
        for path in paths.sorted() {
            let attributes = try? FileManager.default.attributesOfItem(atPath: path)
            let modified = attributes?[.modificationDate] as? Date
            let size = attributes?[.size] as? Int
            if let known = images[path], known.modified == modified, known.size == size {
                kept[path] = known
                images[path] = nil
                pixels += known.texture.map { Int($0.width) * Int($0.height) } ?? 0
                continue
            }
            guard let (file, bytes) = ImageFile.read(path: path) else {
                continue
            }
            var loadedImage = LoadedImage(modified: modified, size: size, file: file, texture: nil)
            let area = file.width * file.height
            if let type = file.decoderType, file.width <= Self.maximumImageSide, file.height <= Self.maximumImageSide,
               pixels + area <= Self.maximumImagePixels {
                let image = bytes.withUnsafeBufferPointer { buffer in
                    buffer.baseAddress.map { LoadImageFromMemory(type, $0, buffer.count) }
                }
                if let image, IsImageValid(image) {
                    var texture = LoadTextureFromImage(image)
                    UnloadImage(image)
                    if IsTextureValid(texture) {
                        GenTextureMipmaps(&texture)
                        SetTextureFilter(texture, .trilinear)
                        loadedImage.texture = texture
                        pixels += area
                    }
                }
            }
            kept[path] = loadedImage
        }
        // What's left wasn't named this time.
        for case let texture? in images.values.map(\.texture) {
            UnloadTexture(texture)
        }
        images = kept
    }
}
