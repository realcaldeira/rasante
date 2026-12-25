import Foundation
import RasanteCore

struct MeasureLog {
  static let use = MeasureLog(name: "uso"), rehearsal = MeasureLog(name: "ensaio")

  private let name: String, folder: URL

  init(name: String, folder: URL = .libraryDirectory.appending(path: "Logs/Rasante")) { (self.name, self.folder) = (name, folder) }

  var file: URL {
    let month = Date.now.formatted(.iso8601.year().month())
    return folder.appending(path: "\(name)-\(month).jsonl")
  }

  func add(_ measure: Measure) {
    guard measure.outcome != "ignored", let line = try? measure.line else { return }
    try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    let descriptor = open(file.path, O_WRONLY | O_APPEND | O_CREAT, 0o600)
    guard descriptor >= 0 else { return }
    try? FileHandle(fileDescriptor: descriptor, closeOnDealloc: true).write(contentsOf: Data((line + "\n").utf8))
  }

  func since(_ date: Date) -> [Measure] { ((try? Self.read([file]).measures) ?? []).filter { $0.date >= date } }

  static func read(_ files: [URL]) throws -> (measures: [Measure], unreadable: Int) {
    let lines = try files.flatMap { try String(contentsOf: $0, encoding: .utf8).split(separator: "\n") }
    let measures = lines.compactMap { try? Measure(line: String($0)) }
    return (measures, lines.count - measures.count)
  }
}
