import CoreGraphics
import Foundation
import os
import Synchronization

/// O que as mãos fazem de fato no Mac.
public enum HandAction: Equatable, Sendable {
  case openApp(String)
  case press(Int, MouseClick = .single)
  /// Marca o item na tela, sem tocar nele.
  case point(Int, Mark = Mark())
  case fill(ref: Int, text: String)
  case type(String)
  case key(String)
  case scroll(ScrollDirection)
  /// Clica num ponto da tela, com o mouse.
  case clickAt(CGPoint, MouseClick)
  case drag(from: CGPoint, to: CGPoint)
  /// Contorna uma área da tela, sem tocar nela.
  case mark(CGRect, Mark = Mark())
  case draw(Sketch)
  /// Tira da tela o que foi desenhado. Lança se não havia nada.
  case clear
  case flag(Int)
  case unflag
}

/// O foco está num campo de senha, e as mãos se recusam a digitar nele.
public struct SecureFieldRefused: Error {
  public init() {}
}

/// O passo foi feito, mas nada mudou à vista. Quem não teve como conferir não lança isto.
public struct UnconfirmedEffect: Error {
  public init() {}
}

public struct UnexpectedValue: Error, Equatable {
  public let found: String

  public init(found: String) { self.found = found }
}

public struct ElementGone: LocalizedError {
  public init() {}

  public var errorDescription: String? { tr("O elemento saiu da tela.", "That item left the screen.") }
}

private struct ScreenMoved: Error {}

struct PausedTooLong: LocalizedError {
  var errorDescription: String? { tr("A pausa ficou longa demais, e eu parei o pedido.", "The pause was too long, so I stopped the request.") }
}

public protocol Hands: Sendable {
  func frontmostAppID() async -> String
  /// O título da janela em uso agora. Vazio se não der para saber.
  func windowTitle() async -> String
  func snapshot() async throws -> Snapshot
  func peek() async -> Snapshot?
  func perform(_ action: HandAction) async throws
  /// Se você deixou ver a tela, nos ajustes.
  func canSee() async -> Bool
  /// Você acabou de deixar ver a tela, de agora em diante.
  func allowSight() async
  /// Uma foto de cada tela, a da janela em uso primeiro. Lança SightRefused quando não dá.
  func look() async throws -> [ScreenPhoto]
  /// Uma foto bem nítida de um pedaço da tela.
  func look(at area: CGRect) async throws -> ScreenPhoto
  /// O que está em volta do mouse, com um anel onde ele está: só pelo número do ponto, o modelo erra o lugar.
  func look(around mouse: CGPoint) async throws -> ScreenPhoto
  /// Onde o mouse está. nil se não der para saber.
  func pointer() async -> Pointer?
  /// O que o Rasante desenhou e ainda está na tela.
  func drawings() async -> [Sketch]
  /// O nome do botão que está neste ponto. Vazio se não der para saber.
  func name(at point: CGPoint) async -> String
  func inspect(_ spot: Spot) async throws -> (Spot, ScreenPhoto?)
  func painted(_ refs: [Int]) async throws -> [PaintedItem]
  func shapes(_ name: ShapeName) async throws -> [CGRect]
  func placeWindow(_ placement: WindowPlacement) async throws
  func chase(_ chase: Chase, signal: @escaping @Sendable () -> ChaseSignal, mayClick: @escaping @Sendable (String) -> Bool) async throws -> Int?
}

extension Hands {
  public func windowTitle() async -> String { "" }
  public func peek() async -> Snapshot? { nil }
  public func canSee() async -> Bool { false }
  public func allowSight() async {}
  public func look() async throws -> [ScreenPhoto] { throw SightRefused.failed }
  public func look(at area: CGRect) async throws -> ScreenPhoto { throw SightRefused.failed }
  public func look(around mouse: CGPoint) async throws -> ScreenPhoto { throw SightRefused.failed }
  public func pointer() async -> Pointer? { nil }
  public func drawings() async -> [Sketch] { [] }
  public func name(at point: CGPoint) async -> String { "" }
  public func inspect(_ spot: Spot) async throws -> (Spot, ScreenPhoto?) { (spot, nil) }
  public func painted(_ refs: [Int]) async throws -> [PaintedItem] { [] }
  public func shapes(_ name: ShapeName) async throws -> [CGRect] { [] }
  public func placeWindow(_ placement: WindowPlacement) async throws { throw UnconfirmedEffect() }
  public func chase(_ chase: Chase, signal: @escaping @Sendable () -> ChaseSignal, mayClick: @escaping @Sendable (String) -> Bool) async throws -> Int? { nil }
}

public struct BrainRequest: Equatable, Sendable {
  public let utterance: String
  /// Como o outro reconhecedor entendeu a mesma fala, quando os dois discordam.
  public let otherReading: String?
  public let snapshot: Snapshot
  /// O que já foi feito neste pedido, em ordem.
  public let history: [String]
  public let left: String?
  public let otherLeft: String?
  /// Quantas vezes a tela não era a que o plano supunha.
  public let failures: Int
  /// Por quantas telas este pedido já passou, mexendo em cada uma.
  public let screens: Int
  public internal(set) var isInDoubt: Bool
  public let hasPageToFinish: Bool
  /// O que ele acabou de dizer que terminou, para conferir antes de você ouvir.
  public let claim: String?
  /// O que foi dito depois, com o pedido já em andamento.
  public let later: [String]
  /// Os últimos pedidos e como terminaram.
  public let recent: [String]
  /// O que tinha sido perguntado antes disto.
  public let pending: PendingQuestion?
  /// O que foi lido nas telas anteriores deste pedido e já não está à vista.
  public let earlier: [String]
  /// Uma foto de cada tela. Quase sempre vazio: só vai quando o pedido precisa.
  public internal(set) var photos: [ScreenPhoto]
  /// O que se passou na tela um pouco antes delas, da mais antiga à mais nova.
  public internal(set) var frames: [Frame]
  /// Onde o mouse está, quando se falou em "isso" ou "aqui".
  public let pointer: Pointer?
  /// O que já está desenhado por cima da tela.
  public let drawn: [Sketch]
  /// O que está sendo vigiado. Nesse caso, só se quer saber se já aconteceu.
  public let watching: Watch?

  public init(utterance: String, otherReading: String? = nil, snapshot: Snapshot, history: [String], left: String? = nil, otherLeft: String? = nil, failures: Int = 0, screens: Int = 0, isInDoubt: Bool = false, hasPageToFinish: Bool = false, claim: String? = nil,
              later: [String] = [], recent: [String] = [], pending: PendingQuestion? = nil, earlier: [String] = [], photos: [ScreenPhoto] = [],
              frames: [Frame] = [], pointer: Pointer? = nil, drawn: [Sketch] = [], watching: Watch? = nil) {
    self.utterance = utterance.withLostComma(on: snapshot)
    self.otherReading = otherReading?.withLostComma(on: snapshot)
    self.snapshot = snapshot
    self.history = history
    self.left = left?.withLostComma(on: snapshot)
    self.otherLeft = otherLeft?.withLostComma(on: snapshot)
    self.failures = failures
    self.screens = screens
    self.isInDoubt = isInDoubt
    self.hasPageToFinish = hasPageToFinish
    self.claim = claim
    self.later = later.map { $0.withLostComma(on: snapshot) }
    self.recent = recent
    self.pending = pending
    self.earlier = earlier
    self.photos = photos
    self.frames = frames
    self.pointer = pointer
    self.drawn = drawn
    self.watching = watching
  }
}

public protocol Brain: Sendable {
  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, Error>
}

public protocol Companion: Sendable {
  func confirm(_ question: String) async -> Bool
  /// O que está acontecendo agora, para a tela não ficar muda num pedido longo.
  func tell(_ progress: String) async
  /// Uma foto da tela vai para o modelo agora.
  func saw() async
  /// Numa aula, o próximo passo é da pessoa.
  func yourTurn() async
  func stopWatching() async
  func paused() async
}

extension Companion {
  public func tell(_ progress: String) async {}
  public func saw() async {}
  public func yourTurn() async {}
  public func stopWatching() async {}
  public func paused() async {}
}

/// O que você vai dizendo com um pedido em andamento. O plano para no passo em que está e é refeito com isto.
public final class FollowUps: Sendable {
  private let waiting = Mutex([Heard]())
  private let holding = Mutex((isPaused: false, hasPaused: false, isNew: false))

  public init() {}

  public var isPaused: Bool { holding.withLock(\.isPaused) }
  var hasPaused: Bool { holding.withLock(\.hasPaused) }
  public func pause() { holding.withLock { $0 = (true, true, true) } }
  func hold() { holding.withLock { $0.isPaused = true } }
  public func resume() { holding.withLock { $0.isPaused = false } }

  @discardableResult func takePause() -> Bool {
    holding.withLock { holding in
      defer { holding.isNew = false }
      return holding.isNew
    }
  }

  public var isEmpty: Bool { waiting.withLock(\.isEmpty) }
  var isQuiet: Bool { isEmpty && !isPaused }
  public func add(_ heard: Heard) { waiting.withLock { $0.append(heard) } }

  func take() -> [Heard] {
    waiting.withLock { waiting in
      defer { waiting = [] }
      return waiting
    }
  }
}

public enum Outcome: Equatable, Sendable {
  case done(String)
  case asked(String)
  case declined
  case ignored
  case blocked
  case cancelled
  case failed(String)
  /// Fica de olho na tela, e o pedido acaba aqui.
  case watching(Watch)

  /// O tipo do resultado, sem o texto: pode ir para o registro do sistema.
  public var kind: String { String(describing: self).prefix { $0 != "(" }.description }
}

/// Como terminou uma vigia.
public enum WatchEnding: Equatable, Sendable {
  case happened(String), failed(String), expired, stopped
}

public struct Engine: Sendable {
  /// Uma tarefa longa passa por muitas telas. O que a encerra antes são as tentativas que não dão certo.
  public static let maxRounds = 40
  static let maxFailures = 10
  static let mostDrops = 2
  private static let mostMoves = 2
  private static let watchPause = Duration.milliseconds(120)
  private static let lookInterval = Duration.milliseconds(36)
  private static let shortestRest = Duration.milliseconds(6)
  /// Olhar sem fazer nada custa uns dois segundos. Na segunda vez seguida entra o modelo mais forte, e nesta ele pergunta.
  static let maxIdleLooks = 4
  /// Cliques seguidos numa resposta só, antes de perguntar se é isso mesmo.
  static let manyClicks = 20
  /// Quantas vezes ele confere uma tarefa longa antes de dizer que terminou.
  static let mostChecks = 2
  private static let idleLook = "falhou: olhar de novo sem fazer nada. Role a tela, use um atalho ou pergunte."
  private static let idleSight = "falhou: pedir a foto. As fotos de agora já estão aqui: aponte nelas com at"
  private static var sightQuestion: String { tr("Para isso eu preciso ver a tela. Posso? Uma foto dela vai para a IA só em pedidos assim.", "I need to see the screen for that. May I? A picture of it goes to the AI only for requests like this one.") }
  /// Sem "falhou": salvar ou tocar um vídeo também pode não mudar nada do que se lê na tela.
  private static let noChange = "a tela não mudou depois disso. Se era para abrir ou trocar algo, tente outro caminho, sem repetir. Se foi um botão como Salvar, nada mostra que gravou: confira abrindo o item de novo, se isso for um ou dois cliques, e salve outra vez só se não gravou. Se não der para conferir assim, termine com done, sem perguntar"
  /// Cliques pela foto sem efeito nenhum, antes de contar a você.
  private static let mostMisses = 2
  /// O fim da linha do histórico de um passo feito sem nada mudar na tela.
  private static let unseen = ": nada mudou na tela. Se o lugar certo é outro, clique nele. Se era esse mesmo e não falta nada do pedido, termine com done e diga que não viu mudança, sem repetir"
  /// Quantas vezes ele pode olhar mais de perto ou filmar num pedido só.
  private static let mostPeeks = 4
  private static let mostCloseLooks = 3
  private static let filmed = "já filmei: as fotos seguidas estão aqui, da mais antiga para a de agora. Compare o lugar das coisas nelas e responda com done, sem filmar de novo"
  /// Quanto esperar a pessoa fazer um passo da aula.
  private static let longestTurn = Duration.seconds(180)
  /// Depois disto, ninguém mais lembra do que pediu para vigiar.
  private static let longestWatch = Duration.seconds(2 * 60 * 60)
  private static let mostStumbles = 5
  static let sameFailures = 3
  private static let longestPause = Duration.seconds(600)
  private static let longestSeek = Duration.seconds(20)
  private static let log = Logger(subsystem: "local.rasante", category: "plano")

  let parser: ReflexParser
  let hands: any Hands
  let brain: any Brain
  let companion: any Companion
  let policy = SafetyPolicy()
  /// Quanto esperar um app reagir a um passo.
  let patience: Duration
  /// Se a frase ainda está sendo dita.
  private var isEarly = false

