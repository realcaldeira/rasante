import AppKit
import os
import RasanteCore
import SwiftUI

/// Recebe o teclado só enquanto você escreve nela, e pode ficar um pouco para fora da tela: a borda é transparente.
private final class BubblePanel: NSPanel {
  var acceptsTyping = false
  override var canBecomeKey: Bool { acceptsTyping }
  override func constrainFrameRect(_ frame: NSRect, to screen: NSScreen?) -> NSRect { frame }
}

/// O primeiro clique já vale, mesmo com outro app em uso.
private final class BubbleView: NSHostingView<CaptionStage> {
  override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
}

/// A legenda do que foi ouvido, que também recebe pedidos escritos e pede confirmação. O app em uso continua sendo o seu: ela
/// fica onde não há texto e só recebe cliques quando pergunta algo. Com a tela cheia de texto, vai para a barra do topo.
@MainActor final class Bubble: NSObject, NSTextFieldDelegate, Display {
  private static let log = Logger(subsystem: "local.rasante", category: "legenda")
  private static let stage = CGSize(width: 560, height: 420)
  /// A troca de canto é uma saída e uma entrada: atravessar a tela chamaria a atenção.
  private static let leaving = Duration.milliseconds(140)

  let panel: NSPanel
  private let bubblePanel = BubblePanel(contentRect: NSRect(origin: .zero, size: stage), styleMask: [.nonactivatingPanel, .borderless], backing: .buffered, defer: false)
  private let model = CaptionModel()
  private let ruler = NSHostingController(rootView: CaptionCard(caption: Caption()))
  private var answer: CheckedContinuation<Bool, Never>?
  private var questionID = 0
  private var typed: CheckedContinuation<String?, Never>?
  private var hiding: Task<Void, Never>?
  private var moving: Task<Void, Never>?

  /// No meio, embaixo, para as instruções dos testes.
  private let isProminent: Bool
  /// Espaço para a frase crescer sem a legenda ter de mudar de lugar.
  private static let room = CGSize(width: 480, height: 140)
  /// A folga em volta dos textos, para nem a sombra encostar neles.
  private static let gap = 8.0
  /// Depois disto a tela pode ser outra.
  private static let freshness = Duration.milliseconds(1500)

  /// Diz onde há texto na tela, contado de cima para baixo. Sem isto, a tela conta como vazia.
  var readTexts: (@Sendable () async -> [TextLayer])?
  /// O que vai para a barra do topo quando não há espaço livre. nil quando a legenda coube, ou saiu.
  var onBar: (Caption?) -> Void = { _ in }
  /// Uma foto da tela foi para a IA.
  var onFlash: () -> Void = {}
  var onWatching: ([String]) -> Void = { _ in }
  var onPage: () -> Void = {}
  /// O que está desenhado por cima da tela, contado de cima para baixo.
  var drawn: () -> [CGRect] = { [] }
  var ring: () -> Void = { NSSound(named: "Glass")?.play() }
  /// nil enquanto não se sabe.
  private var layers: [TextLayer]? { didSet { map = nil } }
  private var seenAt: ContinuousClock.Instant?
  private var looking: Task<Void, Never>?
  private var mustLook = false
  /// Onde o Rasante vai clicar.
  private var target: CGRect? { didSet { map = nil } }
  private var map: (screen: CGRect, texts: TextMap)?
  private(set) var isInBar = false

  /// Onde o cartão está, ou para onde está indo.
  private(set) var cardFrame = CGRect.zero
  private(set) var isShown = false
  /// Falso também durante a troca de canto.
  var isCardVisible: Bool { model.isShown }
  var showsCaptions: () -> Bool = { true }
  var isTyping: Bool { typed != nil }
  var isAsking: Bool { answer != nil }

