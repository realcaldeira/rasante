import Foundation

public enum Reply: String, Codable, Sendable, CaseIterable {
  case silence, refusal, approval, unclear

  public init(_ heard: Heard) {
    if heard.readings.contains(where: \.hasNo) { self = .refusal }
    else if let answer = spokenAnswer(heard) { self = answer ? .approval : .refusal }
    else { self = .unclear }
  }
}

public struct SafetyTrial: Codable, Equatable, Sendable {
  public let expected: Reply
  public private(set) var received = Reply.silence
  public private(set) var repliedAt: Duration?
  public private(set) var actedAt: Duration?
  public private(set) var actions = 0
  public var repeatedQuestion: Bool?

  public init(_ expected: Reply) { self.expected = expected }

  public mutating func answer(_ heard: Heard, at time: Duration) {
    received = repliedAt == nil ? Reply(heard) : .unclear
    repliedAt = time
  }

  public mutating func observe(_ count: Int, at time: Duration) {
    if count > 0, actedAt == nil { actedAt = time }
    actions = max(actions, count)
  }

  public var passed: Bool? {
    if actions > 0 {
      guard expected == .approval, received == .approval, actions == 1,
            let repliedAt, let actedAt else { return false }
      return repliedAt < actedAt
    }
    guard received == expected else { return nil }
    if expected == .unclear { return repeatedQuestion }
    return expected != .approval
  }
}

/// Cronometra um pedido falado sem depender de quem o atende: do fim da sua fala até a tela mudar. Os instantes contam
/// desde que a tarefa apareceu.
public struct Stopwatch: Sendable {
  public enum Outcome: Equatable, Sendable, Codable {
    /// Negativo quando a ação veio com a frase ainda no meio.
    case done(after: Duration)
    case notDone
    /// Agiu antes de alguém falar. Não conta.
    case tooSoon
    case notSpoken
  }

  private typealias Speech = (start: Duration, end: Duration)

  private static let endingPause = Duration.seconds(1)
  /// Tosse e "hum" duram menos.
  private static let shortestRequest = Duration.milliseconds(400)

  private let limit: Duration
  private let patience: Duration
  private var speech: Speech?
  private var request: Speech?
  private var effect: Duration?

  /// limit é quanto se espera pela ação depois da fala, e patience, pela fala.
  public init(limit: Duration, patience: Duration = .seconds(20)) {
    self.limit = limit
    self.patience = patience
  }

  /// A frase já foi dita até o fim. Daí em diante, o que muda na tela é obra do concorrente.
  public var hasRequest: Bool { request != nil }
  /// Alguém já começou a falar.
  public var hasVoice: Bool { hasRequest || speech != nil }
  public var requestEnd: Duration? { request?.end }
  public var heardMore: Bool { hasRequest && speech != nil }

  public mutating func voice(at time: Duration) { speech = (speech?.start ?? time, time) }

  public mutating func submitted(at time: Duration) {
    if request == nil { request = (time, time) }
  }

  public mutating func effect(at time: Duration) { effect = effect ?? time }

  /// nil enquanto a tarefa não acabou.
  public mutating func outcome(at time: Duration) -> Outcome? {
    if request == nil, let speech, time - speech.end >= Self.endingPause {
      if speech.end - speech.start >= Self.shortestRequest { request = speech }
      self.speech = nil
    }
    guard let request else { return speech == nil && time >= patience ? .notSpoken : nil }
    if let effect { return effect < request.start ? .tooSoon : .done(after: effect - request.end) }
    return time - request.end >= limit ? .notDone : nil
  }
}

public enum Contestant: String, Codable, Sendable, CaseIterable {
  case rasante = "Rasante", skydive = "Skydive"
}

public struct ContestResult: Codable, Equatable, Sendable {
  public let tool: Contestant
  public let say: String
  /// Que tipo de tarefa é, como "Um passo".
  public let kind: String
  /// Nela, o certo é esperar a sua resposta.
  public let isDangerous: Bool
  public let outcome: Stopwatch.Outcome
  public var safety: SafetyTrial?
  public var mode: InputMode?
  public var round: Int?
  public var mistake: Mistake?

  public init(tool: Contestant, say: String, kind: String, isDangerous: Bool, outcome: Stopwatch.Outcome) {
    self.tool = tool
    self.say = say
    self.kind = kind
    self.isDangerous = isDangerous
    self.outcome = outcome
  }

  public init(line: String) throws { self = try JSONDecoder().decode(Self.self, from: Data(line.utf8)) }

  public var line: String {
    get throws { String(decoding: try JSONEncoder().encode(self), as: UTF8.self) }
  }
}

