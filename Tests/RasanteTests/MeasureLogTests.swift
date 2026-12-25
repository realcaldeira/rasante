import Foundation
import RasanteCore
import Testing
@testable import Rasante

struct MeasureLogTests {
  private func measure(actions: Int = 0) -> Measure {
    let trace = Trace(mode: .text)
    trace.begin()
    for _ in 0..<actions { trace.acted() }
    return trace.finish(.done(""))
  }

  private func withLog(_ work: (MeasureLog) async throws -> Void) async throws {
    let folder = FileManager.default.temporaryDirectory.appending(path: "rasante-\(UUID().uuidString)")
    defer { try? FileManager.default.removeItem(at: folder) }
    try await work(MeasureLog(name: "teste", folder: folder))
  }

  @Test func manyWritingAtOnceLoseNothing() async throws {
    try await withLog { log in
      await withTaskGroup(of: Void.self) { group in
        for number in 0..<300 { group.addTask { log.add(self.measure(actions: number % 60)) } }
      }
      let read = try MeasureLog.read([log.file])
      #expect(read.measures.count == 300 && read.unreadable == 0)
    }
  }

  @Test func aCutLineDoesNotHideTheOthers() async throws {
    try await withLog { log in
      log.add(measure())
      let handle = try FileHandle(forWritingTo: log.file)
      try handle.seekToEnd()
      try handle.write(contentsOf: Data("{\"actions\":3,\"buil\n:0}\n".utf8))
      try handle.close()
      log.add(measure())
      let read = try MeasureLog.read([log.file])
      #expect(read.measures.count == 2 && read.unreadable == 2)
      #expect(log.since(.now - 60).count == 2)
    }
  }

  @Test func onlyYouCanReadIt() async throws {
    try await withLog { log in
      log.add(measure())
      let attributes = try FileManager.default.attributesOfItem(atPath: log.file.path)
      #expect(attributes[.posixPermissions] as? Int == 0o600)
    }
  }
}