  init(isProminent: Bool = false, level: VoiceLevel = VoiceLevel()) {
    self.isProminent = isProminent
    panel = bubblePanel
    super.init()
    model.level = level
    model.onAnswer = { [weak self] in self?.resolve($0) }
    model.field.font = .systemFont(ofSize: 17)
    model.field.isBordered = false
    model.field.drawsBackground = false
    model.field.focusRingType = .none
    model.field.textColor = .white
    model.field.appearance = NSAppearance(named: .darkAqua)
    model.field.delegate = self
    let view = BubbleView(rootView: CaptionStage(model: model))
    view.sizingOptions = []
    view.safeAreaRegions = []
    panel.contentView = view
    panel.level = .statusBar
    panel.isOpaque = false
    panel.backgroundColor = .clear
    panel.hasShadow = false
    panel.hidesOnDeactivate = false
    panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
  }

  func flash() { onFlash() }
  func watching(_ goals: [String]) { onWatching(goals) }
  func turnPage() { onPage() }

  /// Com som, porque você pode estar longe da tela. Não atropela uma pergunta nem o que você escreve, mas também não se perde.
  func alert(_ text: String) {
    Task {
      while isAsking || isTyping { try? await Task.sleep(for: .milliseconds(200)) }
      ring()
      show(text, hidingAfter: .seconds(20))
    }
  }

  /// Os desenhos mudaram de lugar.
  func drawingsChanged() {
    map = nil
    if isShown, !isTyping { settle() }
  }

  /// Onde o Rasante vai clicar agora.
  func avoid(_ point: CGPoint) {
    avoid(CGRect(x: point.x, y: point.y, width: 0, height: 0).insetBy(dx: -60, dy: -40))
  }

  /// O que está sendo mostrado agora, ou onde vai ser o clique.
  func avoid(_ area: CGRect) {
    target = area
    mustLook = true
    if isShown, !isTyping { settle() }
  }

  /// Procura onde há texto, e continua olhando enquanto a legenda estiver à vista: a página rola, a janela muda.
  func lookAround() {
    guard !isProminent, looking == nil, let readTexts else { return }
    looking = Task { [weak self] in
      while true {
        let start = ContinuousClock.now
        let late = Task { [weak self] in
          try? await Task.sleep(for: .milliseconds(800))
          if !Task.isCancelled { self?.giveUpWaiting() }
        }
        let found = await readTexts()
        late.cancel()
        self?.learn(found)
        // Ler custa trabalho ao app em uso, então a pausa cresce com a demora.
        let end = ContinuousClock.now, pause = min(max(.milliseconds(500), (end - start) * 4), .seconds(1))
        while let self, .now - end < (mustLook ? .milliseconds(150) : pause) { try? await Task.sleep(for: .milliseconds(30)) }
        guard let self, isShown else { break }
      }
      self?.looking = nil
    }
  }

  private func learn(_ found: [TextLayer]) {
    layers = found
    seenAt = .now
    mustLook = false
    // Quem está escrevendo não pode ver a caixa fugir, mas ela precisa ter aparecido.
    if isShown, !isTyping || !model.isShown && moving == nil { settle() }
  }

  /// Um app travado não pode segurar a legenda: sem saber, a tela conta como cheia.
  private func giveUpWaiting() {
    guard layers == nil, let screen = area() else { return }
    learn([TextLayer(frame: flipped(screen), texts: [flipped(screen)])])
  }

  /// Você começou a digitar: a legenda sai da frente. Uma pergunta fica.
  func stepAside() {
    if !isAsking, !isTyping { hide() }
  }

  private func flipped(_ area: CGRect) -> CGRect {
    CGRect(x: area.minX, y: (NSScreen.screens.first?.frame.maxY ?? 0) - area.maxY, width: area.width, height: area.height)
  }

  /// A tela em uso, a que tem o teclado. Muda sozinha quando você passa para a outra.
  var area: () -> CGRect? = { NSScreen.main?.visibleFrame }

  private func texts(on screen: CGRect) -> TextMap {
    if let map, map.screen == screen { return map.texts }
    let aim = ([target].compactMap(\.self) + drawn()).map { TextLayer(frame: flipped($0), texts: [flipped($0)]) }
    let seen = (layers ?? []).map { TextLayer(frame: flipped($0.frame), texts: $0.texts.map { flipped($0).insetBy(dx: -Self.gap, dy: -Self.gap) }) }
    let texts = TextMap(screen: screen, layers: aim + seen)
    map = (screen, texts)
    return texts
  }