  public init(parser: ReflexParser, hands: any Hands, brain: any Brain, companion: any Companion, patience: Duration = .milliseconds(600)) {
    self.parser = parser
    self.hands = hands as? MeasuredHands ?? MeasuredHands(hands)
    self.brain = brain as? MeasuredBrain ?? MeasuredBrain(brain)
    self.companion = companion
    self.patience = patience
  }

  /// O primeiro pedido ao modelo, feito antes de se saber se a frase acabou. Nenhum passo dele roda antes do `run`,
  /// e soltar este objeto desfaz o pedido.
  public final class EarlyRequest: Sendable {
    fileprivate let heard: Heard
    fileprivate let plan: Task<Plan?, any Error>

    fileprivate init(_ heard: Heard, plan: Task<Plan?, any Error>) {
      self.heard = heard
      self.plan = plan
    }

    deinit { plan.cancel() }
  }

  /// Os pedidos de uma frase comprida que já fecharam, feitos enquanto o resto dela ainda está sendo dito: um por vez, na
  /// ordem, e parando no primeiro que não der ou que precise de uma pergunta.
  public final class HeadStart: Sendable {
    /// O que já foi entregue para fazer.
    fileprivate let handed: [Heard]
    fileprivate let typed: String
    fileprivate let work: Task<Progress, Never>

    fileprivate init(handed: [Heard], typed: String, work: Task<Progress, Never>) {
      self.handed = handed
      self.typed = typed
      self.work = work
    }

    public func cancel() { work.cancel() }

    /// Espera o que foi entregue terminar.
    @discardableResult public func finished() async -> Progress {
      await withTaskCancellationHandler { await work.value } onCancel: { work.cancel() }
    }
  }

  public struct Progress: Sendable {
    fileprivate(set) var done: [Heard] = []
    /// O que já foi digitado do ditado que ainda está sendo dito.
    fileprivate(set) var typed = ""
    fileprivate(set) var history: [String] = []
    fileprivate(set) var before: Snapshot? { didSet { hasSettled = false } }
    fileprivate(set) var isHeld = false
    fileprivate var seen: [Snapshot] = []
    fileprivate var screens = 0
    fileprivate var uncertain = false
    fileprivate var home: Snapshot?
    fileprivate var isAway = false
    fileprivate var openEnd = OpenEnd()
    fileprivate var hasSettled = false

    fileprivate var passed: [Snapshot] { [home, before].compactMap(\.self) + seen }

    fileprivate mutating func leave(_ screen: Snapshot?) {
      if !isAway { home = home ?? screen }
      isAway = true
      before = screen ?? before
    }
  }

  /// Entrega o que fechou desde previous. Devolve o próprio previous se não houver nada novo, e nil se nada começou ainda.
  /// hasPaused: a pessoa parou um instante, e o ditado até aqui já pode ser digitado. early: o plano pedido nessa pausa.
  public func headStart(on heard: Heard, continuing previous: HeadStart? = nil, early: EarlyRequest? = nil,
                        hasPaused: Bool = false, recent: [String] = []) -> HeadStart? {
    guard isSettled(heard) else { return previous }
    var current = previous
    guard var rest = parser.rest(of: heard, after: previous?.handed ?? []) else { return previous }
    if previous?.typed.isEmpty ?? true {
      while let piece = parser.firstClosedPiece(of: rest), let next = parser.rest(of: rest, after: [piece]) {
        let plan = early.flatMap { $0.heard.sharesReading(with: piece) ? $0 : nil }
        current = hand(piece, after: current) { try await perform(piece, after: $0, early: plan, recent: recent) }
        rest = next
      }
    }
    if hasPaused, let text = parser.textToType(in: rest, after: current?.typed ?? "", hasEnded: false)?.text, !text.isEmpty {
      let typed = (current?.typed ?? "") + text, said = rest
      current = hand(nil, typed: typed, after: current) { await endsInAField(said, after: $0) ? nil : try await type(text, after: $0) }
    }
    return current
  }

  /// Um "não" muda o que veio antes dele, então só a frase inteira decide.
  private func isSettled(_ heard: Heard) -> Bool { !heard.readings.contains(where: \.hasNo) && !heard.forbidsSomething && !heard.readings.contains { waitsForSomething(words($0.text)) } }

  private static let reordering = Worded(["antes", "primeiro"], english: ["before", "first"])

  private func localStart(on heard: Heard, followUps: FollowUps) -> HeadStart? {
    guard heard.pending == nil, parser.chase(in: heard) == nil, isSettled(heard), !heard.readings.contains(where: { !Self.reordering.isDisjoint(with: words($0.text)) }) else { return nil }
    var current: HeadStart?, rest = heard
    while let piece = parser.firstClosedPiece(of: rest), let next = parser.rest(of: rest, after: [piece]), !next.readings.isEmpty {
      current = hand(piece, after: current) { progress in
        try await waitOut(followUps)
        guard followUps.isEmpty, case .step(let step, let screen) = try await reading(of: piece, after: progress), followUps.isQuiet else { return nil }
        return try await take(step, of: piece, on: screen, after: progress)
      }
      rest = next
    }
    return current
  }

  private func hand(_ piece: Heard?, typed: String = "", after previous: HeadStart?, _ perform: @escaping @Sendable (Progress) async throws -> Progress?) -> HeadStart {
    HeadStart(handed: (previous?.handed ?? []) + (piece.map { [$0] } ?? []), typed: typed, work: Task {
      var progress = await previous?.finished() ?? Progress()
      if progress.isHeld || Task.isCancelled { return progress }
      do {
        if let next = try await perform(progress) { return next }
      } catch is UnconfirmedEffect {
        progress.uncertain = true
      } catch {}
      progress.isHeld = true
      return progress
    })
  }

  /// Ninguém responde a uma pergunta no meio da própria frase: o que precisar de uma espera a frase inteira.
  private struct Quiet: Companion {
    let companion: any Companion
    func confirm(_ question: String) async -> Bool { false }
    func tell(_ progress: String) async { await companion.tell(progress) }
    func saw() async { await companion.saw() }
    func stopWatching() async { await companion.stopWatching() }
    func paused() async { await companion.paused() }
  }

  private var quiet: Engine {
    var engine = Engine(parser: parser, hands: hands, brain: brain, companion: Quiet(companion: companion), patience: patience)
    engine.isEarly = true
    return engine
  }

  private func perform(_ piece: Heard, after progress: Progress, early: EarlyRequest?, recent: [String]) async throws -> Progress? {
    return switch try await reading(of: piece, after: progress, early: early) {
    case .step(let step, let screen): try await take(step, of: piece, on: screen, after: progress)
    case .unclear: nil
    case .forTheModel: try await ask(piece, after: progress, early: early, recent: recent)
    }
  }

  private enum PieceReading { case step(Step, Snapshot?), unclear, forTheModel }

  private func reading(of piece: Heard, after progress: Progress, early: EarlyRequest? = nil) async throws -> PieceReading {
    let steps = parser.commands(in: piece), namings = parser.namings(in: piece), isPlain = steps.first?.needsScreen == false
    if namings.isEmpty, isPlain, let step = steps.first {
      if case .type = step, await endsInAField(piece, after: progress) { return .forTheModel }
      return .step(step, nil)
    }
    if namings.isEmpty, steps.isEmpty { return .forTheModel }
    let screen = try await screen(after: progress, early: early), labels = screen.elements.filter { $0.isEnabled && $0.role != "text" }.map(\.label)
    // "Salvar" pode ser o começo de "Salvar e fechar".
    if let step = steps.first(where: { parser.isComplete($0, among: labels) }) { return .step(step, screen) }
    if let item = screen.item(for: namings), parser.isComplete(.click(item.label), among: labels) { return .step(.clickRef(item.ref), screen) }
    if parser.goesBack(piece), let step = wayBack(from: screen) { return .step(step, screen) }
    if steps == [Self.save], let button = screen.saveButton { return .step(.clickRef(button.ref), screen) }
    if steps == [Self.save], screen.saveButtons.count > 1 { return .forTheModel }
    if isPlain, let step = steps.first { return .step(step, steps == [Self.save] ? screen : nil) }
    if let step = await byColor(steps, of: piece, on: screen) { return .step(step, screen) }
    return parser.needsModel(piece, labels: labels.isEmpty ? [""] : labels) ? .forTheModel : .unclear
  }

  private func take(_ step: Step, of piece: Heard, on screen: Snapshot?, after progress: Progress) async throws -> Progress? {
    var progress = progress
    if step.mayMove(screen) { progress.leave(screen) }
    switch try await quiet.attempt(step, on: screen) {
    case .performed:
      progress.history.append(describe(step, on: screen))
      progress.isHeld = try await isRefused(step, on: screen, progress: &progress)
    case .unseen:
      progress.history.append(try await unseen(describe(step, on: screen)))
      progress.isHeld = true
    case .different(let found):
      progress.history.append(Self.kept(found, by: describe(step, on: screen)))
      progress.isHeld = true
    case .stale, .ended: return nil
    }
    progress.done.append(piece)
    return progress
  }

  /// Uma resposta só do modelo. Se ele quiser olhar de novo ou perguntar, o resto fica para a frase inteira.
  private func ask(_ piece: Heard, after progress: Progress, early: EarlyRequest?, recent: [String]) async throws -> Progress? {
    var progress = progress
    guard piece.readings.contains(where: { $0.length > 2 }), !piece.readings.contains(where: { BrainRequest.speaksOfShowing($0.text) }) else { return nil }
    var talk = talk(after: progress, of: piece, left: progress.history.isEmpty ? nil : piece)
    let asked = if let early { try await early.plan.value } else { try await quiet.ask(piece, recent: recent, talk: talk, after: progress.before) }
    guard let plan = asked else { return nil }
    talk.seen.append(plan.snapshot)
    var isDone = false
    do {
      if case .done? = try await quiet.carryOut(plan, talk: &talk, followUps: FollowUps()) { isDone = true }
    } catch let error where error is UnconfirmedEffect || Task.isCancelled { throw error } catch {}
    (progress.history, progress.seen, progress.screens, progress.home, progress.openEnd) = (talk.history, talk.seen, talk.screens, talk.home, talk.openEnd)
    progress.before = talk.isSettled ? nil : talk.before ?? talk.seen.last
    if isDone { progress.done.append(piece) } else { progress.isHeld = true }
    return progress
  }

  private func isRefused(_ step: Step, on screen: Snapshot?, progress: inout Progress) async throws -> Bool {
    progress.openEnd.hear(step, on: screen, line: progress.history.count - 1)
    progress.hasSettled = false
    guard let before = progress.openEnd.unanswered else { return false }
    let now = try await Trace.timing(.settle) { try await settledScreen(after: before, patience: patience / 3) }
    progress.hasSettled = true
    return progress.openEnd.hearsRefusal(on: now, after: progress.passed, in: &progress.history)
  }

  private func type(_ text: String, after progress: Progress) async throws -> Progress? {
    var progress = progress
    let step = Step.type(text)
    let attempt = try await quiet.attempt(step, on: nil)
    let typed = describe(.type(progress.typed + text), on: nil), line: String
    switch attempt {
    case .performed: line = typed
    case .unseen: (line, progress.isHeld) = (try await unseen(typed), true)
    case .different(let found): (line, progress.isHeld) = (Self.kept(found, by: typed), true)
    case .stale, .ended: return nil
    }
    progress.typed += text
    progress.history = progress.history.filter { !$0.hasPrefix("digitar ") } + [line]
    return progress
  }

  private func endsInAField(_ heard: Heard, after progress: Progress) async -> Bool {
    let places = parser.places(in: heard)
    guard !places.isEmpty, let screen = try? await screen(after: progress) else { return false }
    let fields = screen.elements.filter { $0.role == "field" && $0.isEnabled }.map { Numerals.wordsWithDigits($0.label) }
    return places.contains { place in fields.contains { parser.isNamed($0, by: place) } }
  }

  /// Depois de um passo, o app leva um instante para reagir. Se um pedido adiantado já olhou a tela, vale essa leitura: outra
  /// daria números novos aos itens, e o plano dele citaria os antigos.
  private func screen(after progress: Progress, early: EarlyRequest? = nil) async throws -> Snapshot {
    if let plan = try await early?.plan.value { return plan.snapshot }
    return try await progress.history.isEmpty || progress.hasSettled ? hands.snapshot() : Trace.timing(.settle) { try await settledScreen(after: progress.before, patience: patience / 3) }
  }

