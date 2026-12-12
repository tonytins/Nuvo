import Foundation
import Logging
import PageMake

// pgmk reads one JSON request per line from standard input and answers each with one line,
// {"map": {...}} or {"error": "..."}, keeping its window open between them, until its input ends.

let usage = """
    usage: pgmk [--serve]

    Lays out and draws pages for Nuvo's design view. It reads one JSON request per line from standard input and \
    answers each with one line on standard output: {"map": {...}}, where it drew everything, or {"error": "..."}. It \
    runs until its input ends. --serve is accepted, and is what it always does.

    It needs a display, such as an Xvfb one, even though its window stays hidden. What it says on standard error \
    is one line a message, "level: message", with swift-log's level names. Set PGMK_TIMING=1 to have it say how \
    long each part of each request took.

    """

let arguments = CommandLine.arguments.dropFirst()
if arguments.contains("--help") || arguments.contains("-h") {
    print(usage, terminator: "")
    exit(0)
}
guard arguments.allSatisfy({ $0 == "--serve" }) else {
    FileHandle.standardError.write(Data("pgmk takes no arguments but --serve.\n\n\(usage)".utf8))
    exit(64)
}

LoggingSystem.bootstrap { _ in LineLogHandler() }
let log = Logger(label: "pgmk")

/// One answer: the page map, or why there isn't one.
struct Reply: Encodable {
    var map: PageLayout?
    var error: String?
}

let renderer: Renderer
do {
    renderer = try Renderer()
} catch {
    log.error("\(error.localizedDescription)")
    exit(1)
}
defer { renderer.close() }

let timing = ProcessInfo.processInfo.environment["PGMK_TIMING"] == "1"
let decoder = JSONDecoder()
let encoder = JSONEncoder()
while let line = readLine(strippingNewline: true) {
    guard !line.allSatisfy(\.isWhitespace) else {
        continue
    }
    let started = ContinuousClock.now
    var reply = Reply()
    var decoded = started
    var drawn = started
    do {
        let request = try decoder.decode(RenderRequest.self, from: Data(line.utf8))
        decoded = .now
        reply.map = try renderer.render(request)
        drawn = .now
    } catch let error as DecodingError {
        reply.error = explain(error)
    } catch {
        reply.error = error.localizedDescription
    }
    // Encoding these plain values can't fail; if it ever did, the caller still gets an answer for its line.
    let data = (try? encoder.encode(reply)) ?? Data(#"{"error":"pgmk couldn't write its answer."}"#.utf8)
    FileHandle.standardOutput.write(data + Data("\n".utf8))
    if timing {
        let encoded = ContinuousClock.now
        func ms(_ from: ContinuousClock.Instant, _ to: ContinuousClock.Instant) -> String {
            String(format: "%.1f", (to - from) / .milliseconds(1))
        }
        log.info(
            "timing: read \(line.utf8.count) bytes in \(ms(started, decoded)) ms, laid out and drew in \(ms(decoded, drawn)) ms (layout \(String(format: "%.1f", renderer.lastTimes.layout / .milliseconds(1))), drawing \(String(format: "%.1f", renderer.lastTimes.draw / .milliseconds(1))), PNG \(String(format: "%.1f", renderer.lastTimes.write / .milliseconds(1)))), wrote \(data.count) bytes in \(ms(drawn, encoded)) ms"
        )
    }
}

/// Says what's wrong with a request line that didn't decode, in words rather than Codable's.
func explain(_ error: DecodingError) -> String {
    func field(_ path: [any CodingKey]) -> String {
        path.map(\.stringValue).joined(separator: ".")
    }
    switch error {
    case let .keyNotFound(key, _):
        return "The request has no \(key.stringValue)."
    case let .typeMismatch(_, context), let .valueNotFound(_, context):
        return "The request's \(field(context.codingPath)) isn't the right kind of value."
    case .dataCorrupted:
        return "The request isn't a JSON object on one line."
    @unknown default:
        return "The request isn't one pgmk understands."
    }
}