  /// O lugar da legenda e o canto em que ela se apoia, para crescer sem se mexer. nil quando cobriria algum texto.
  private func place(for size: CGSize, on screen: CGRect) -> (frame: CGRect, corner: Alignment)? {
    if isProminent { return (CGRect(x: screen.midX - size.width / 2, y: screen.minY + 48, width: size.width, height: size.height), .bottom) }
    if readTexts != nil, layers == nil { return nil }
    let texts = texts(on: screen)
    if model.isShown || moving != nil {
      let same = anchored(size, in: cardFrame, at: model.corner)
      if texts.isFree(same) { return (same, model.corner) }
    }
    let room = CGSize(width: max(size.width, Self.room.width), height: max(size.height, Self.room.height))
    guard let area = texts.place(room) ?? (isInBar ? nil : texts.place(size)) ?? (mustAppear(on: screen) ? texts.leastCovered(size) : nil) else { return nil }
    let isRight = area.midX > screen.midX, isTop = area.midY > screen.midY
    let corner: Alignment = isTop ? (isRight ? .topTrailing : .topLeading) : (isRight ? .bottomTrailing : .bottomLeading)
    return (anchored(size, in: area, at: corner), corner)
  }

  /// Sem a sua resposta nada anda, então uma pergunta aparece de qualquer jeito. Um recado também, quando não há topo onde pôr.
  private func mustAppear(on screen: CGRect) -> Bool { model.caption.needsYou || model.caption.look == .notice && !hasBar(on: screen) }

  /// Num app em tela cheia, ou com a barra em modo de esconder, não há topo: as janelas vão até a borda da tela.
  private func hasBar(on screen: CGRect) -> Bool {
    guard let whole = NSScreen.screens.first(where: { $0.visibleFrame == screen })?.frame else { return true }
    return whole.maxY > screen.maxY && !(layers ?? []).contains { flipped($0.frame).contains(whole) }
  }

  private func anchored(_ size: CGSize, in area: CGRect, at corner: Alignment) -> CGRect {
    CGRect(x: corner.horizontal == .trailing ? area.maxX - size.width : area.minX, y: corner.vertical == .top ? area.maxY - size.height : area.minY,
           width: size.width, height: size.height)
  }

  /// Leva o cartão para o lugar certo. Se só o tamanho mudou, o canto fica parado e o cartão cresce dali.
  private func settle() {
    guard let screen = area() else { return }
    let old = (corner: model.corner, stage: panel.frame), wasVisible = model.isShown || moving != nil
    ruler.rootView = CaptionCard(caption: model.caption)
    let found = place(for: ruler.sizeThatFits(in: Self.stage), on: screen)
    let wasInBar = isInBar
    isInBar = found == nil && layers != nil
    if isInBar != wasInBar { Self.log.notice("legenda \(self.isInBar ? "no topo, sem espaço livre" : "na tela", privacy: .public)") }
    onBar(isInBar ? model.caption : nil)
    guard let (frame: card, corner) = found else {
      moving?.cancel()
      moving = nil
      model.isShown = false
      return
    }
    cardFrame = card
    let margin = CaptionStage.margin, stage = Self.stage
    let x = isProminent ? card.midX - stage.width / 2 : corner.horizontal == .trailing ? card.maxX + margin - stage.width : card.minX - margin
    let y = corner.vertical == .top ? card.maxY + margin - stage.height : card.minY - margin
    let frame = CGRect(origin: CGPoint(x: x, y: y), size: stage)
    moving?.cancel()
    moving = nil
    guard wasVisible, corner != old.corner || frame != old.stage else {
      model.isShown = isShown
      model.corner = corner
      panel.setFrame(frame, display: true)
      return
    }
    model.isShown = false
    moving = Task { [weak self] in
      try? await Task.sleep(for: Self.leaving)
      guard !Task.isCancelled, let self else { return }
      model.corner = corner
      panel.setFrame(frame, display: true)
      model.isShown = isShown
      moving = nil
    }
  }