  /// nil quando o que falta da frase não precisa do modelo.
  public func anticipate(_ heard: Heard, after headStart: HeadStart? = nil, recent: [String] = [], labels: [String] = []) -> EarlyRequest? {
    if CounterAdjustment(heard) != nil { return nil }
    if let rest = parser.rest(of: heard, after: headStart?.handed ?? []), parser.chase(in: rest) != nil || !parser.needsModel(rest, labels: labels) || rest.readings.contains(where: { parser.isOnlyAPlace($0.text) }) { return nil }
    return EarlyRequest(heard, plan: Task {
      // Se este plano for dispensado, o que já está sendo feito continua: por isso não é finished().
      let progress = await headStart?.work.value ?? Progress()
      try Task.checkCancellation()
      return try await ask(heard, recent: recent, talk: talk(after: progress, of: heard, left: left(of: heard, after: progress)), after: progress.before)
    })
  }

  private func talk(after progress: Progress, of heard: Heard, left: Heard?) -> Talk {
    Talk(history: progress.history, left: left, start: progress.home, isAway: progress.isAway, last: progress.before, seen: progress.seen, sees: Self.isUnseen(progress.history), screens: progress.screens,
         restrictions: Restrictions(heard), openEnd: progress.openEnd)
  }

  private func left(of heard: Heard, after progress: Progress) -> Heard? {
    progress.done.isEmpty || isUnsure(progress) ? nil : parser.rest(of: heard.correction.map { Heard($0.first) } ?? heard, after: progress.done)
  }

  /// early só é usado se a frase terminou igual ao que foi pedido antes.
  public func run(_ heard: Heard, after headStart: HeadStart? = nil, early: EarlyRequest? = nil,
                  recent: [String] = [], followUps: FollowUps = FollowUps()) async -> Outcome {
    do {
      let begun = headStart ?? (early == nil ? localStart(on: heard, followUps: followUps) : nil)
      var progress = await begun?.finished() ?? Progress(), seen: Snapshot?
      let started = progress.history.count
      try Task.checkCancellation()
      if progress.uncertain { throw UnconfirmedEffect() }
      if progress.history.isEmpty || !progress.done.isEmpty, progress.typed.isEmpty, !isUnsure(progress), let chase = parser.rest(of: heard, after: progress.done).flatMap(parser.chase(in:)) {
        if !progress.done.isEmpty { _ = try await screen(after: progress) }
        if let outcome = try await pursue(chase, history: &progress.history, followUps: followUps) { return outcome }
      }
      if followUps.isEmpty, !isUnsure(progress) {
        try await waitOut(followUps)
        if progress.history.isEmpty, let adjustment = CounterAdjustment(heard),
           let result = try await adjust(adjustment, followUps: followUps) { return result }
        let (steps, screen) = try await whatIsLeft(of: heard, after: progress, early: followUps.hasPaused ? nil : early)
        if let outcome = try await runDirectly(steps, of: heard, on: screen, early: early, progress: &progress, followUps: followUps) { return outcome }
        seen = screen
      }
      let isUntouched = progress.history.count == started && !isUnsure(progress)
      return try await runWithModel(heard, after: progress, on: isUntouched ? seen : nil, early: isUntouched ? early : nil, recent: recent, followUps: followUps)
    } catch is UnconfirmedEffect {
      return .failed(tr("Não consegui confirmar o resultado. Confira a tela antes de repetir.", "I couldn't confirm the result. Check the screen before trying again."))
    } catch {
      return Task.isCancelled ? .cancelled : .failed(error.localizedDescription)
    }
  }

  /// O passo que não mudou nada à vista, como o modelo vai ler. Sem poder olhar a tela, quem confere é a pessoa.
  private func unseen(_ description: String) async throws -> String {
    guard await hands.canSee() else { throw UnconfirmedEffect() }
    return description + Self.unseen
  }

  private func adjust(_ adjustment: CounterAdjustment, followUps: FollowUps) async throws -> Outcome? {
    var screen = try await hands.snapshot()
    guard var current = adjustment.read(screen) else { return nil }
    let distance = (adjustment.target - current.value) * adjustment.direction
    guard (0...10).contains(distance) else { return nil }
    let app = FrontApp(id: screen.appID, name: screen.appName)
    for _ in 0..<distance {
      guard followUps.isQuiet else { return .cancelled }
      guard current.button.isEnabled else { throw UnconfirmedEffect() }
      switch try await attempt(.clickRef(current.button.ref), on: screen, in: app, isRetry: true) {
      case .ended(let outcome): return outcome
      case .stale, .different: throw UnconfirmedEffect()
      case .performed, .unseen: break
      }
      let next = try await settledScreen(after: screen)
      guard next.appID == app.id, next.windowTitle == screen.windowTitle, let updated = adjustment.read(next),
            updated.value == current.value + adjustment.direction else { throw UnconfirmedEffect() }
      (screen, current) = (next, updated)
    }
    return .done("")
  }

  private static func isUnseen(_ history: [String]) -> Bool { history.last?.hasSuffix(unseen) ?? false }

  private func hasReasonToDoubt(_ talk: Talk) -> Bool { talk.isInDoubt || talk.openEnd.wasRefused || talk.claim != nil || talk.failures > 0 || isUnsure(talk.history) }

  private func isUnsure(_ progress: Progress) -> Bool { progress.openEnd.wasRefused || isUnsure(progress.history) }

  private func isUnsure(_ history: [String]) -> Bool { Self.isUnseen(history) || history.last?.hasSuffix(Self.mayBeWrong) ?? false }

  /// Os passos que faltam. nil quando só o modelo resolve. Onde a mesma fala pode ser duas coisas, vale a que der na tela.
  private func whatIsLeft(of heard: Heard, after progress: Progress, early: EarlyRequest?) async throws -> (steps: [[Step]]?, screen: Snapshot?) {
    guard let rest = parser.rest(of: heard, after: progress.done) else { return (nil, nil) }
    if !progress.typed.isEmpty {
      guard let said = parser.textToType(in: rest, after: progress.typed) else { return (nil, nil) }
      let text = said.text.withoutLastPoint
      return ((text.isEmpty ? [] : [[.type(text)]]) + (said.key.map { [[$0]] } ?? []), nil)
    }
    if rest.readings.isEmpty, !progress.done.isEmpty { return ([], nil) }
    let sequence = parser.sequence(in: rest)
    if !sequence.isEmpty { return (sequence.map { [$0] }, nil) }
    let commands = parser.commands(in: rest), namings = parser.namings(in: rest)
    if namings.isEmpty { return (commands.isEmpty ? nil : [commands], nil) }
    let screen = try await screen(after: progress, early: early)
    if commands == [Self.save], screen.saveButtons.count > 1 { return (nil, screen) }
    let button = commands == [Self.save] ? screen.saveButton : nil
    let named = [(screen.item(for: namings) ?? button).map { .clickRef($0.ref) } ?? (parser.goesBack(rest) ? wayBack(from: screen) : nil)].compactMap(\.self)
    let choices = commands.first?.needsScreen == false ? named + commands : commands + named
    return (choices.isEmpty ? nil : [choices], screen)
  }

  /// Usa a leitura do pedido adiantado, se houver: outra tiraria o valor dos números que o plano dele já cita.
  func correctedClick(_ heard: Heard, early: EarlyRequest? = nil, corrections: [LabelCorrection]) async -> Outcome? {
    let seen = (try? await early?.plan.value)?.snapshot
    guard let screen = if let seen { seen } else { try? await hands.snapshot() },
          let name = parser.correctedLabel(heard, in: screen, corrections: corrections) else { return nil }
    guard await companion.confirm(tr("Você quis dizer clicar em “\(shortName(name))” no \(screen.appName)?", "Did you mean click “\(shortName(name))” in \(screen.appName)?")) else { return Task.isCancelled ? .cancelled : .declined }
    guard !Task.isCancelled, let current = try? await hands.snapshot(), current.appID == screen.appID,
          current.windowTitle == screen.windowTitle,
          parser.correctedLabel(heard, in: current, corrections: corrections) == name,
          case .found(let item) = matchTarget(name, in: current.elements) else { return .cancelled }
    do {
      switch try await attempt(.clickRef(item.ref), on: current, in: FrontApp(id: current.appID, name: current.appName)) {
      case .performed: return .done("")
      case .unseen, .different: return .done(tr("Cliquei, mas não vi nada mudar na tela.", "I clicked, but I didn't see anything change on the screen."))
      case .ended(let outcome): return outcome
      case .stale: return .failed(tr("O alvo mudou. Confira a tela.", "The target changed. Check the screen."))
      }
    } catch { return Task.isCancelled ? .cancelled : .failed(tr("Confira o resultado antes de repetir.", "Check the result before trying again.")) }
  }

  /// nil quando um passo não deu, como um botão que não está na tela, e o modelo continua dali.
  private func runDirectly(_ steps: [[Step]]?, of heard: Heard, on screen: Snapshot?, early: EarlyRequest?, progress: inout Progress, followUps: FollowUps) async throws -> Outcome? {
    guard let steps else { return nil }
    let alreadyDone = progress.history.count
    for choices in steps {
      try Task.checkCancellation()
      if choices == [.stop] { return .cancelled }
      let hasWaited = try await waitOut(followUps), isSaving = choices == [Self.save]
      let snapshot = if let screen, !hasWaited { screen } else if isSaving || choices.contains(where: \.needsScreen) {
        try await self.screen(after: progress, early: progress.history.count == alreadyDone && !followUps.hasPaused ? early : nil)
      } else { nil as Snapshot? }
      if isSaving, let snapshot, snapshot.saveButtons.count > 1 { return nil }
      if case .type? = choices.first, await endsInAField(heard, after: progress) { return nil }
      var hasPerformed = false
      let button = isSaving ? snapshot?.saveButton.map { Step.clickRef($0.ref) } : nil, choices = await byColor(choices, of: heard, on: snapshot).map { [$0] } ?? [button].compactMap(\.self) + choices
      guard followUps.isQuiet else { return nil }
      for step in choices where !hasPerformed {
        switch try await attempt(step, on: snapshot) {
        case .performed:
          progress.history.append(describe(step, on: snapshot))
          if step.mayMove(snapshot) { progress.leave(snapshot) }
          if try await isRefused(step, on: snapshot, progress: &progress) { return nil }
          hasPerformed = true
        case .unseen:
          progress.history.append(try await unseen(describe(step, on: snapshot)))
          return nil
        case .different(let found):
          progress.history.append(Self.kept(found, by: describe(step, on: snapshot)))
          return nil
        case .stale: continue
        case .ended(let outcome): return outcome
        }
      }
      if !hasPerformed { return nil }
    }
    return .done("")
  }

  func runRoutine(_ routine: Routine) async -> Outcome {
    guard routine.isValid(using: parser) else { return .failed(tr("Revise os passos da rotina nos ajustes.", "Review the routine's steps in the settings.")) }
    let preview = routine.commands.joined(separator: " → ")
    guard await companion.confirm(tr("Executar “\(routine.name)”? \(preview)", "Run “\(routine.name)”? \(preview)")) else { return Task.isCancelled ? .cancelled : .declined }
    var app = await hands.frontmostAppID()
    for (index, command) in routine.commands.enumerated() {
      guard !Task.isCancelled, await hands.frontmostAppID() == app else { return .cancelled }
      let failure = Outcome.failed(tr("Parei no passo \(index + 1). Confira a tela antes de repetir.", "I stopped at step \(index + 1). Check the screen before trying again."))
      do {
        if let placement = WindowPlacement(command: command) {
          guard !policy.blocks(app: app) else { return .blocked }
          try await hands.placeWindow(placement)
          continue
        }
        guard let step = parser.parse(command) else { return failure }
        let screen = step.needsScreen ? try await hands.snapshot() : nil
        if case .click(let label) = step {
          guard let screen, screen.elements.count(where: { $0.isEnabled && words($0.label) == words(label) }) == 1 else { return failure }
        }
        switch try await attempt(step, on: screen, in: FrontApp(id: app, name: "")) {
        case .performed:
          if step.opensApp { app = await hands.frontmostAppID() }
        case .stale, .unseen, .different: return failure
        case .ended(let outcome): return outcome
        }
      } catch { return Task.isCancelled ? .cancelled : failure }
    }
    return .done(tr("Rotina concluída.", "Routine finished."))
  }

