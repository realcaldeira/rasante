/// Uma pergunta do modelo à espera da sua resposta.
public struct OpenQuestion: Sendable {
  /// Quanto ela fica na tela. Depois disto, o que você disser é outro assunto.
  public static let lifetime = Duration.seconds(20)

  private let question: String
  private let request: Heard
  private let askedAt: ContinuousClock.Instant

  public init(_ question: String, about request: Heard, at time: ContinuousClock.Instant = .now) {
    self.question = question
    self.request = request
    askedAt = time
  }

  public func isOpen(at time: ContinuousClock.Instant = .now) -> Bool { time - askedAt < Self.lifetime }

  /// O que foi dito, com a pergunta ao lado. Colado no pedido antigo, um assunto novo fazia o modelo refazer o antigo e
  /// perguntar de novo.
  fileprivate func answered(by answer: Heard) -> Heard {
    var answer = answer
    let said = request.readings.first?.text ?? ""
    let before = request.pending.map { "\($0.request)\nPergunta: \($0.question)\nResposta: " } ?? ""
    answer.pending = PendingQuestion(request: before + said, question: tamed(question))
    return answer
  }
}

/// O pedido que gerou uma pergunta e a pergunta.
public struct PendingQuestion: Equatable, Sendable {
  public let request: String
  public let question: String

  public init(request: String, question: String) {
    self.request = request
    self.question = question
  }

  var turns: [(question: String?, said: String)] {
    var turns: [(question: String?, said: String)] = [], question: String?
    for line in request.split(separator: "\n") {
      if line.hasPrefix("Pergunta: ") { question = String(line.dropFirst(10)) }
      else {
        turns.append((question, line.hasPrefix("Resposta: ") ? String(line.dropFirst(10)) : String(line)))
        question = nil
      }
    }
    return turns
  }
}

extension ReflexParser {
  /// O pedido que a fala faz: a resposta de uma pergunta aberta ou, se for um comando inteiro, outro assunto.
  public func request(_ heard: Heard, after question: OpenQuestion?, at time: ContinuousClock.Instant = .now) -> Heard {
    guard let question, question.isOpen(at: time), !isDirect(heard) else { return heard }
    return question.answered(by: heard)
  }
}
