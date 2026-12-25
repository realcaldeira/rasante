import Foundation
import os

/// heard: o que está sendo ouvido. working: o que foi ouvido e, na última linha, o que está sendo feito. done: acabou.
public enum CaptionKind: Sendable { case heard, working, done }

/// Onde a conversa aparece. No app, é a janelinha.
@MainActor public protocol Display: AnyObject {
  var isAsking: Bool { get }
  var isTyping: Bool { get }
  func show(_ text: String, hidingAfter delay: Duration?)
  /// O que vai sendo ouvido e feito. Dá para desligar, ao contrário dos avisos.
  func caption(_ text: String, _ kind: CaptionKind, hidingAfter delay: Duration?)
  func ask(_ question: String) async -> Bool
  func answerQuestion(_ isAccepted: Bool)
  /// O sinal de que uma foto da tela foi para o modelo. Aparece sempre.
  func flash()
  /// O que se estava esperando aconteceu, e a pessoa pode estar longe da tela.
  func alert(_ text: String)
  /// O que está sendo vigiado agora. Vazio quando não há nada.
  func watching(_ goals: [String])
  /// Começou outro pedido, ou outro passo: o que for marcado agora toma o lugar do que estava.
  func turnPage()
  func repeatQuestion(_ question: String)
}

extension Display {
  public func caption(_ text: String, _ kind: CaptionKind, hidingAfter delay: Duration?) { show(text, hidingAfter: delay) }
  public func flash() {}
  public func alert(_ text: String) { show(text, hidingAfter: .seconds(20)) }
  public func watching(_ goals: [String]) {}
  public func turnPage() {}
  public func repeatQuestion(_ question: String) {}
}

/// Transforma o que você vai falando em pedidos, um de cada vez, e adianta o que dá com a frase ainda no meio.
@MainActor public final class Conversation: Companion {
  private static let log = Logger(subsystem: "local.rasante", category: "pedido")
  /// Ninguém lê a pergunta e começa a responder antes disto: um "sim" mais cedo era para outra pessoa.
  private static let quickestReply = Duration.milliseconds(300)

  /// As mãos pararam: o pedido acabou ou há uma pergunta na tela.
  public var onRest: () -> Void = {}
  /// Com a escuta ligada, dá para responder falando.
  public var isListening = false

  /// Se só atende quem começa pelo nome.
  public var needsName: () -> Bool = { false }

  /// O que dá para clicar e preencher na tela, na última leitura. Vazio se não se sabe.
  public var labels: () -> [String] = { [] }
  public var corrections: () -> [LabelCorrection] = { [] }
  public var routines: () -> [Routine] = { [] }
  public var onLocalStep: (String) -> Void = { _ in }
  public var onMeasure: (Measure) -> Void = { _ in }
  public var onMoment: (Moment) -> Void = { _ in }

  private let parser: ReflexParser
  private let hands: any Hands
  private let brain: any Brain
  private let display: any Display
  private let patience: Duration
  private let answerLimit: Duration
  /// Depois de atender, por quanto tempo não é preciso repetir o nome.
  private let attention: Duration
  private var attentiveUntil = ContinuousClock.now
  private lazy var engine = Engine(parser: parser, hands: hands, brain: brain, companion: self, patience: patience)

  private var voiceSince = ContinuousClock.now
  private var askedAt = ContinuousClock.now
  private var activeQuestion = "" { didSet { onMoment(moment) } }
  /// O que já foi adiantado da frase que ainda está sendo dita.
  private var headStart: Engine.HeadStart?
  /// O que está sendo feito dela agora, para a legenda.
  private var doing: String?
  private var hearing = ""
  private var early: Engine.EarlyRequest?
  private var waiting: [Request] = []
  private var running: Task<Void, Never>? { didSet { onMoment(moment) } }
  /// O pedido que está sendo feito, como foi ouvido.
  private var current = ""
  /// Só existe enquanto o modelo cuida do pedido: o que você disser entra nele.
  private var followUps: FollowUps?
  private var isPausedByGuess = false
  private var trace = Trace(mode: .voice)
  private var recent: [(text: String, at: ContinuousClock.Instant)] = []
  private static let memory = Duration.seconds(180)
  private static let mostRemembered = 5
  /// O pedido que ficou esperando uma resposta sua.
  private var openQuestion: OpenQuestion?
  /// O que está sendo vigiado, do mais antigo ao mais novo.
  private var watches: [(id: UUID, watch: Watch, work: Task<Void, Never>)] = []
  private static let mostWatches = 3