  private func runWithModel(_ heard: Heard, after progress: Progress, on screen: Snapshot?, early: EarlyRequest?, recent: [String], followUps: FollowUps) async throws -> Outcome {
    var talk = talk(after: progress, of: heard, left: left(of: heard, after: progress)), later: [Heard] = []
    var hasGarbled = false, drops = 0
    var lastScreen = progress.before
    var round = 0
    while round < Self.maxRounds, talk.failures < Self.maxFailures {
      defer { round += 1 }
      try Task.checkCancellation()
      try await waitOut(followUps)
      later += followUps.take()
      talk.restrictions = Restrictions(heard, later: later)
      await companion.tell(round == 0 ? tr("Pensando", "Thinking") : tr("Olhando o que mudou", "Looking at what changed"))
      let isFresh = round == 0 && !followUps.hasPaused
      let plan = if isFresh, later.isEmpty, let early, early.heard.saysTheSame(as: heard) {
        try await early.plan.value
      } else {
        try await ask(heard, later: later.compactMap(\.safestText), recent: recent, talk: talk, on: isFresh ? screen : nil, after: lastScreen)
      }
      guard let plan else { return .blocked }
      _ = talk.hearsRefusal(on: plan.snapshot)
      talk.seen.append(plan.snapshot)
      talk.isInDoubt = plan.request.isInDoubt && (hasReasonToDoubt(talk) || !talk.openEnd.isUntouched)
      let known = talk.history.count
      do {
        if let outcome = try await carryOut(plan, talk: &talk, followUps: followUps) { return outcome }
        talk.noticeCircles(from: plan.request, since: known)
      } catch let error as InvalidPlanLine {
        // Uma resposta torta não derruba o pedido: o modelo mais forte tenta uma vez.
        if hasGarbled { throw error }
        hasGarbled = true
        Self.log.notice("resposta fora do formato")
        talk.failures += 1
      } catch is ScreenMoved {
        talk.moves += 1
        talk.claim = plan.request.claim
        lastScreen = nil
        continue
      } catch BrainError.truncated where !hasGarbled {
        hasGarbled = true
        talk.failures += 1
      } catch where error.isPassing && drops < Self.mostDrops {
        try Task.checkCancellation()
        drops += 1
        await companion.tell(tr("A conexão falhou. Tentando de novo", "The connection failed. Trying again"))
        try await Task.sleep(for: patience * drops)
        continue
      }
      drops = 0
      // Quem acabou de falar não espera a tela mudar, nem quem já viu na foto que ela mudou.
      lastScreen = followUps.isEmpty && !talk.isSettled ? talk.before ?? talk.seen.last : nil
    }
    return .failed(tr("Tentei \(round) vezes e não consegui terminar.", "I tried \(round) times and couldn't finish."))
  }

  /// O que um pedido já fez, de uma resposta do modelo para a outra.
  private struct Talk {
    var history: [String]
    var left: Heard?
    var start: Snapshot?
    var isAway = false
    var last: Snapshot?
    /// As telas já lidas, na ordem.
    var seen: [Snapshot] = []
    var before: Snapshot?
    var moves = 0
    var failures = 0
    var isInDoubt = false
    var mayBeOverheard = false
    /// Se a próxima resposta precisa da foto.
    var sees = false
    /// O que ele quer ver de perto, ou se mexendo.
    var closeUp: CGRect?
    var lastCloseUp: CGRect?
    var film: Film?
    var peeks = 0
    /// Se já se sabe que a tela parou, e não é preciso esperar por ela.
    var isSettled = false
    /// Se a última resposta mexeu na tela sem nenhum tropeço.
    var isGoingWell = false
    /// Por quantas telas já passou.
    var screens = 0
    var claim: String?
    var checks = 0
    var idleLooks = 0
    var misses = 0
    var restrictions = Restrictions(said: [])
    var openEnd = OpenEnd()
    var rounds: [(screen: Snapshot, photos: [ScreenPhoto], steps: [String])] = []

    mutating func hearsRefusal(on screen: Snapshot) -> Bool { openEnd.hearsRefusal(on: screen, after: passed, in: &history) }

    var home: Snapshot? { start ?? (isAway ? nil : seen.first) }
    var passed: [Snapshot] { [start, last].compactMap(\.self) + seen }
    var lists: [Listing] = []

    func lastButtons(of screen: Snapshot) -> [ScreenElement] {
      screen.elements.filter { item in
        guard OpenEnd.isLast(item), restrictions.forbids(.click(item.label)) == nil else { return false }
        return passed.isEmpty ? isAway : !passed.allSatisfy { $0.elements.contains { words($0.label) == words(item.label) } }
      }
    }

    func isLeftUnsaved(on screen: Snapshot) -> Bool {
      openEnd.isUnsaved && !openEnd.isSent && !screen.saveButtons.isEmpty && screen.saveButtons.allSatisfy { restrictions.forbids(.click($0.label)) == nil }
    }

    mutating func noticeCircles(from request: BrainRequest, since known: Int) {
      let steps = Array(history[known...]).whatWasTried
      let times = rounds.count { $0.steps == steps && $0.screen.looksLike(request.snapshot) && !Engine.differ($0.photos, request.photos) }
      rounds.append((request.snapshot, request.photos, steps))
      guard !steps.isEmpty, times > 1 else { return }
      history.append("é a \(times + 1)ª vez que faço estes mesmos passos nesta mesma tela")
      failures += 1
      isGoingWell = false
    }

    /// O último passo não mudou nada na tela.
    mutating func miss() {
      failures += 1
      misses += 1
      isSettled = true
      isGoingWell = false
    }
  }

  fileprivate struct Plan: Sendable {
    let request: BrainRequest
    let canSee: Bool
    let lines: AsyncThrowingStream<PlanLine, any Error>
    var snapshot: Snapshot { request.snapshot }
  }

  /// Vigia a tela até acontecer o que se pediu.
  /// A comparação é feita aqui mesmo: a IA só recebe uma foto quando algo mudou, e cada vez mais espaçado.
  public func keepWatch(_ watch: Watch) async -> WatchEnding {
    let start = ContinuousClock.now, shortest = patience * 4, longest = patience * 50
    var known: [ScreenPhoto] = [], askedAt = start, gap = shortest, stumbles = 0
    while !Task.isCancelled {
      guard .now - start < Self.longestWatch else { return .expired }
      // Com um app de senhas à vista não há foto, e a vigia só espera.
      if let now = try? await hands.look(), known.isEmpty || .now - askedAt >= gap && Self.differ(now, known) {
        if Task.isCancelled { break }
        gap = .now - askedAt > gap * 4 ? shortest : min(gap * 1.5, longest)
        (known, askedAt) = (now, .now)
        await companion.saw()
        do {
          if let news = try await news(of: watch, in: now) { return .happened(news.isEmpty ? tr("Aconteceu: \(watch.goal).", "It happened: \(watch.goal).") : news) }
          stumbles = 0
        } catch {
          if Task.isCancelled { break }
          stumbles += 1
          // A mesma tela ainda não foi vista por ninguém.
          known = []
          if stumbles == Self.mostStumbles { return .failed(error.localizedDescription) }
          gap = min(gap * 2, longest)
          try? await Task.sleep(for: gap)
        }
      }
      try? await Task.sleep(for: max(patience * 1.5, .milliseconds(2)))
    }
    return .stopped
  }

  /// O que aconteceu, ou nil se ainda não.
  private func news(of watch: Watch, in photos: [ScreenPhoto]) async throws -> String? {
    let request = BrainRequest(utterance: watch.goal, snapshot: Snapshot(appID: "", appName: ""), history: [], photos: photos, watching: watch)
    for try await line in brain.plan(for: request) {
      if case .done(let news) = line { return news }
    }
    return nil
  }

  private static func hasMoved(_ now: [ScreenPhoto], since before: [ScreenPhoto]) -> Bool {
    let (now, before) = (now.filter { !$0.isCloseUp }, before.filter { !$0.isCloseUp })
    return !now.isEmpty && !before.isEmpty && differ(now, before)
  }

  private static func differ(_ now: [ScreenPhoto], _ before: [ScreenPhoto]) -> Bool {
    now.count != before.count || zip(now, before).contains { $0.hasChanged(since: $1) }
  }

  private static func kept(_ found: String, by description: String) -> String {
    "\(description): o campo ficou com “\(shortName(found))”. \(mayBeWrong)"
  }

  private static let mayBeWrong = "Se não era isso, corrija"
  private static let noted = "anotado: ", sighted = "na imagem desta tela, vi: ", longestSight = 400
  private static let save = Step.key("cmd+s")

  @discardableResult func waitOut(_ followUps: FollowUps) async throws -> Bool {
    guard followUps.isPaused else { return followUps.takePause() }
    await companion.paused()
    let start = ContinuousClock.now
    while followUps.isPaused {
      if .now - start > Self.longestPause { throw PausedTooLong() }
      try await Task.sleep(for: .milliseconds(20))
    }
    followUps.takePause()
    await companion.tell(tr("Continuando", "Continuing"))
    return true
  }

  /// Olha a tela e pede o plano. nil num app em que o Rasante não mexe: o conteúdo dele nunca vai para o modelo.
  private func ask(_ heard: Heard, later: [String] = [], recent: [String] = [], talk: Talk, on screen: Snapshot? = nil, after lastScreen: Snapshot? = nil) async throws -> Plan? {
    let isFirstLook = talk.history.isEmpty && lastScreen == nil
    let snapshot = if let screen { screen } else { try await isFirstLook ? hands.snapshot() : Trace.timing(.settle) { try await settledScreen(after: lastScreen) } }
    if policy.blocks(app: snapshot.appID) { return nil }
    var talk = talk
    _ = talk.hearsRefusal(on: snapshot)
    let canSee = await hands.canSee()
    let pointer = parser.pointsWithMouse(heard) ? await hands.pointer() : nil
    var photos: [ScreenPhoto] = [], frames: [Frame] = []
    if canSee {
      if let film = talk.film { (frames, photos) = try await shoot(film) }
      else { photos = try await self.photos(for: heard, isNeeded: talk.sees, isUseful: pointer != nil && pointer?.ref == nil) }
      if let area = talk.closeUp {
        photos.append(try await hands.look(at: area))
      } else if let place = pointer?.place, !photos.isEmpty, let near = try? await hands.look(around: place) {
        photos.append(near)
      }
    }
    try Task.checkCancellation()
    if !photos.isEmpty { await companion.saw() }
    let isStill = lastScreen.map(snapshot.looksLike) ?? false && !Self.hasMoved(photos, since: talk.rounds.last?.photos ?? [])
    let isInDoubt = isStill || hasReasonToDoubt(talk)
    let isExplained = talk.claim != nil || talk.history.last?.hasPrefix("falhou") != false || talk.openEnd.wasRefused(at: talk.history.count - 1)
    let history = isStill && !isExplained ? talk.history + [Self.noChange] : talk.history
    // O modelo forte tira do tropeço. Se a tela andou, o rápido segue dali.
    let failures = talk.isGoingWell && !isStill ? 0 : talk.failures
    let correction = heard.correction, left = talk.openEnd.wasRefused ? nil : talk.left
    let request = BrainRequest(utterance: correction?.first ?? heard.readings.first?.text ?? "", otherReading: correction == nil ? heard.otherReading : nil,
                               snapshot: snapshot, history: frames.isEmpty ? history : history + [Self.filmed], left: left?.readings.first?.text, otherLeft: left?.otherReading, failures: failures, screens: talk.screens, isInDoubt: isInDoubt, hasPageToFinish: !isEarly && !talk.openEnd.isKept && !talk.lastButtons(of: snapshot).isEmpty, claim: talk.claim, later: (correction.map { [$0.then] } ?? []) + later,
                               recent: recent, pending: heard.pending, earlier: snapshot.memory(of: talk.passed, saidOn: talk.home), photos: photos,
                               frames: frames, pointer: pointer, drawn: photos.isEmpty ? [] : await hands.drawings())
    let lines = brain.plan(for: request)
    return Plan(request: request, canSee: canSee, lines: isStill && talk.moves < Self.mostMoves ? untilItMoves(lines, since: snapshot) : lines)
  }

  private func untilItMoves(_ lines: AsyncThrowingStream<PlanLine, any Error>, since screen: Snapshot) -> AsyncThrowingStream<PlanLine, any Error> {
    AsyncThrowingStream { stream in
      let hasEnded = Mutex(false)
      @Sendable func isFirst() -> Bool {
        hasEnded.withLock {
          defer { $0 = true }
          return !$0
        }
      }
      let watch = Task {
        while !Task.isCancelled {
          try? await Task.sleep(for: Self.watchPause)
          guard let now = await hands.peek(), !Task.isCancelled else { return }
          if !now.looksLike(screen), isFirst() { return stream.finish(throwing: ScreenMoved()) }
        }
      }
      let work = Task {
        var hasStarted = false
        do {
          for try await line in lines {
            if case .sight = line, !hasStarted {
              stream.yield(line)
              continue
            }
            guard hasStarted || isFirst() else { return }
            hasStarted = true
            watch.cancel()
            stream.yield(line)
          }
          stream.finish()
        } catch { stream.finish(throwing: error) }
        watch.cancel()
      }
      stream.onTermination = { _ in
        watch.cancel()
        work.cancel()
      }
    }
  }

  /// Num pedido que só parece precisar da foto, ficar sem ela não é o fim: o que está escrito ainda pode bastar.
  private func photos(for heard: Heard, isNeeded: Bool, isUseful: Bool) async throws -> [ScreenPhoto] {
    if isNeeded { return try await hands.look() }
    return isUseful || parser.needsEyes(heard) ? (try? await hands.look()) ?? [] : []
  }

