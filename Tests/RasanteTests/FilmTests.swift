import AppKit
import RasanteCore
import Testing
@testable import Rasante

extension ScreenTests {
  @MainActor struct FilmTests {
    init() { _ = NSApplication.shared }

    private func pictures(in folder: URL) throws -> [String] {
      try FileManager.default.subpathsOfDirectory(atPath: folder.path).filter { $0.hasSuffix(".png") }.sorted()
    }

    @Test func keepsOnlyThePicturesThatChanged() async throws {
      let folder = URL.temporaryDirectory.appending(path: "film-\(UUID().uuidString)"), office = Office()
      let film = Film(in: folder, every: .milliseconds(20)) { office.window.contentView }
      try await Task.sleep(for: .milliseconds(300))
      office.show(.messages)
      try await Task.sleep(for: .milliseconds(300))
      await film.stop()
      office.window.orderOut(nil)
      let names = try pictures(in: folder)
      #expect(names.count == 2, "\(names)")
      let last = try #require(names.last.flatMap { NSImage(contentsOf: folder.appending(path: $0))?.representations.first })
      #expect(last.pixelsWide == 1280)
      let time = try #require(names.last.flatMap { Int($0.dropLast(4)) })
      #expect(time >= 300 && time < 600, "\(time)")
    }

    @Test func theLastChangeIsNotLost() async throws {
      let folder = URL.temporaryDirectory.appending(path: "film-\(UUID().uuidString)"), office = Office()
      let film = Film(in: folder, every: .seconds(30)) { office.window.contentView }
      try await Task.sleep(for: .milliseconds(100))
      office.show(.messages)
      await film.stop()
      office.window.orderOut(nil)
      #expect(try pictures(in: folder).count == 2)
    }

    @Test func theComparisonFilmsEachTaskInItsOwnFolder() async throws {
      let folder = URL.temporaryDirectory.appending(path: "film-\(UUID().uuidString)"), judge = Judge(isHidden: true), office = Office()
      judge.settling = .milliseconds(100)
      judge.patience = .milliseconds(200)
      judge.longLimit = .seconds(2)
      judge.films = folder
      judge.take = "skydive-1-01"
      let person = Task {
        try await Task.sleep(for: .milliseconds(300))
        for _ in 0..<40 {
          judge.hear(-30, lasting: .milliseconds(20))
          try await Task.sleep(for: .milliseconds(20))
        }
        office.show(.messages)
        office.state.messages[0].isSent = true
      }
      _ = await judge.judge(try #require(OfficeTask.all.first), in: office, for: .skydive, run: RunInfo(round: 1, place: 1, isCold: true))
      try await person.value
      office.window.orderOut(nil)
      let names = try pictures(in: folder)
      #expect(names.count >= 2 && names.allSatisfy { $0.hasPrefix("skydive-1-01/") }, "\(names)")
    }
  }
}