  private var openText: (said: Heard, at: ContinuousClock.Instant)?
  private let breath: Duration

  private struct Request {
    let heard: Heard
    var goesOn = false
    var written = false
    var headStart: Engine.HeadStart?
    var early: Engine.EarlyRequest?
    var trace: Trace?
  }

  public init(parser: ReflexParser, hands: any Hands, brain: any Brain, display: any Display,
              patience: Duration = .milliseconds(600), answerLimit: Duration = OpenQuestion.lifetime, attention: Duration = .seconds(10), breath: Duration = .milliseconds(1500)) {
    self.parser = parser
    self.hands = hands
    self.brain = brain
    self.display = display
    self.patience = patience
    self.answerLimit = answerLimit
    self.attention = attention
    self.breath = breath
  }

  /// Adiantar algo só faz sentido se a frase vai virar um pedido novo.
  private var isFree: Bool { running == nil && !isWaitingForAnswer && !display.isAsking && !display.isTyping }
  public var isWorking: Bool { running != nil }
  private var moment: Moment { activeQuestion.isEmpty ? isWorking ? .working : .idle : .asking }
  private var isWaitingForAnswer: Bool { openQuestion?.isOpen() ?? false }

  /// Conversa na sala não aparece na tela nem vai para o modelo. Com um pedido em andamento, o que se diz é sobre ele.
  private func isForMe(_ heard: Heard) -> Bool {
    !needsName() || heard.isCalled || running != nil || isWaitingForAnswer || display.isAsking || voiceSince < attentiveUntil
      || parser.commands(in: heard).contains(.stop)
  }

  public func voiceBegan() {
    voiceSince = .now
    trace = Trace(mode: .voice)
  }

  public func preview(_ heard: Heard) {
    guard isForMe(heard) else { return }
    trace.heard()
    if let followUps, !followUps.isPaused, Control.mayBePausing(heard) || isStop(heard) {
      isPausedByGuess = true
      return followUps.hold()
    }
    hearing = heard.readings.first?.text ?? ""
    showHearing()
    advance(with: goingOn(heard) ?? heard)
  }

  private func goingOn(_ heard: Heard) -> Heard? {
    guard isFree, let openText, voiceSince - openText.at < breath else { return nil }
    guard !isStop(heard), !soundsLikeStop(heard), Control(heard) == nil, spokenAnswer(heard) == nil, Routine.trigger(heard) == nil else { return nil }
    return parser.joined(openText.said, heard)
  }

  private func showHearing() {
    if let doing { display.caption("\(hearing)\n\(doing)…", .working, hidingAfter: .seconds(4)) } else { display.caption(hearing, .heard, hidingAfter: .seconds(4)) }
  }

  /// Faz os pedidos que já fecharam, com a frase ainda no meio.
  private func advance(with heard: Heard, hasPaused: Bool = false) {
    guard isFree, Routine.trigger(heard) == nil else { return }
    let next = Trace.$current.withValue(trace) {
      engine.headStart(on: heard, continuing: headStart, early: early, hasPaused: hasPaused, recent: remembered)
    }
    guard let next, next !== headStart else { return }
    headStart = next
    early = nil
    Task { [weak self] in
      await next.finished()
      if let self, headStart === next, running == nil { onRest() }
    }
  }

  /// A frase parece ter acabado: digita o que foi ditado e pede o plano do resto, sem agir ainda. Se ela continuar, este
  /// pedido só serve para o pedaço que fechou.
  public func mayHaveEnded(_ heard: Heard) {
    guard isFree, isForMe(heard), spokenAnswer(heard) == nil, Routine.trigger(heard) == nil else { return }
    let whole = goingOn(heard), heard = whole ?? heard
    advance(with: heard, hasPaused: true)
    let visible = labels()
    if headStart == nil && (parser.recoveredLabel(heard, among: visible) != nil || heard.readings.contains(where: { reading in
      guard case .click(let name) = parser.parse(reading.text) else { return false }
      return corrections().contains { words($0.spoken) == words(name) }
    })) { return }
    let request = headStart == nil ? parser.visualReading(heard, labels: visible) : heard
    early = Trace.$current.withValue(trace) { engine.anticipate(request, after: headStart, recent: whole == nil ? remembered : remembered.dropLast(), labels: visible) }
  }