  /// As fotos seguidas de uma tela e, no fim, a de todas, que é a de agora.
  private func shoot(_ film: Film) async throws -> (frames: [Frame], photos: [ScreenPhoto]) {
    await companion.tell(tr("Olhando por \(Int(film.seconds.rounded())) segundos", "Watching for \(Int(film.seconds.rounded())) seconds"))
    let start = ContinuousClock.now, pause = Duration.seconds(film.seconds / Double(Film.frames - 1))
    var shots: [(photos: [ScreenPhoto], at: ContinuousClock.Instant)] = []
    for index in 0..<Film.frames {
      try await Task.sleep(until: start + pause * index, clock: .continuous)
      shots.append((try await hands.look(), .now))
    }
    guard let last = shots.popLast() else { return ([], []) }
    let frames = shots.compactMap { shot in
      shot.photos.isEmpty ? nil : Frame(shot.photos[min(film.screen, shot.photos.count - 1)], age: (last.at - shot.at) / .seconds(1))
    }
    return (frames, last.photos)
  }

  /// Espera a pessoa mexer na tela e a tela parar. false se ela demorar demais.
  private func personActs(since screen: Snapshot, _ photos: [ScreenPhoto], followUps: FollowUps) async throws -> Bool {
    typealias View = (screen: Snapshot, photos: [ScreenPhoto])
    func isSame(_ one: View, _ other: View) -> Bool { one.screen.looksLike(other.screen) && !Self.differ(one.photos, other.photos) }
    let start = ContinuousClock.now, first: View = (screen, photos)
    var last = first
    while .now - start < Self.longestTurn {
      guard followUps.isEmpty else { return true }
      try await Task.sleep(for: max(patience, .milliseconds(2)))
      guard let screen = try? await hands.snapshot() else { continue }
      let now: View = (screen, photos.isEmpty ? [] : (try? await hands.look()) ?? last.photos)
      if !isSame(now, first), isSame(now, last) { return true }
      last = now
    }
    return false
  }

  /// A tela depois de um clique feito pela foto, assim que algo mudar nela. nil se nada mudou.
  private func reaction(since before: [ScreenPhoto], near region: ScreenPhoto?) async throws -> (photos: [ScreenPhoto], areOld: Bool)? {
    let start = ContinuousClock.now
    var closeLooks = 0, hasSeenAll = false
    repeat {
      try await Task.sleep(for: .milliseconds(60))
      if let region, closeLooks < Self.mostCloseLooks {
        closeLooks += 1
        let now = try await hands.look(at: region.frame)
        if now.frame == region.frame, now.hasChanged(since: region) { return (before, true) }
        continue
      }
      let now = try await hands.look()
      if Self.differ(now, before) { return (now, false) }
      hasSeenAll = true
    } while !hasSeenAll || .now - start < patience * 1.5
    return nil
  }

  private func upClose(_ step: Step) async throws -> (step: Step, region: ScreenPhoto?, refusal: Attempt?) {
    do {
      switch step {
      case .clickAt(let spot):
        let found = try await hands.inspect(spot)
        return (.clickAt(found.0), found.1, nil)
      case .drag(let source, let destination):
        let from = try await hands.inspect(source), to = try await hands.inspect(destination)
        return (.drag(from.0, to: to.0), to.1, from.0.center == to.0.center ? .ended(.failed(tr("Origem e destino coincidem.", "The start and the end are the same place."))) : nil)
      case .pointAt(let spot, let mark): return (.pointAt(try await hands.inspect(spot).0, mark), nil, nil)
      default: return (step, nil, nil)
      }
    } catch let error as SightRefused {
      throw error
    } catch is SecureFieldRefused {
      return (step, nil, .ended(.blocked))
    } catch {
      try Task.checkCancellation()
      return (step, nil, .stale((error as? any LocalizedError)?.errorDescription.map { " \($0)" } ?? ""))
    }
  }

  /// Um app leva um instante para reagir. Espera a tela mudar e parar de mudar; se ela não mudar, segue com a que está.
  private func settledScreen(after lastScreen: Snapshot?, patience: Duration? = nil) async throws -> Snapshot {
    let start = ContinuousClock.now, patience = patience ?? self.patience
    var looked = start, screen = try await hands.snapshot()
    while true {
      let hasChanged = lastScreen.map { !screen.looksLike($0) } ?? true
      guard .now - start < (hasChanged ? patience * 2 : patience) else { return screen }
      try await Task.sleep(for: max(Self.shortestRest, Self.lookInterval - (.now - looked)))
      looked = .now
      let next = try await hands.snapshot()
      if hasChanged, next.looksLike(screen) { return next }
      screen = next
    }
  }

