import Foundation
import Logging

/// Writes each message on standard error as one line, `level: message`, with swift-log's level names, which is how
/// Nuvo reads what pgmk says. Nuvo adds the time and who said it, so the line carries neither. pgmk answers on
/// standard output, so nothing logged may go there.
public struct LineLogHandler: LogHandler {
    public var logLevel: Logger.Level = .info
    public var metadata: Logger.Metadata = [:]
    public var metadataProvider: Logger.MetadataProvider?

    public init() {}

    public subscript(metadataKey key: String) -> Logger.Metadata.Value? {
        get { metadata[key] }
        set { metadata[key] = newValue }
    }

    public func log(event: LogEvent) {
        FileHandle.standardError.write(Data((Self.line(event.level, "\(event.message)") + "\n").utf8))
    }

    /// The line for a message: its level, then the message with any line breaks made spaces, since Nuvo reads a
    /// line at a time.
    public static func line(_ level: Logger.Level, _ message: String) -> String {
        let flat = message.split(whereSeparator: \.isNewline).joined(separator: " ")
        return "\(level.rawValue): \(flat)"
    }
}
