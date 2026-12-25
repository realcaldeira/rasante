import Foundation
import Network
import RasanteCore

final class LocalDoor: Sendable {
  private static let longestRequest = 16_384
  private static let queue = DispatchQueue(label: "local.rasante.door")

  private let listener: NWListener
  private let visits: AsyncStream<[String: String]>
  private let arrived: AsyncStream<[String: String]>.Continuation

  let address: URL

  private init(listener: NWListener, address: URL, visits: AsyncStream<[String: String]>, arrived: AsyncStream<[String: String]>.Continuation) {
    self.listener = listener
    self.address = address
    self.visits = visits
    self.arrived = arrived
  }

  static func open(path: String, state: String) async throws -> LocalDoor {
    let rules = NWParameters.tcp
    rules.requiredLocalEndpoint = .hostPort(host: .ipv4(.loopback), port: .any)
    rules.acceptLocalOnly = true
    let listener = try NWListener(using: rules)
    let (visits, arrived) = AsyncStream.makeStream(of: [String: String].self)
    listener.newConnectionHandler = { connection in
      connection.start(queue: queue)
      read(connection, Data()) { answer(connection, to: $0, path: path, state: state, arrived: arrived) }
    }
    let (states, changed) = AsyncStream.makeStream(of: NWListener.State.self)
    listener.stateUpdateHandler = { changed.yield($0) }
    listener.start(queue: queue)
    for await now in states {
      switch now {
      case .ready:
        guard let port = listener.port, let address = URL(string: "http://127.0.0.1:\(port.rawValue)\(path)") else { throw URLError(.cannotConnectToHost) }
        return LocalDoor(listener: listener, address: address, visits: visits, arrived: arrived)
      case .failed(let error): throw error
      default: continue
      }
    }
    listener.cancel()
    throw CancellationError()
  }

  func visit(within patience: Duration) async -> [String: String]? {
    let limit = Task { [arrived] in
      try await Task.sleep(for: patience)
      arrived.finish()
    }
    defer { limit.cancel() }
    for await visit in visits { return visit }
    return nil
  }

  func close() {
    arrived.finish()
    listener.cancel()
  }

  private static func read(_ connection: NWConnection, _ known: Data, then finish: @escaping @Sendable (String) -> Void) {
    connection.receive(minimumIncompleteLength: 1, maximumLength: longestRequest) { data, _, isOver, error in
      let known = known + (data ?? Data())
      if known.range(of: Data("\r\n\r\n".utf8)) != nil { return finish(String(decoding: known, as: UTF8.self)) }
      guard !isOver, error == nil, known.count < longestRequest else { return connection.cancel() }
      read(connection, known, then: finish)
    }
  }

  private static func answer(_ connection: NWConnection, to request: String, path: String, state: String, arrived: AsyncStream<[String: String]>.Continuation) {
    let words = request.prefix { $0 != "\r\n" }.split(separator: " ")
    let address = words.count > 1 && words[0] == "GET" ? URLComponents(string: String(words[1])) : nil
    let items = Dictionary((address?.queryItems ?? []).map { ($0.name, $0.value ?? "") }) { first, _ in first }
    let isExpected = address?.path == path && items["state"] == state
    let page = isExpected ? page(items["error"] == nil ? tr("Tudo certo por aqui", "You're all set") : tr("O login não foi feito", "You're not signed in"), tr("Pode fechar esta aba e voltar ao Rasante.", "You can close this tab and go back to Rasante.")) : ""
    let head = "HTTP/1.1 \(isExpected ? "200 OK" : "404 Not Found")\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: \(page.utf8.count)\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n"
    connection.send(content: Data((head + page).utf8), completion: .contentProcessed { _ in
      connection.cancel()
      if isExpected { arrived.yield(items) }
    })
  }

  private static func page(_ title: String, _ text: String) -> String {
    """
    <!doctype html><html lang="\(Language.current.rawValue)"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Rasante</title>
    <style>:root{color-scheme:light dark}body{font:17px/1.5 system-ui,sans-serif;display:grid;place-content:center;min-height:100vh;margin:0;padding:24px;text-align:center}h1{font-size:28px;margin:0 0 8px}p{margin:0;opacity:.75}</style>
    <h1>\(title)</h1><p>\(text)</p></html>
    """
  }
}
