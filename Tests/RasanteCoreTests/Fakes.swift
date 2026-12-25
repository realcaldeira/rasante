import Foundation
@testable import RasanteCore

struct StaleElement: Error {}

actor FakeHands: Hands {
  private struct Stale: Error {}

  private(set) var performed: [HandAction] = []
  private(set) var placed: [WindowPlacement] = []
  private var screens: [Snapshot]
  private var errors: [any Error]
  /// Como nas mãos de verdade: cada leitura da tela dá números novos aos itens, e os de antes deixam de valer.
  private let renumbers: Bool
  private var reads = 0

  init(_ screens: [Snapshot], errors: [any Error] = [], renumbers: Bool = false) {
    self.screens = screens
    self.errors = errors
    self.renumbers = renumbers
  }

  func frontmostAppID() -> String { screens[0].appID }
  func windowTitle() -> String { screens[0].windowTitle }

  func snapshot() -> Snapshot {
    guard renumbers else { return screens[0] }
    reads += 1
    let screen = screens[0]
    return Snapshot(appID: screen.appID, appName: screen.appName, windowTitle: screen.windowTitle, elements: screen.elements.map {
      ScreenElement(ref: $0.ref + reads * 100, role: $0.role, label: $0.label, value: $0.value, isEnabled: $0.isEnabled, isSecure: $0.isSecure)
    })
  }

  func perform(_ action: HandAction) throws {
    if !errors.isEmpty { throw errors.removeFirst() }
    if renumbers, case .press(let ref, _) = action, ref / 100 != reads { throw Stale() }
    performed.append(action)
    if case .openApp = action, screens.count > 1 { screens.removeFirst() }
  }

  func placeWindow(_ placement: WindowPlacement) throws {
    if !errors.isEmpty { throw errors.removeFirst() }
    placed.append(placement)
  }

  /// Você troca de app no meio de um pedido.
  func bringToFront(_ screen: Snapshot) { screens[0] = screen }
}

/// Entrega um plano por rodada; o último se repete.
final class FakeBrain: Brain, @unchecked Sendable {
  private let lock = NSLock()
  private var rounds: [[PlanLine]]
  private var received: [BrainRequest] = []
  private let betweenLines: @Sendable () async -> Void

  init(_ rounds: [[PlanLine]], betweenLines: @escaping @Sendable () async -> Void = {}) {
    self.rounds = rounds
    self.betweenLines = betweenLines
  }

  var requests: [BrainRequest] { lock.withLock { received } }

  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, Error> {
    let lines = lock.withLock {
      received.append(request)
      return rounds.count > 1 ? rounds.removeFirst() : rounds[0]
    }
    let pause = betweenLines
    return AsyncThrowingStream { stream in
      let work = Task {
        for line in lines {
          stream.yield(line)
          await pause()
        }
        stream.finish()
      }
      stream.onTermination = { _ in work.cancel() }
    }
  }
}

actor Gate {
  private var isOpen = false

  func open() { isOpen = true }

  func pass() async {
    while !isOpen {
      await Task.yield()
      try? await Task.sleep(for: .milliseconds(2))
    }
  }
}

func waitUntil(isolation: isolated (any Actor)? = #isolation, _ isReached: () async -> Bool) async {
  let deadline = Date.now.addingTimeInterval(20)
  while await !isReached(), Date.now < deadline { try? await Task.sleep(for: .milliseconds(2)) }
}