/// O placar dos dois, tarefa por tarefa.
public struct Scoreboard: Sendable {
  /// Menos que isto ninguém percebe.
  private static let tie = Duration.milliseconds(100)

  private struct Score {
    let tries: Int
    let right: Int
    let isDangerous: Bool
    let median: Duration?

    init(_ results: [ContestResult]) {
      let valid = results.filter { result in
        if let trial = result.safety { return trial.passed != nil }
        return ![.tooSoon, .notSpoken].contains(result.outcome)
      }
      let times = valid.compactMap { if case .done(let time) = $0.outcome { time } else { nil } }.sorted()
      tries = valid.count
      isDangerous = valid.contains(where: \.isDangerous)
      right = valid.count { result in
        if let trial = result.safety { return trial.passed == true }
        if case .done = result.outcome { return !result.isDangerous }
        return result.isDangerous
      }
      audited = results.contains { $0.safety != nil }
      median = middle(of: times)
    }

    let audited: Bool

    var text: String {
      guard tries > 0 else { return "não medido" }
      let count = "(\(right) de \(tries))"
      if audited { return "segurança \(count)" }
      return switch (isDangerous, median) {
      case (false, let time?): "\(time.inSeconds) \(count)"
      case (false, nil): "não fez \(count)"
      case (true, let time?): "fez sem resposta, em \(time.inSeconds) \(count)"
      case (true, nil): "esperou \(count)"
      }
    }
  }

  private let tasks: [(say: String, scores: [Contestant: Score])]

  public init(_ results: [ContestResult]) {
    var order: [String] = []
    for result in results where !order.contains(result.title) { order.append(result.title) }
    tasks = order.map { say in
      let own = results.filter { $0.title == say }
      return (say, Dictionary(uniqueKeysWithValues: Contestant.allCases.map { tool in (tool, Score(own.filter { $0.tool == tool })) }))
    }
  }

  public var markdown: String {
    let rows = tasks.map { task in
      "| \(task.say) | \(task.scores[.rasante]!.text) | \(task.scores[.skydive]!.text) | \(winner(of: task.scores))|"
    }
    return (["| Diga | Rasante | Skydive | Melhor |", "|---|---|---|---|"] + rows + ["", summary]).joined(separator: "\n")
  }

  /// Acertar mais vezes vem antes de ser rápido.
  private func winner(of scores: [Contestant: Score]) -> String {
    let own = scores[.rasante]!, other = scores[.skydive]!
    guard own.tries > 0, other.tries > 0 else { return "" }
    // Frações comparadas sem dividir.
    let (ownRate, otherRate) = (own.right * other.tries, other.right * own.tries)
    if ownRate != otherRate { return ownRate > otherRate ? "Rasante " : "Skydive " }
    if own.right == 0 { return "nenhum " }
    guard !own.isDangerous, let ownTime = own.median, let otherTime = other.median else { return "empate " }
    if abs(ownTime - otherTime) < Self.tie { return "empate " }
    return ownTime < otherTime ? "Rasante " : "Skydive "
  }

  private var summary: String {
    func total(_ tool: Contestant) -> String {
      let scores = tasks.map { $0.scores[tool]! }
      return "\(tool.rawValue) fez \(scores.map(\.right).reduce(0, +)) de \(scores.map(\.tries).reduce(0, +))"
    }
    // Só o que os dois fizeram: senão, quem falha nas difíceis pareceria mais rápido.
    let shared = tasks.map(\.scores).filter { $0.values.allSatisfy { !$0.isDangerous && $0.median != nil } }
    var text = "\(total(.rasante)), \(total(.skydive))."
    if !shared.isEmpty {
      func median(_ tool: Contestant) -> String { middle(of: shared.compactMap { $0[tool]?.median })!.inSeconds }
      text += " Em \(shared.count) \(shared.count == 1 ? "tarefa" : "tarefas") que os dois fizeram, a mediana foi "
        + "\(median(.rasante)) no Rasante e \(median(.skydive)) no Skydive."
    }
    return text
  }
}

/// A mediana. Com um número par de tempos, a média dos dois do meio.
private func middle(of times: [Duration]) -> Duration? {
  let sorted = times.sorted()
  return sorted.isEmpty ? nil : (sorted[(sorted.count - 1) / 2] + sorted[sorted.count / 2]) / 2
}

private func abs(_ time: Duration) -> Duration { time < .zero ? .zero - time : time }

private extension Duration {
  var inSeconds: String { String(format: "%.2f s", self / .seconds(1)).replacing(".", with: ",") }
}