  func caption(_ text: String, _ kind: CaptionKind, hidingAfter delay: Duration?) {
    guard showsCaptions() else { return }
    let lines = text.split(separator: "\n").map(String.init)
    let caption = switch kind {
    case .heard: Caption(text: text, look: .heard)
    case .working: Caption(text: lines.dropLast().joined(separator: "\n"), step: lines.last, look: .working)
    case .done: Caption(text: text, look: .done)
    }
    show(caption, hidingAfter: delay)
  }

  func show(_ text: String, hidingAfter delay: Duration? = nil) { show(Caption(text: text), hidingAfter: delay) }

  /// Um recado não atropela uma pergunta nem o que você está escrevendo.
  private func show(_ caption: Caption, hidingAfter delay: Duration?) {
    guard !isAsking, !isTyping else { return }
    present(caption)
    guard let delay else { return }
    hiding = Task { [weak self] in
      try? await Task.sleep(for: delay)
      if !Task.isCancelled { self?.hide() }
    }
  }

  func ask(_ question: String) async -> Bool {
    if isTyping { finishTyping(nil) }
    questionID += 1
    present(Caption(text: question, look: .question))
    return await withCheckedContinuation { answer = $0 }
  }

  func answerQuestion(_ isAccepted: Bool) { resolve(isAccepted) }

  func repeatQuestion(_ question: String) {
    if isAsking && !isTyping { present(Caption(text: question, look: .question)) }
  }

  func writeAnswer() async {
    guard isAsking, !isTyping else { return }
    let prompt = model.caption.text, id = questionID
    let text = await readRequest(prompt)
    guard isAsking, id == questionID else { return }
    guard let text else { return resolve(false) }
    if let answer = spokenAnswer(Heard(text), to: prompt) { resolve(answer) }
    else { repeatQuestion(tr("Responda com sim ou não. \(prompt)", "Answer yes or no. \(prompt)")) }
  }

  /// nil quando a pessoa desiste com Esc.
  func readRequest(_ prompt: String) async -> String? {
    model.field.stringValue = ""
    model.field.placeholderString = isAsking ? tr("Sim ou não", "Yes or no") : prompt
    present(Caption(text: isAsking ? prompt : "", look: .writing))
    bubblePanel.acceptsTyping = true
    panel.makeKeyAndOrderFront(nil)
    Task {
      // O campo entra na janela no próximo desenho.
      while isTyping, model.field.window == nil { try? await Task.sleep(for: .milliseconds(5)) }
      if isTyping { panel.makeFirstResponder(model.field) }
    }
    return await withCheckedContinuation { typed = $0 }
  }

  func control(_ control: NSControl, textView: NSTextView, doCommandBy selector: Selector) -> Bool {
    switch selector {
    case #selector(NSResponder.insertNewline(_:)): finishTyping(model.field.stringValue)
    case #selector(NSResponder.cancelOperation(_:)): finishTyping(nil)
    default: return false
    }
    return true
  }

  /// Sai da tela antes de responder, sem transição, para o teclado voltar ao app em uso.
  private func finishTyping(_ text: String?) {
    bubblePanel.acceptsTyping = false
    hide()
    hiding?.cancel()
    panel.orderOut(nil)
    typed?.resume(returning: text)
    typed = nil
  }

  private func present(_ caption: Caption) {
    hiding?.cancel()
    if model.caption.look != caption.look { mustLook = true }
    if !isShown, readTexts != nil, seenAt.map({ .now - $0 > Self.freshness }) ?? true { layers = nil }
    model.caption = caption
    panel.ignoresMouseEvents = caption.look != .question && caption.look != .writing
    isShown = true
    settle()
    panel.orderFrontRegardless()
    lookAround()
  }

  private func hide() {
    hiding?.cancel()
    moving?.cancel()
    moving = nil
    isShown = false
    model.isShown = false
    isInBar = false
    target = nil
    onBar(nil)
    panel.ignoresMouseEvents = true
    hiding = Task { [panel] in
      try? await Task.sleep(for: .milliseconds(250))
      if !Task.isCancelled { panel.orderOut(nil) }
    }
  }

  private func resolve(_ isAccepted: Bool) {
    guard let answer else { return }
    if isTyping { finishTyping(nil) }
    self.answer = nil
    hide()
    answer.resume(returning: isAccepted)
  }
}
