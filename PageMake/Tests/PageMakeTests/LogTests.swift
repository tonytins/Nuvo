import Logging
import Raylib
import Testing
@testable import PageMake

@Suite("What pgmk says")
struct LogTests {
    @Test("A message is one line, its level first")
    func oneLine() {
        #expect(LineLogHandler.line(.error, "No display.") == "error: No display.")
        #expect(LineLogHandler.line(.warning, "two\nlines\r\nhere") == "warning: two lines here")
        #expect(LineLogHandler.line(.info, "") == "info: ")
    }

    @Test("raylib's levels become swift-log's", arguments: [
        (TraceLogLevel.trace, Logger.Level.trace),
        (.debug, .debug),
        (.info, .info),
        (.warning, .warning),
        (.error, .error),
        (.fatal, .critical),
    ])
    func levels(raylib: TraceLogLevel, expected: Logger.Level) {
        #expect(Renderer.logLevel(raylib) == expected)
    }
}