  private func dropGuess() {
    if isPausedByGuess { followUps?.resume() }
    isPausedByGuess = false
  }

  public func ended(_ heard: Heard, after silence: Duration = .zero) {
    if Control(heard) == nil { dropGuess() } else { isPausedByGuess = false }
    let whole = goingOn(heard), request = Request(heard: whole ?? heard, goesOn: whole != nil, headStart: headStart, early: early, trace: trace)
    trace.begin(after: silence)
    trace = Trace(mode: .voice)
    headStart = nil
    early = nil
    doing = nil
    guard isForMe(heard) else { return }
    if display.isAsking {
      if !display.isTyping || spokenAnswer(heard) == false { reply(heard) }
      return
    }
    openText = parser.openText(in: request.heard).map { ($0, .now) }
    // Quem está escrevendo não está falando com o Rasante. Só "para" vale sempre.
    if !display.isTyping || parser.commands(in: heard).contains(.stop) { handle(request) }
  }

  /// Só o nome, sem pedido nenhum.
  public func called() {
    attentiveUntil = .now + attention
    if isFree { display.show(tr("Pode falar.", "Go ahead, I'm listening."), hidingAfter: .seconds(2)) }
  }

  public func wrote(_ text: String) {
    let trace = Trace(mode: .text)
    trace.begin()
    handle(Request(heard: Heard(text), written: true, trace: trace))
  }

  /// Era barulho, ou você desistiu da frase no meio.
  public func forget() {
    dropGuess()
    headStart?.cancel()
    headStart = nil
    early = nil
    doing = nil
  }

  public func interrupt() {
    waiting.removeAll()
    // O que você disser daqui em diante é outro pedido, mesmo que este ainda esteja parando.
    followUps = nil
    openQuestion = nil
    openText = nil
    forget()
    running?.cancel()
    display.answerQuestion(false)
  }

  /// Na dúvida, não: qualquer "não" ou "para" recusa.
  private func reply(_ heard: Heard) {
    let isRefusal = heard.readings.contains(where: \.hasNo) || isStop(heard)
    let answer = isRefusal ? false : spokenAnswer(heard, to: activeQuestion)
    if answer == false || answer == true && voiceSince - askedAt > Self.quickestReply {
      display.answerQuestion(answer == true)
    } else if !activeQuestion.isEmpty {
      display.repeatQuestion(tr("Não entendi. \(activeQuestion) Diga “sim, pode” ou “não”.", "I didn't get that. \(activeQuestion) Say “yes, go ahead” or “no”."))
    }
  }

  private func isStop(_ heard: Heard) -> Bool { parser.commands(in: heard).contains(.stop) || isWorking && soundsLikeStop(heard) }

  private func handle(_ request: Request) {
    if request.written ? parser.commands(in: request.heard).contains(.stop) : isStop(request.heard) {
      if running == nil, headStart == nil, !isWaitingForAnswer, !watches.isEmpty {
        forgetWatches()
        display.show(tr("Parei de olhar.", "I stopped watching."), hidingAfter: .seconds(2))
      }
      return interrupt()
    }
    if let control = Control(request.heard) {
      if let followUps { return control == .pause ? followUps.pause() : followUps.resume() }
      if control == .pause, running != nil { return interrupt() }
      if control == .pause, !Control.isForThePlayer(request.heard) { return }
    }
    // Um "sim" solto, sem pergunta, é conversa.
    if spokenAnswer(request.heard) != nil, !isWaitingForAnswer { return }
    if let followUps {
      followUps.add(request.heard)
      current += " · \(request.heard.readings.first?.text ?? "")"
      return followUps.isPaused ? showPaused() : tell(tr("Ajustando", "Adjusting"))
    }
    enqueue(request)
  }

  private func enqueue(_ request: Request) {
    waiting.append(request)
    if running == nil { running = Task { await runWaiting() } }
  }