  /// Executa cada passo assim que ele chega. nil quando é preciso olhar a tela de novo.
  private func carryOut(_ plan: Plan, talk: inout Talk, followUps: FollowUps) async throws -> Outcome? {
    var app = FrontApp(id: plan.snapshot.appID, name: plan.snapshot.appName)
    let start = ContinuousClock.now, failuresBefore = talk.failures, shown = talk.seen
    var hasActed = false, hasDone = false, hasReturned = false, hasRolled = false, hasTouched = false, arePhotosOld = false, clicksInARow = 0, sought: [String] = [], photos = plan.request.photos.filter { !$0.isCloseUp }
    /// A tela em que o próximo passo acontece. Depois de um botão, ela pode já ser outra que não a do plano.
    var screen = plan.snapshot, hasMoved = false, mayHaveMoved = false
    var last: (planned: Step, done: Step)?
    var needsPhoto = false, isInterrupted = false, sight: [String] = []
    talk.claim = nil
    talk.before = nil
    talk.closeUp = nil
    talk.film = nil
    talk.isSettled = false
    talk.isGoingWell = false
    defer {
      // Uma foto não traz outras. Ela só volta para quem está clicando por ela ou ainda não fez nada com a que recebeu.
      talk.sees = needsPhoto || !hasActed && !photos.isEmpty
      if hasDone, talk.isGoingWell, !isInterrupted { talk.screens += 1 }
    }
    for try await line in plan.lines {
      try Task.checkCancellation()
      Self.log.notice("\(line.kind, privacy: .public) aos \((.now - start).formatted(.units(allowed: [.milliseconds])), privacy: .public), \(plan.snapshot.elements.count, privacy: .public) elementos, \(failuresBefore, privacy: .public) falhas")
      if !followUps.isEmpty {
        isInterrupted = true
        return nil
      }
      if case .step = line, try await waitOut(followUps) {
        isInterrupted = true
        return nil
      }
      if hasRolled {
        guard case .step(let next) = line, next.names(any: sought) else { return nil }
      }
      if plan.request.isForTheStrongModel(line, hasActed: hasActed) {
        talk.failures += 1
        talk.mayBeOverheard = line.isAct && plan.request.soundsLikeTalk
        talk.isGoingWell = false
        talk.isSettled = !hasDone
        return nil
      }
      if line.isAct, talk.mayBeOverheard {
        (talk.mayBeOverheard, talk.isInDoubt) = (false, false)
        talk.failures -= 1
      }
      if line.isAct, !sight.isEmpty {
        talk.history.append(Self.sighted + "“\(sight.joined(separator: " ").prefix(Self.longestSight))”")
        sight = []
      }
      switch line {
      case .see where photos.isEmpty, .zoom where talk.peeks < Self.mostPeeks, .film where talk.peeks < Self.mostPeeks, .watch:
        if !plan.canSee {
          guard await companion.confirm(Self.sightQuestion) else {
            try Task.checkCancellation()
            return .declined
          }
          await hands.allowSight()
        }
        switch line {
        case .watch(let watch): return .watching(watch)
        case .zoom(let area):
          if let last = talk.lastCloseUp, last.isAlmost(area) { talk.failures += 1 }
          (talk.closeUp, talk.lastCloseUp, talk.peeks) = (area, area, talk.peeks + 1)
        case .film(let film): (talk.film, talk.peeks) = (film, talk.peeks + 1)
        default: break
        }
        needsPhoto = true
        talk.isSettled = !hasDone
        return nil
      case .look, .see, .zoom, .film:
        if hasActed {
          needsPhoto = needsPhoto || line == .see
          return nil
        }
        talk.history.append(line == .look ? Self.idleLook : Self.idleSight)
        talk.idleLooks += 1
        if talk.idleLooks > 1 { talk.failures += 1 }
        return talk.idleLooks < Self.maxIdleLooks ? nil : .asked(tr("Não achei isso na tela. Pode dizer de outro jeito?", "I couldn't find that on the screen. Can you say it another way?"))
      case .yourTurn(let step):
        // Ninguém aprende no meio da própria frase.
        if isEarly { return .declined }
        let description = describe(step, on: screen)
        switch try await attempt(step, on: screen, in: app) {
        case .performed, .unseen, .different:
          await companion.yourTurn()
          guard try await personActs(since: screen, photos, followUps: followUps) else { return .asked(tr("Quando terminar esse passo, me diga “pronto”.", "When you finish this step, tell me “done”.")) }
          talk.history.append("mostrei à pessoa: \(description). \(followUps.isEmpty ? "Ela mexeu, e a tela mudou" : "Ela falou antes de eu ver a tela mudar")")
          (hasActed, hasDone) = (true, true)
          needsPhoto = !photos.isEmpty
          talk.isSettled = true
          talk.isGoingWell = true
          talk.idleLooks = 0
        case .stale(let reason):
          talk.history.append("falhou: \(description).\(reason)")
          talk.failures += 1
        case .ended(let outcome): return outcome
        }
        return nil
      case .tour(let names):
        let list = screen
        if hasActed {
          screen = try await Trace.timing(.settle) { [screen] in try await settledScreen(after: talk.openEnd.unanswered ?? screen) }
          if policy.blocks(app: screen.appID) { return .blocked }
          if talk.hearsRefusal(on: screen) { return nil }
          talk.seen.append(screen)
        }
        let ending = try await tour(names, from: screen, isInside: !screen.looksLike(list), in: app, talk: &talk, followUps: followUps)
        (hasActed, hasDone) = (true, true)
        isInterrupted = !followUps.isEmpty
        return ending
      case .seek(let direction, let texts):
        if hasActed { screen = try await Trace.timing(.settle) { [screen] in try await settledScreen(after: talk.openEnd.unanswered ?? screen) } }
        if policy.blocks(app: screen.appID) { return .blocked }
        if talk.hearsRefusal(on: screen) { return nil }
        let ending = try await seek(texts, direction, from: &screen, in: app, talk: &talk, followUps: followUps)
        (hasActed, hasDone) = (hasActed || talk.isGoingWell, hasDone || talk.isGoingWell)
        isInterrupted = !followUps.isEmpty
        if let ending { return ending }
        guard talk.isGoingWell, !isInterrupted, screen.mention(of: texts) != nil else { return nil }
        (hasMoved, hasRolled, sought, hasTouched, arePhotosOld) = (true, true, texts, false, true)
      case .note(let text):
        sight = []
        talk.history.append(Self.noted + text)
      case .sight(let text): sight.append(text)
      case .ignore: return .ignored
      case .ask(let question): return .asked(question)
      case .done(let summary):
        // Quem passou por mais de uma tela e acabou de mexer confere antes de dizer que terminou.
        let after = try await screenAfterSaving(talk)
        if let after, talk.hearsRefusal(on: after) { return nil }
        let isOpen = talk.checks == 0 && talk.lastButtons(of: screen).contains(where: talk.openEnd.awaits)
        let isForEach = plan.request.isForEach, listed = isForEach ? summary.withAsides : summary
        let isLacking = !plan.request.isAboutLacks && summary.admitsALack(besides: talk.restrictions, on: talk.passed) || talk.checks == 0 && listed.listsUntouched(after: talk.history, on: talk.passed)
        let hasOnlyRead = talk.checks == 0 && talk.failures == 0 && talk.history.tellsOnlyWhatWasRead && plan.request.asksForAChange
        let isRefused = talk.checks == 0 && talk.openEnd.wasRefused && !talk.openEnd.isKept
        let isOffer = talk.checks == 0 && (summary.contains("?") || summary.handsItBack) && !talk.openEnd.isKept && plan.request.asksForAChange
        let hasSkipped = talk.checks == 0 && talk.screens > 0 && plan.request.skipsThePlace(after: talk.history, on: talk.passed + [screen])
        let hasNoWords = talk.checks == 0 && plan.request.asksForWords && !talk.history.hasWritten
        let forgotten = talk.checks == 0 && isForEach ? listed.tellsWhoReceivedNoText(after: talk.history, on: talk.passed) : nil
        let unseen = talk.checks == 0 ? plan.request.unseenRest(after: talk.history, on: talk.passed + [screen]) : nil
        let isShort = summary.promisesMore || hasOnlyRead || hasSkipped || hasNoWords || forgotten != nil || unseen != nil || isRefused || isOffer || talk.openEnd.hasChanged && isLacking
        let last = after ?? screen, told = last.appID == app.id && talk.isLeftUnsaved(on: last) ? summary.tellingItIsUnsaved : summary
        guard hasActed || isShort || isOpen, talk.checks < Self.mostChecks else { return .done(told) }
        if !isOpen, talk.screens == 0, !isShort, !plan.request.leansOnTheLast, try await !speaksOfWhatAppeared(summary, since: talk.before, on: after) { return .done(told) }
        talk.checks += 1
        talk.claim = summary
        talk.history += [forgotten, unseen].compactMap(\.self)
        await companion.tell(tr("Conferindo", "Checking"))
        return nil
      case .step(let planned):
        let isBlind = planned.isByName && hasActed, isRepeated = planned == last?.planned
        let intended = isRepeated ? last?.done ?? planned : planned, needsFreshPhotos = arePhotosOld && !photos.isEmpty && intended.usesPhoto
        async let latest = needsFreshPhotos ? try? hands.look() : nil
        var (step, region, refusal) = try await upClose(intended)
        if let latest = await latest { (photos, arePhotosOld) = (latest, false) }
        if isBlind || planned.ref != nil && (hasMoved || mayHaveMoved) && !isRepeated {
          let isStep = { (screen: Snapshot) in planned.ref.map { screen.ref(of: $0, from: plan.snapshot) != nil } ?? (resolve(planned, on: screen, frontmostApp: screen.appID) != nil) }
          let bearings = isBlind && !hasRolled ? bearings(to: planned, seenOn: plan.snapshot, in: talk.lists) : []
          let mayBeAnother = planned.ref != nil || isBlind && !OpenEnd.isLast(planned, on: plan.snapshot) && !isWayBack(planned, on: plan.snapshot)
          let isMoved = { (screen: Snapshot) in mayBeAnother && self.isMoved(planned, on: screen, since: plan.snapshot) }
          let isRight = { isStep($0) && !self.isAnother(planned, on: $0, by: bearings) && !isMoved($0) }
          let way = { (screen: Snapshot) in bearings.lazy.compactMap { $0.way(from: screen) }.first }
          let wasSeen = isBlind && talk.passed.contains { $0.appID == screen.appID && isStep($0) }, isBehind = wasSeen && talk.openEnd.isKept
          let isReturning = wasSeen && hasReturned && !talk.openEnd.hasLeftAChange, left = screen
          let unanswered = talk.openEnd.unanswered
          if !(hasRolled && isStep(screen)) { screen = try await Trace.timing(.settle) { [screen, talk] in try await nextScreen(after: unanswered ?? screen, patience: isBlind && unanswered == nil ? patience : patience / 3, isEnough: { isBehind && talk.openEnd.isSaved(on: $0, after: talk.passed) }, isReady: { now in isStep(now) || planned.ref != nil && now.hasOtherContent(since: plan.snapshot) || !now.looksLike(left) && (isReturning && talk.passed.contains(where: now.looksLike) || way(now) != nil) }) } }
          hasRolled = false
          if policy.blocks(app: screen.appID) { return .blocked }
          if talk.hearsRefusal(on: screen) { return nil }
          let isStillThere = { [screen] (list: Listing) in list.shift(of: left) != nil && list.shift(of: screen) != nil }
          if !talk.lists.contains(where: isStillThere) { sought = [] }
          if sought.isEmpty ? bearings.contains(where: { $0.isShared && isStillThere($0.list) }) : !planned.names(any: sought) { return nil }
          let isSaved = isBehind && talk.openEnd.isSaved(on: screen, after: talk.passed)
          talk.seen.append(screen)
          if isSaved || isReturning && !screen.looksLike(left), let ending = try await goBack(from: &screen, in: app, talk: &talk, followUps: followUps, until: { isStep($0) || way($0) != nil }) { return ending }
          if case .click(let name) = planned, let ending = try await roll(to: name, from: &screen, in: app, talk: &talk, followUps: followUps, by: way, until: isRight) { return ending }
          if isAnother(planned, on: screen, by: bearings) { refusal = .stale(Self.sharedName) } else if isMoved(screen) { refusal = .stale(Self.movedList) }
          hasMoved = true
          hasTouched = false
          step = planned.ref.flatMap { screen.ref(of: $0, from: plan.snapshot) }.map(planned.pointed) ?? planned
        } else if let now = try await screenAfterSaving(talk) {
          if policy.blocks(app: now.appID) { return .blocked }
          if talk.hearsRefusal(on: now) { return nil }
          screen = now
          talk.seen.append(screen)
          step = planned.ref.flatMap { screen.ref(of: $0, from: plan.snapshot) }.map(planned.pointed) ?? step
        }
        let isFollowing = isBlind || hasMoved && planned.ref != nil
        let asked = planned.ref == nil ? step : planned, seen = planned.ref == nil ? screen : plan.snapshot
        let description = describe(asked, on: seen), readable = told(asked, on: seen)
        // Passar de tela em tela não é clicar sem parar no mesmo lugar.
        clicksInARow = step.isClick && (!isFollowing || isRepeated || planned.ref != nil) ? clicksInARow + 1 : 0
        if clicksInARow == Self.manyClicks + 1 {
          guard await companion.confirm(tr("Já foram \(Self.manyClicks) cliques seguidos. Posso continuar?", "That's \(Self.manyClicks) clicks in a row. May I continue?")) else {
            try Task.checkCancellation()
            return .declined
          }
        }
        if isEarly, talk.openEnd.isUnsaved, OpenEnd.isLast(step, on: screen) {
          talk.isSettled = true
          return .declined
        }
        // A foto já mostrou que este passo não muda nada. Fazer de novo poderia valer por dois.
        if !step.usesPhoto, talk.history.contains(description + Self.unseen) { return .asked(noChangeSeen(readable)) }
        let isMover = step.mayMove(screen) && !step.usesPhoto
        let before = !isMover ? nil : hasTouched ? await hands.peek() : screen
        if try await waitOut(followUps) || !followUps.isEmpty {
          isInterrupted = true
          return nil
        }
        talk.before = before
        if isBlind && isUnseenSwitch(step, on: screen, since: plan.snapshot) && !shown.contains(where: screen.looksLike) { refusal = .stale(tr(" Veja antes se já está marcado.", " First check if it's already selected.")) }
        let result = if let refusal { refusal } else { try await attempt(step, on: screen, in: app, restrictions: talk.restrictions) }
        switch result {
        case .performed:
          hasActed = true
          hasDone = hasDone || !step.onlyShows
          hasReturned = isWayBack(step, on: screen)
          hasTouched = true
          last = (planned, step)
          mayHaveMoved = mayHaveMoved || step.mayMove(screen)
          talk.isSettled = !hasDone
          talk.isGoingWell = true
          talk.idleLooks = 0
          talk.history.append(description)
          talk.openEnd.add(step, on: screen, since: before, line: talk.history.count - 1)
          if step.usesPhoto { needsPhoto = true } else { arePhotosOld = true }
          if step.usesPhoto, !photos.isEmpty {
            guard let after = try await Trace.timing(.settle, { try await reaction(since: photos, near: region) }) else {
              talk.history[talk.history.count - 1] += Self.unseen
              talk.miss()
              return talk.misses < Self.mostMisses ? nil : .asked(noChangeSeen(readable))
            }
            talk.history[talk.history.count - 1] += ": deu certo, a tela mudou"
            (photos, arePhotosOld) = after
            talk.isSettled = true
            // O clique pode ter trazido outra janela para a frente.
            app = FrontApp(id: await hands.frontmostAppID(), name: app.name)
          }
          if case .openApp(let name) = step { app = FrontApp(id: await hands.frontmostAppID(), name: name) }
        case .unseen:
          hasActed = true
          needsPhoto = true
          talk.history.append(try await unseen(description))
          talk.miss()
          return talk.misses < Self.mostMisses ? nil : .asked(noChangeSeen(readable))
        case .different(let found):
          talk.history.append(Self.kept(found, by: description))
          (talk.isSettled, talk.isGoingWell, talk.idleLooks) = (true, true, 0)
          return nil
        case .stale(let reason):
          let failure = "falhou: \(description).\(reason)"
          let isFromTheScreenBefore = hasMoved && planned.ref != nil && reason.isEmpty || [Self.sharedName, Self.movedList].contains(reason)
          talk.history.append(failure)
          if !isFromTheScreenBefore { talk.failures += 1 }
          if talk.history.reversed().prefix(while: { $0.hasPrefix("falhou") }).count(where: { $0 == failure }) == Self.sameFailures {
            return .asked(tr("Tentei três vezes \(readable) e não deu certo.\(reason) Quer que eu tente de outro jeito?", "I tried three times to \(readable) and it didn't work.\(reason) Want me to try another way?"))
          }
          // O caminho andou até aqui, e a espera pela tela já foi feita.
          talk.isGoingWell = isFollowing
          talk.isSettled = isFollowing
          talk.idleLooks = 0
          return nil
        case .ended(let outcome): return outcome
        }
      }
    }
    try Task.checkCancellation()
    return nil
  }

  private func screenAfterSaving(_ talk: Talk) async throws -> Snapshot? {
    guard let before = talk.openEnd.unanswered else { return nil }
    return try await Trace.timing(.settle) { try await settledScreen(after: before, patience: patience / 3) }
  }

  private func speaksOfWhatAppeared(_ summary: String, since before: Snapshot?, on after: Snapshot?) async throws -> Bool {
    let said = Set(words(summary))
    guard let before, !said.isEmpty, await hands.peek() != nil else { return false }
    let known = before.elements.map { words($0.label) }, now = if let after { after } else { try await settledScreen(after: before, patience: patience / 3) }
    return now.elements.contains { item in
      let name = words(item.label)
      return item.role != "text" && item.isEnabled && name.contains { $0.count > 2 } && name.allSatisfy(said.contains) && !known.contains { $0.starts(with: name) }
    }
  }

  private static let mostStepsBack = 3
  static let waysBack: Set = ["voltar", "back"]
  private static let topOfPage: Set = ["topo", "inicio", "top"]
  private static let browsers: Set = ["com.google.chrome", "com.apple.safari", "com.microsoft.edgemac", "company.thebrowser.browser", "org.mozilla.firefox", "com.brave.browser"]

  private func wayBack(from screen: Snapshot) -> Step? {
    let buttons = screen.elements.filter { $0.isEnabled && $0.role != "text" && words($0.label).first.map(Self.waysBack.contains) ?? false && Self.topOfPage.isDisjoint(with: words($0.label)) }
    if let button = buttons.first(where: { words($0.label).count == 1 }) ?? buttons.first { return .clickRef(button.ref) }
    return Self.browsers.contains(screen.appID.lowercased()) ? .key("cmd+left") : nil
  }

  private func isWayBack(_ step: Step, on screen: Snapshot) -> Bool {
    let label = switch step {
    case .click(let name): name
    case .clickRef(let ref, _): screen.elements.first { $0.ref == ref }?.label ?? ""
    default: ""
    }
    return words(label).first.map(Self.waysBack.contains) ?? false
  }

  private func goBack(from screen: inout Snapshot, in app: FrontApp, talk: inout Talk, followUps: FollowUps, until isThere: (Snapshot) -> Bool) async throws -> Outcome? {
    for count in 0..<Self.mostStepsBack {
      if try await waitOut(followUps) { screen = try await hands.snapshot() }
      if policy.blocks(app: screen.appID) { return .blocked }
      guard followUps.isEmpty, !isThere(screen), count == 0 || !talk.openEnd.hasLeftAChange, screen.elements.contains(where: OpenEnd.isLast),
            let back = wayBack(from: screen), case .clickRef = back else { return nil }
      var hasLeft = false
      switch try await attempt(back, on: screen, in: app, restrictions: talk.restrictions) {
      case .performed:
        hasLeft = true
        talk.history.append(describe(back, on: screen))
        talk.openEnd.add(back, on: screen, line: talk.history.count - 1)
      case .ended(let outcome): return outcome
      default: break
      }
      screen = try await Trace.timing(.settle) { [screen] in try await nextScreen(after: screen, patience: patience, isEnough: { !$0.looksLike(screen) }, isReady: isThere) }
      if policy.blocks(app: screen.appID) { return .blocked }
      talk.seen.append(screen)
      if !hasLeft { return nil }
    }
    return nil
  }