  private func runWaiting() async {
    while !waiting.isEmpty, !Task.isCancelled {
      let request = waiting.removeFirst(), trace = request.trace ?? Trace(mode: .voice)
      if request.trace == nil { trace.begin() }
      if let trigger = Routine.trigger(request.heard) {
        request.headStart?.cancel()
        openQuestion = nil
        current = request.heard.readings.first?.text ?? ""
        let saved = routines().filter { $0.key == trigger }
        var result = Outcome.failed(tr("Não reconheci a rotina. Confira o nome nos ajustes.", "I didn't recognize that routine. Check its name in the settings."))
        if saved.count == 1, let routine = saved.first, !trigger.isEmpty {
          result = await Trace.$current.withValue(trace) { await engine.runRoutine(routine) }
        }
        onMeasure(trace.finish(result))
        onRest()
        report(result, of: request.heard)
        attentiveUntil = .now + attention
        remember(result)
        continue
      }
      let raw = parser.request(request.heard, after: openQuestion)
      let canCorrect = !request.written && request.headStart == nil && openQuestion == nil
      let heard = canCorrect ? parser.visualReading(raw, labels: labels()) : raw
      openQuestion = nil
      if request.goesOn { _ = recent.popLast() }
      current = request.heard.readings.first?.text ?? ""
      display.caption(current, .heard, hidingAfter: nil)
      display.turnPage()
      let start = ContinuousClock.now
      let followUps = FollowUps()
      let isChase = parser.endsInAChase(heard)
      if isChase || parser.needsModel(heard, labels: labels()) { self.followUps = followUps }
      let visible = labels()
      let unmatched = !visible.isEmpty && heard.readings.allSatisfy { reading in
        guard case .click(let label) = parser.parse(reading.text) else { return false }
        return !visible.contains { words($0) == words(label) }
      }
      let needsCorrection = !isChase && (parser.recoveredLabel(heard, among: visible) != nil || unmatched && !parser.needsEyes(heard))
      let (outcome, correction) = await Trace.$current.withValue(trace) {
        let correction = canCorrect && needsCorrection ? await engine.correctedClick(heard, early: request.early, corrections: corrections()) : nil
        if let correction { return (correction, correction as Outcome?) }
        return (await engine.run(heard, after: request.headStart, early: request.early, recent: remembered, followUps: followUps), nil)
      }
      onMeasure(trace.finish(outcome))
      self.followUps = nil
      // O que foi dito no último instante, tarde demais para entrar neste pedido, vira o próximo.
      if !Task.isCancelled { waiting.insert(contentsOf: followUps.take().map { Request(heard: $0) }, at: 0) }
      onRest()
      Self.log.notice("\(outcome.kind, privacy: .public) em \((.now - start).formatted(.units(allowed: [.milliseconds])), privacy: .public)")
      report(outcome, of: heard)
      if case .done = outcome, correction == nil, !Task.isCancelled,
         let command = heard.readings.first?.text, parser.sequence(in: command).isEmpty {
        parser.parse(command).flatMap { Self.localStep(for: $0, said: command) }.map(onLocalStep)
      }
      attentiveUntil = outcome == .ignored ? .now : .now + attention
      remember(outcome)
    }
    running = nil
    if !waiting.isEmpty { running = Task { await runWaiting() } }
  }

  /// Quem cala não consente: sem resposta a tempo, um "sim" dito mais tarde, numa conversa, não vale.
  public func confirm(_ question: String) async -> Bool {
    // Interrompido um instante antes, o pedido não pergunta mais nada.
    if Task.isCancelled { return false }
    onRest()
    let expiry = Task { [display, answerLimit] in
      try await Task.sleep(for: answerLimit)
      // Respondida neste mesmo instante: este "não" cairia na pergunta seguinte.
      try Task.checkCancellation()
      display.answerQuestion(false)
    }
    activeQuestion = question
    defer { expiry.cancel(); activeQuestion = "" }
    askedAt = .now
    let answer = await display.ask(isListening ? tr("\(question) Diga “sim, pode” ou “não”.", "\(question) Say “yes, go ahead” or “no”.") : question)
    Self.log.notice("pergunta respondida em \((.now - self.askedAt).formatted(.units(allowed: [.milliseconds])), privacy: .public): \(answer, privacy: .public)")
    return answer
  }

  private var remembered: [String] { recent.filter { .now - $0.at < Self.memory }.map(\.text) }

  static func localStep(for step: Step, said command: String) -> String? {
    switch step {
    case .openApp(let name): tr("Abre \(name)", "Open \(name)")
    case .scroll: command
    default: nil
    }
  }

  private func remember(_ outcome: Outcome) {
    let ending: String? = switch outcome {
    case .done(let summary): summary.isEmpty ? "feito" : summary
    case .asked(let question): "perguntei: \(question)"
    case .declined: "a pessoa não deixou"
    case .failed: "não deu certo"
    case .cancelled: "a pessoa interrompeu"
    case .ignored, .blocked: nil
    case .watching(let watch): "fiquei de avisar quando \(watch.goal)"
    }
    guard let ending else { return }
    recent = (recent + [("“\(tamed(current))” → \(tamed(ending))", .now)]).suffix(Self.mostRemembered)
  }

  /// Embaixo do que foi ouvido, para dar para ver na hora se ele entendeu errado.
  public func tell(_ progress: String) {
    if running != nil { return display.caption("\(current)\n\(progress)…", .working, hidingAfter: nil) }
    guard headStart != nil else { return }
    doing = progress
    showHearing()
  }

  public func saw() { display.flash() }

  public func paused() {
    onRest()
    showPaused()
  }

  private func showPaused() { display.caption(tr("\(current)\nPausado. Diga “continua” ou “para”.", "\(current)\nPaused. Say “continue” or “stop”."), .working, hidingAfter: nil) }

  public func stopWatching() { forgetWatches() }

  /// Para tudo que está sendo vigiado.
  public func forgetWatches() {
    watches.forEach { $0.work.cancel() }
    watches = []
    display.watching([])
  }

  public func yourTurn() {
    // A mão da pessoa no mouse agora faz parte.
    onRest()
    tell(tr("Sua vez. Eu espero", "Your turn. I'll wait"))
    display.turnPage()
  }

  /// Vigiar não ocupa: outros pedidos seguem enquanto isso.
  private func begin(_ watch: Watch) {
    if watches.count == Self.mostWatches { watches.removeFirst().work.cancel() }
    let id = UUID(), engine = engine
    watches.append((id, watch, Task { [weak self] in
      let ending = await engine.keepWatch(watch)
      if !Task.isCancelled { self?.end(id, ending) }
    }))
    display.watching(watches.map(\.watch.goal))
    display.show(tr("De olho. Aviso quando \(watch.goal).", "Watching. I'll tell you when \(watch.goal)."), hidingAfter: .seconds(4))
  }

  private func end(_ id: UUID, _ ending: WatchEnding) {
    guard let place = watches.firstIndex(where: { $0.id == id }) else { return }
    let watch = watches.remove(at: place).watch
    display.watching(watches.map(\.watch.goal))
    switch ending {
    case .happened(let news):
      display.alert(news)
      if !watch.then.isEmpty { enqueue(Request(heard: Heard(watch.then))) }
    case .failed(let reason): display.alert(tr("Parei de olhar. \(reason)", "I stopped watching. \(reason)"))
    case .expired: display.alert(tr("Parei de olhar: passaram duas horas sem \(watch.goal).", "I stopped watching: two hours went by without \(watch.goal)."))
    case .stopped: break
    }
  }

  /// O tempo de ler a resposta.
  private static func readingTime(_ text: String) -> Duration { .milliseconds(max(4000, text.count * 70)) }

  private func report(_ outcome: Outcome, of request: Heard) {
    switch outcome {
    case .done(""): display.caption(tr("Feito.", "Done."), .done, hidingAfter: .seconds(1))
    case .done(let summary): display.show(summary, hidingAfter: Self.readingTime(summary))
    case .asked(let question):
      // Com a caixa de escrever aberta, a pergunta não aparece, e o que você escreve ali é outro assunto.
      if !display.isTyping { openQuestion = OpenQuestion(question, about: request) }
      display.show(question, hidingAfter: OpenQuestion.lifetime)
    case .ignored: display.caption(tr("Não era comigo.", "That wasn't for me."), .done, hidingAfter: .seconds(1))
    case .declined: display.caption(tr("Certo, não fiz.", "OK, I didn't do it."), .done, hidingAfter: .seconds(2))
    case .blocked: display.show(tr("Nisso eu não mexo: envolve senha.", "I don't touch that: it involves a password."), hidingAfter: .seconds(4))
    case .cancelled: display.caption(tr("Parei.", "Stopped."), .done, hidingAfter: .seconds(1))
    case .failed(let reason): display.show(reason, hidingAfter: .seconds(8))
    case .watching(let watch): begin(watch)
    }
  }
}