  private func tour(_ names: [String], from list: Snapshot, isInside: Bool, in app: FrontApp, talk: inout Talk, followUps: FollowUps) async throws -> Outcome? {
    let lists = talk.lists
    var screen = list, read: [String] = [], problem = "", isOpen = false
    let isListed = { (name: String, screen: Snapshot) in resolve(.click(name), on: screen, frontmostApp: screen.appID) != nil }
    func go(_ step: Step) async throws -> Attempt {
      let result = try await attempt(step, on: screen, in: app, restrictions: talk.restrictions)
      if case .performed = result {
        screen = try await Trace.timing(.settle) { [screen] in try await settledScreen(after: screen) }
      }
      return result
    }
    for name in names {
      if try await waitOut(followUps) { screen = try await hands.snapshot() }
      guard followUps.isEmpty else { break }
      if !isListed(name, screen), !read.isEmpty || isInside && !talk.openEnd.isUnsaved && talk.passed.contains(where: { isListed(name, $0) }) {
        guard let back = wayBack(from: screen) else {
          problem = " Não achei como voltar à lista."
          break
        }
        if case .ended(let outcome) = try await go(back) { return outcome }
        isOpen = false
        let bearings = bearings(to: .click(name), seenOn: list, in: lists), isAnother = { self.isAnother(.click(name), on: $0, by: bearings) }
        let isRight = { isListed(name, $0) && !isAnother($0) && !self.isMoved(.click(name), on: $0, since: list) }
        let way = { (screen: Snapshot) in bearings.lazy.compactMap { $0.way(from: screen) }.first }
        if !isListed(name, screen) { screen = try await Trace.timing(.settle) { [screen] in try await nextScreen(after: screen, patience: patience / 3) { isListed(name, $0) || way($0) != nil } } }
        let told = talk.history
        if let ending = try await roll(to: name, from: &screen, in: app, talk: &talk, followUps: followUps, by: way, until: isRight) { return ending }
        talk.history = told
        if try await waitOut(followUps) { screen = try await hands.snapshot() }
        guard followUps.isEmpty else { break }
        if isListed(name, screen), !isRight(screen) {
          problem = " “\(name)” não abriu.\(isAnother(screen) ? Self.sharedName : Self.movedList)."
          break
        }
      }
      if policy.blocks(app: screen.appID) { return .blocked }
      let before = screen
      switch try await go(.click(name)) {
      case .ended(let outcome): return outcome
      case .performed where !screen.looksLike(before):
        if policy.blocks(app: screen.appID) { return .blocked }
        talk.seen.append(screen)
        read.append(name)
        isOpen = true
        continue
      case .stale(let reason): problem = " “\(name)” não abriu.\(reason)"
      default: problem = " “\(name)” não abriu."
      }
      break
    }
    let left = names.dropFirst(read.count), quoted = { (names: [String]) in names.map { "“\($0)”" }.joined(separator: ", ") }
    let open = isOpen ? read.last.map { ". A tela de “\($0)” ficou aberta" } ?? "" : ""
    let done = read.isEmpty ? "falhou: percorrer a lista." : "\([String].tourOpening)\(quoted(read))\(open)" + (left.isEmpty ? "" : ".")
    talk.history.append(done + problem + (left.isEmpty ? "" : " Falta: \(quoted(Array(left)))"))
    talk.isSettled = true
    talk.isGoingWell = !read.isEmpty
    talk.idleLooks = 0
    talk.screens += max(0, read.count - 1)
    if read.isEmpty { talk.failures += 1 }
    return nil
  }

  private static var sharedName: String { tr(" Há mais de um com esse nome na lista", " There's more than one with that name in the list") }
  private static var movedList: String { tr(" A lista mudou de lugar, e esse nome pode ser de outro item", " The list moved, and that name may belong to another item") }

  private func bearings(to step: Step, seenOn screen: Snapshot, in lists: [Listing]) -> [Bearing] {
    guard case .click(let name) = step else { return [] }
    return lists.reversed().compactMap { list in
      switch target(name, in: list.rows) {
      case .found(let item): return Bearing(list: list, goal: list.rows.firstIndex(of: item), isShared: false)
      case .ambiguous:
        guard case .found(let item) = target(name, in: screen.elements) else { return Bearing(list: list, goal: nil, isShared: true) }
        return Bearing(list: list, goal: list.index(of: item, on: screen), isShared: true)
      default: return nil
      }
    }
  }

  private func isAnother(_ step: Step, on screen: Snapshot, by bearings: [Bearing]) -> Bool {
    guard case .click(let name) = step, case .found(let item) = target(name, in: screen.elements) else { return false }
    return bearings.contains { $0.isAnother(item, on: screen) }
  }

  private func isMoved(_ step: Step, on screen: Snapshot, since before: Snapshot) -> Bool {
    if case .click(let name) = step {
      guard case .found(let old) = target(name, in: before.elements), case .found(let now) = target(name, in: screen.elements) else { return false }
      return !screen.isInPlace(now, as: old, on: before)
    }
    guard let old = before.elements.first(where: { $0.ref == step.ref }), let now = screen.twin(of: old, from: before) else { return false }
    return !screen.isInPlace(now, as: old, on: before)
  }

  private func roll(to name: String, from screen: inout Snapshot, in app: FrontApp, talk: inout Talk, followUps: FollowUps, by way: (Snapshot) -> ScrollDirection?, until isThere: @escaping (Snapshot) -> Bool) async throws -> Outcome? {
    guard !isThere(screen), let direction = way(screen) else { return nil }
    return try await seek([name], direction, from: &screen, in: app, talk: &talk, followUps: followUps, while: { way($0) == direction }, until: isThere)
  }

  private func seek(_ texts: [String], _ direction: ScrollDirection, from screen: inout Snapshot, in app: FrontApp, talk: inout Talk, followUps: FollowUps,
                    while isAhead: (Snapshot) -> Bool = { _ in true }, until isThere: ((Snapshot) -> Bool)? = nil) async throws -> Outcome? {
    func mention(_ screen: Snapshot) -> (text: String, label: String)? {
      guard let isThere else { return screen.mention(of: texts) }
      return isThere(screen) ? (texts[0], texts[0]) : nil
    }
    let first = screen
    talk.isSettled = true
    if let found = mention(first) {
      talk.history.append("“\(found.text)” já está na tela, em “\(shortName(found.label))”")
      talk.idleLooks += 1
      if talk.idleLooks > 1 { talk.failures += 1 }
      return talk.idleLooks < Self.maxIdleLooks ? nil : .asked(tr("Não achei isso na tela. Pode dizer de outro jeito?", "I couldn't find that on the screen. Can you say it another way?"))
    }
    let start = ContinuousClock.now, goal = texts.map { "“\($0)”" }
    var pages = [first], trail = Trail(direction, from: first, isWhole: texts.isEmpty), turns = 0, problem: String?, isAtEnd = false
    var found: (text: String, label: String)? = nil, clocks = Clocks()
    while found == nil, texts.isEmpty ? !trail.isFull : .now - start < Self.longestSeek {
      if try await waitOut(followUps) {
        let now = try await hands.snapshot()
        if now.appID == app.id {
          screen = now
          trail.add(screen)
          pages.append(screen)
          found = mention(screen)
          if found != nil { break }
        }
      }
      guard followUps.isEmpty else { break }
      let before = screen
      var isStill = true
      for pause in [.zero, patience] where isStill && problem == nil && followUps.isQuiet {
        try await Task.sleep(for: pause)
        guard followUps.isQuiet else { break }
        switch try await attempt(.scroll(direction), on: screen, in: app, restrictions: talk.restrictions) {
        case .ended(let outcome): return outcome
        case .stale(let reason): problem = reason
        default:
          screen = try await Trace.timing(.settle) { try await settledScreen(after: before, patience: patience / 3) }
          if !policy.blocks(app: screen.appID) { (screen, isStill) = try await clocks.settle(screen, since: before) { try await hands.snapshot() } }
        }
        if policy.blocks(app: screen.appID) { return .blocked }
      }
      if isStill, problem == nil, !followUps.isQuiet { continue }
      isAtEnd = problem == nil && isStill
      if isAtEnd || problem != nil { break }
      turns += 1
      trail.add(screen)
      pages.append(screen)
      found = mention(screen)
      if found == nil, !isAhead(screen) { break }
    }

    let rolled = "rolei \(turns) \(turns == 1 ? "vez" : "vezes")", missing = goal.joined(separator: " nem ")
    if let found {
      talk.history.append("\(turns == 0 ? "esperei" : rolled) e achei “\(found.text)”" + (words(found.text) == words(found.label) ? "" : ", em “\(shortName(found.label))”"))
    } else if turns == 0, isAtEnd || problem != nil {
      let isShort = texts.isEmpty && isAtEnd
      talk.history.append(isShort ? [String].atTheEnd : "falhou: rolar até \(texts.isEmpty ? "o fim" : goal.joined(separator: " ou ")).\(problem ?? " A tela não se mexeu")")
      if !isShort { talk.failures += 1 }
    } else if isAtEnd {
      let edge = texts.isEmpty ? screen.edge(direction, since: first).filter { !$0.isEmpty }.map { "“\(shortName($0))”" } : []
      let place = edge.isEmpty ? "" : ". A lista \(direction == .down || direction == .right ? "termina" : "começa") em \(edge.joined(separator: ", "))"
      talk.history.append("rolei até o fim" + (texts.isEmpty ? place : " e não achei \(missing)"))
    } else if followUps.isEmpty {
      talk.history.append(texts.isEmpty ? "\(rolled).\(problem ?? " A lista continua: anote o que importa antes de seguir")" : "\(rolled) e ainda não achei \(missing).\(problem ?? " A lista continua")")
    } else {
      talk.history.append(rolled)
    }
    talk.isGoingWell = turns > 0
    talk.idleLooks = 0
    guard turns > 0 else { return nil }
    if talk.seen.last?.looksLike(first) == true { talk.seen.removeLast() }
    let known = talk.seen.filter { $0.appID == first.appID && $0.windowTitle == first.windowTitle }
    talk.seen.append(Snapshot(appID: first.appID, appName: first.appName, windowTitle: first.windowTitle, elements: trail.rows(without: known)))
    talk.lists.remember(pages, direction)
    return nil
  }

  private func noChangeSeen(_ description: String) -> String { tr("Tentei \(description), mas não vi nada mudar na tela. Era isso mesmo?", "I tried to \(description), but I didn't see anything change on the screen. Was that right?") }

  /// A tela que o passo anterior abriu, assim que o item do próximo aparece nela.
  private func nextScreen(after last: Snapshot, patience: Duration, isEnough: (Snapshot) -> Bool = { _ in false }, isReady: (Snapshot) -> Bool) async throws -> Snapshot {
    let start = ContinuousClock.now
    var screen = try await settledScreen(after: last, patience: patience)
    while !policy.blocks(app: screen.appID), !isReady(screen), .now - start < (isEnough(screen) ? self.patience : self.patience * 3) {
      try await Task.sleep(for: .milliseconds(60))
      screen = try await hands.snapshot()
    }
    return screen
  }

  private func byColor(_ choices: [Step], of heard: Heard, on screen: Snapshot?) async -> Step? {
    guard let screen, !screen.isCut, !choices.isEmpty, !heard.mentionsAnotherKind else { return nil }
    let looks = choices.map { step -> PaintedName? in
      guard case .click(let name) = step, target(name, in: screen.elements) == .missing else { return nil }
      return PaintedName(name)
    }
    guard case let look?? = looks.first, looks.allSatisfy({ $0 == look }), case .click(let name) = choices[0], await hands.canSee() else { return nil }
    if let shape = look.shape { return (try? await hands.shapes(shape)).flatMap(look.only).map { .clickAt(Spot(name: name, area: $0)) } }
    return (try? await hands.painted(screen.clickableRefs)).flatMap(look.only).map { .clickRef($0.ref) }
  }

  /// Uma caixa de marcar que ninguém viu ainda: o clique poderia desmarcar o que você quer marcado.
  private func isUnseenSwitch(_ step: Step, on screen: Snapshot, since plan: Snapshot) -> Bool {
    guard case .click(let label) = step, case .found(let target) = target(label, in: screen.elements) else { return false }
    return ["checkbox", "toggle"].contains(target.role) && !screen.hasKept(target, since: plan)
  }

  /// Entre um texto e um botão com o mesmo nome, é no botão que se clica.
  private func target(_ label: String, in elements: [ScreenElement]) -> TargetMatch {
    let match = labels(saidAs: label).lazy.map { matchTarget($0, in: elements) }.first { $0 != .missing } ?? .missing
    guard case .ambiguous(let same) = match else { return match }
    let controls = same.filter { $0.role != "text" }
    return controls.count == 1 ? .found(controls[0]) : match
  }

  enum Attempt {
    case performed
    /// Foi feito, mas nada mudou à vista.
    case unseen
    case different(String)
    /// A tela não é mais a que o passo supunha. O texto, se houver, conta ao modelo o que mudou.
    case stale(String = "")
    case ended(Outcome)
  }

  struct FrontApp {
    let id: String
    let name: String
  }

  /// expected é o app em que o passo conta que está. Sem conferir, o texto de uma nota cairia na conversa que você abriu
  /// enquanto o modelo pensava.
  func attempt(_ step: Step, on snapshot: Snapshot?, in expected: FrontApp? = nil, restrictions: Restrictions = Restrictions(said: []),
                       isRetry: Bool = false) async throws -> Attempt {
    if step == .stopWatching {
      await companion.stopWatching()
      return .performed
    }
    let app = await hands.frontmostAppID()
    if let expected, expected.id != app, !step.opensApp { return .stale(tr(" O app da frente deixou de ser \(expected.name).", " \(expected.name) is no longer the front app.")) }
    var snapshot = snapshot
    if step.pressesReturn, snapshot?.appID != app, !policy.blocks(app: app) { snapshot = if let now = await hands.peek() { now } else { try await hands.snapshot() } }
    let under = if let place = step.touchedPlace { await hands.name(at: place) } else { "" }
    guard let resolved = resolve(step, on: snapshot, frontmostApp: app, under: under) else { return .stale() }
    if resolved.isSecure { return .ended(.blocked) }
    // O plano pode ter aberto outro app ou trocado de aba depois da leitura, e o Enter dele cairia numa conversa.
    let titles = [snapshot?.appID == app ? snapshot?.windowTitle : nil, expected == nil ? nil : await hands.windowTitle()]
    let title = titles.compactMap(\.self).joined(separator: " ")
    if let forbidden = restrictions.forbids(resolved.judged, enterSends: policy.enterActs(in: app, windowTitle: title)) {
      return .stale(" A pessoa pediu para não \(forbidden). Siga sem isso")
    }
    switch policy.verdict(for: resolved.judged, frontmostApp: app, windowTitle: title, replacing: resolved.replaced, beside: resolved.notices) {
    case .block: return .ended(.blocked)
    case .allow: break
    case .confirm:
      let loss = resolved.replaced.isEmpty ? "" : tr(", no lugar do texto que já está lá", ", replacing the text that's already there")
      let notice = policy.warning(in: resolved.notices).map { tr(" A tela diz: “\(shortName($0))”", " The screen says: “\(shortName($0))”") } ?? ""
      let isFlagged = await flagsOneOfMany(resolved.action, on: snapshot)
      let act = told(resolved.judged, on: snapshot) + loss, marked = isFlagged ? tr(" É o que marquei na tela.", " It's the one I marked on the screen.") : ""
      let isAllowed = await companion.confirm(tr("Posso \(act)?", "May I \(act)?") + marked + notice)
      if isFlagged { try? await hands.perform(.unflag) }
      guard isAllowed else {
        // Esc com a pergunta na tela larga o pedido inteiro. Não é uma recusa.
        try Task.checkCancellation()
        return .ended(.declined)
      }
      guard await hands.frontmostAppID() == app else { return .stale() }
      if let place = step.touchedPlace, await hands.name(at: place) != under { return .ended(.cancelled) }
    }
    try Task.checkCancellation()
    let progress = told(resolved.judged, on: snapshot)
    await companion.tell(progress.prefix(1).uppercased() + progress.dropFirst())
    do {
      try await hands.perform(resolved.action)
      return .performed
    } catch is SecureFieldRefused {
      return .ended(.blocked)
    } catch is UnconfirmedEffect {
      return .unseen
    } catch let error as UnexpectedValue {
      return .different(error.found)
    } catch is ElementGone where !isRetry && snapshot != nil {
      guard let snapshot else { return .stale() }
      let now = try await hands.snapshot()
      let isSame = step.ref.map { now.ref(of: $0, from: snapshot) != nil } ?? true
      guard now.appID == snapshot.appID, isSame else { return .stale(" \(ElementGone().errorDescription ?? "")") }
      let again = step.ref.flatMap { now.ref(of: $0, from: snapshot) }.map(step.pointed) ?? step
      Self.log.notice("a tela foi refeita, e o item foi achado de novo")
      return try await attempt(again, on: now, in: expected, restrictions: restrictions, isRetry: true)
    } catch {
      try Task.checkCancellation()
      return .stale((error as? any LocalizedError)?.errorDescription.map { " \($0)" } ?? "")
    }
  }

  private func flagsOneOfMany(_ action: HandAction, on screen: Snapshot?) async -> Bool {
    guard !isEarly, case .press(let ref, _) = action, let screen, let item = screen.elements.first(where: { $0.ref == ref }),
          screen.elements.count(where: { $0.role == item.role && words($0.label) == words(item.label) }) > 1 else { return false }
    return (try? await hands.perform(.flag(ref))) != nil
  }

  /// judged é o passo com o rótulo real do elemento: é por ele que a trava decide e pergunta, não pelo que foi dito.
  private struct Resolved {
    let action: HandAction
    let judged: Step
    /// O texto que some do campo com este passo.
    var replaced = ""
    var isSecure = false
    /// Os textos perto do botão, que dizem o que um "OK" vai fazer.
    var notices: [String] = []
  }

  /// O texto de um aviso fica a poucos itens do botão dele. Mais longe, já é outro assunto.
  private static let noticeReach = 8
  private static let options: Set = ["radio", "checkbox", "toggle", "item"]
  private static let longestNotice = 30

  private func resolve(_ step: Step, on snapshot: Snapshot?, frontmostApp: String, under: String = "") -> Resolved? {
    let elements = snapshot.flatMap { $0.appID == frontmostApp ? $0.elements : nil } ?? []
    func element(_ ref: Int) -> ScreenElement? { elements.first { $0.ref == ref && $0.isEnabled } }
    func texts(_ elements: some Sequence<ScreenElement>) -> [String] { elements.filter { $0.role == "text" }.map(\.label) }
    func notices(around ref: Int) -> [String] {
      guard let place = elements.firstIndex(where: { $0.ref == ref }) else { return [] }
      return texts(elements[max(0, place - Self.noticeReach)..<min(elements.count, place + Self.noticeReach + 1)])
    }
    switch step {
    case .stop: return nil
    case .openApp(let name): return Resolved(action: .openApp(parser.apps.closest(to: name) ?? name), judged: step)
    case .type(let text): return Resolved(action: .type(text), judged: step)
    case .key(let key):
      return KeyCombo(key).map { _ in Resolved(action: .key(key), judged: step, notices: elements.count > Self.longestNotice ? [] : texts(elements)) }
    case .scroll(let direction): return Resolved(action: .scroll(direction), judged: step)
    case .click(let label):
      guard case .found(let target) = target(label, in: elements) else { return nil }
      return Resolved(action: .press(target.ref), judged: .click(target.label), notices: notices(around: target.ref))
    case .choose(let label):
      // Clicar numa caixa marcada a desmarcaria.
      let options = elements.filter { Self.options.contains($0.role) }, name = labels(saidAs: label).first { name in options.contains { words($0.label) == words(name) } } ?? withoutTail(label)
      guard case .found(let target) = matchTarget(name, in: options), words(target.label) == words(name), target.value != "checked" else { return nil }
      return Resolved(action: .press(target.ref), judged: .click(target.label), notices: notices(around: target.ref))
    case .fillField(let name, let text, let replaces):
      let fields = elements.filter { $0.role == "field" && $0.isEnabled && words($0.label) == words(name) }
      guard fields.count == 1, replaces || fields[0].value.isEmpty else { return nil }
      return resolve(.fill(ref: fields[0].ref, text: text), on: snapshot, frontmostApp: frontmostApp)
    case .clickRef(let ref, let click):
      return element(ref).map { Resolved(action: .press(ref, click), judged: .click($0.label), notices: notices(around: ref)) }
    case .pointRef(let ref, let mark):
      return elements.first { $0.ref == ref }.map { Resolved(action: .point(ref, mark), judged: .pointRef($0.ref, mark)) }
    case .clickAt(let spot):
      // O nome que o modelo deu e o do botão de verdade embaixo do ponto: basta um dos dois ser perigoso.
      return Resolved(action: .clickAt(spot.center, spot.click), judged: .click(spot.fullName(over: under)),
                      notices: elements.count > Self.longestNotice ? [] : texts(elements))
    case .drag(let thing, let goal):
      return Resolved(action: .drag(from: thing.center, to: goal.center), judged: .drag(thing, to: Spot(name: goal.fullName(over: under), area: goal.area)))
    case .pointAt(let spot, let mark): return Resolved(action: .mark(spot.outline, mark), judged: step)
    case .draw(let sketch): return Resolved(action: .draw(sketch), judged: step)
    case .clear: return Resolved(action: .clear, judged: step)
    case .stopWatching: return nil
    case .fill(let ref, let text):
      return element(ref).map { Resolved(action: .fill(ref: ref, text: text), judged: step, replaced: $0.value, isSecure: $0.isSecure) }
    }
  }
}

private extension Step {
  var isClick: Bool {
    switch self {
    case .click, .choose, .clickRef, .clickAt: true
    default: false
    }
  }

  /// Se o item é achado pelo nome na tela que estiver aberta.
  var isByName: Bool {
    switch self {
    case .click, .fillField: true
    default: false
    }
  }

  func names(any texts: [String]) -> Bool {
    switch self {
    case .click(let name), .fillField(let name, _, _): texts.contains { name.mentions($0) || $0.mentions(name) }
    default: false
    }
  }

  /// O número do item, que só vale na tela em que o plano foi feito.
  var ref: Int? {
    switch self {
    case .clickRef(let ref, _), .pointRef(let ref, _), .fill(let ref, _): ref
    default: nil
    }
  }

  func pointed(at ref: Int) -> Step {
    switch self {
    case .clickRef(_, let click): .clickRef(ref, click)
    case .pointRef(_, let mark): .pointRef(ref, mark)
    case .fill(_, let text): .fill(ref: ref, text: text)
    default: self
    }
  }

  /// Se depois dele a página pode ser outra. Marcar uma opção ou preencher um campo não troca de página.
  func mayMove(_ screen: Snapshot?) -> Bool {
    switch self {
    case .key, .openApp: true
    case .clickRef(let ref, _): !["radio", "checkbox", "toggle", "field", "slider"].contains(screen?.elements.first { $0.ref == ref }?.role)
    case .click, .clickAt, .drag: true
    default: false
    }
  }

  /// Só dá para conferir pela foto se deu certo.
  var usesPhoto: Bool { touchedPlace != nil }

  /// O ponto da tela em que algo acontece.
  var touchedPlace: CGPoint? {
    switch self {
    case .clickAt(let spot), .drag(_, let spot): spot.center
    default: nil
    }
  }
}

private extension Spot {
  func fullName(over under: String) -> String {
    [name, words(name).contains(words(under)) ? "" : under].filter { !$0.isEmpty }.joined(separator: ", ")
  }
}

private func describe(_ step: Step, on snapshot: Snapshot?) -> String { Language.$here.withValue(.portuguese) { told(step, on: snapshot) } }

private func told(_ step: Step, on snapshot: Snapshot?) -> String {
  func label(_ ref: Int) -> String { snapshot?.elements.first { $0.ref == ref }?.label ?? tr("elemento \(ref)", "item \(ref)") }
  return switch step {
  case .openApp(let name): tr("abrir \(name)", "open \(name)")
  case .click(let label): label.isEmpty ? tr("clicar num botão sem nome", "click a button with no name") : tr("clicar em “\(shortName(label))”", "click “\(shortName(label))”")
  case .choose(let label): told(.click(label), on: nil)
  case .fillField(let name, let text, _): filling(snapshot?.elements.first { words($0.label) == words(name) }?.label ?? name, with: text)
  case .clickRef(let ref, _): told(.click(label(ref)), on: nil)
  case .clickAt(let spot): told(.click(spot.name), on: nil)
  case .pointAt(let spot, _): tr("mostrar “\(shortName(spot.name))”", "show “\(shortName(spot.name))”")
  case .draw(let sketch): tr("desenhar", "draw") + (sketch.note.isEmpty ? "" : " “\(shortName(sketch.note))”")
  case .clear: tr("limpar os desenhos", "clear the drawings")
  case .stopWatching: tr("parar de olhar", "stop watching")
  case .drag(let thing, let goal): tr("arrastar “\(shortName(thing.name))” até “\(shortName(goal.name))”", "drag “\(shortName(thing.name))” to “\(shortName(goal.name))”")
  case .pointRef(let ref, _): tr("mostrar “\(shortName(label(ref)))”", "show “\(shortName(label(ref)))”")
  case .fill(let ref, let text): filling(shortName(label(ref)), with: text)
  case .type(let text): tr("digitar “\(text)”", "type “\(text)”")
  case .key(let key): tr("apertar \(key)", "press \(key)")
  case .scroll(let direction): tr("rolar para \(direction.name)", "scroll \(direction.rawValue)")
  case .stop: tr("parar", "stop")
  }
}

private func filling(_ name: String, with text: String) -> String { tr("preencher “\(name)” com “\(text)”", "fill “\(name)” with “\(text)”") }

private extension ScrollDirection {
  var name: String {
    switch self {
    case .up: "cima"
    case .down: "baixo"
    case .left: "a esquerda"
    case .right: "a direita"
    }
  }
}

private extension String {
  /// Na pausa, o reconhecedor fecha o texto com um ponto que a frase ainda pode desmentir.
  var withoutLastPoint: String { last == "." ? String(dropLast()) : self }
}
