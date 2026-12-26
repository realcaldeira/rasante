import AppKit
import os
import RasanteCore
import Testing
@testable import Rasante

extension ScreenTests {
  @MainActor struct BubbleTests {
    init() { _ = NSApplication.shared }

    @Test func aTimeoutClosesBothThePromptAndItsWrittenReply() async {
      let bubble = Bubble()
      let question = Task { await bubble.ask("Posso?") }
      while !bubble.isAsking { await Task.yield() }
      let typing = Task { await bubble.writeAnswer() }
      while !bubble.isTyping { await Task.yield() }
      bubble.answerQuestion(false)
      await typing.value
      #expect(await question.value == false)
      #expect(!bubble.isTyping && !bubble.isAsking)
    }

    /// A caixa ficava presa: sumia da tela sem devolver nada e não abria mais até o app ser reiniciado.
    @Test func aQuestionEndsTheWritingInsteadOfLeavingItStuck() async throws {
      let bubble = Bubble()
      let request = Task { await bubble.readRequest("O que você quer fazer?") }
      while !bubble.isTyping { await Task.yield() }
      let answer = Task { await bubble.ask("Posso?") }
      while !bubble.isAsking { await Task.yield() }
      try #require(!bubble.isTyping)
      #expect(await request.value == nil)
      bubble.answerQuestion(true)
      #expect(await answer.value)
      // Respondida, a pergunta sai da tela.
      #expect(!bubble.isShown)
    }
  }
}

extension ScreenTests {
  @MainActor struct CaptionTests {
    init() { _ = NSApplication.shared }

    /// O que a tela mostra durante o teste, contado de cima para baixo, como o macOS entrega.
    @MainActor private final class Page {
      private let texts = OSAllocatedUnfairLock(initialState: [CGRect]())
      let screen: NSScreen
      /// Uma janela comum começa abaixo da barra do topo.
      var isFullScreen = false
      init() throws { screen = try #require(NSScreen.screens.first) }

      func bubble() -> Bubble {
        let bubble = Bubble(), visible = screen.visibleFrame, whole = isFullScreen ? everything : flipped(visible)
        // Com duas telas, a em uso pode mudar no meio do teste.
        bubble.area = { visible }
        bubble.readTexts = { [texts] in [TextLayer(frame: whole, texts: texts.withLock(\.self))] }
        return bubble
      }

      func write(_ areas: [CGRect]) { texts.withLock { $0 = areas } }
      var everything: CGRect { CGRect(origin: .zero, size: screen.frame.size) }
      func flipped(_ area: CGRect) -> CGRect { CGRect(x: area.minX, y: screen.frame.maxY - area.maxY, width: area.width, height: area.height) }
    }

    private func wait(_ limit: Duration = .seconds(3), until isDone: () -> Bool) async throws {
      let start = ContinuousClock.now
      while !isDone(), .now - start < limit { try await Task.sleep(for: .milliseconds(10)) }
      try #require(isDone())
    }

    /// Ela cobria textos: só desviava de onde a pessoa digita.
    @Test func neverCoversTheTextOnTheScreen() async throws {
      let page = try Page(), bubble = page.bubble(), visible = page.screen.visibleFrame
      bubble.caption("abre o Safari", .heard, hidingAfter: nil)
      // Antes de saber onde há texto, não aparece em lugar nenhum.
      #expect(!bubble.isCardVisible && !bubble.isInBar)
      try await wait { bubble.isCardVisible }
      #expect(bubble.panel.ignoresMouseEvents && visible.contains(bubble.cardFrame))
      let first = bubble.cardFrame
      #expect(first.midX > visible.midX && first.midY > visible.midY)
      // A página rolou, e agora há texto embaixo dela.
      page.write([page.flipped(first)])
      try await wait { !bubble.cardFrame.intersects(first) && bubble.isCardVisible }
      #expect(visible.contains(bubble.cardFrame))
      bubble.panel.orderOut(nil)
    }

    @Test func goesToTheMenuBarWhenThereIsNoFreeSpace() async throws {
      let page = try Page(), bubble = page.bubble()
      var inBar: Caption?
      bubble.onBar = { inBar = $0 }
      page.write([page.everything])
      bubble.caption("abre o Safari", .heard, hidingAfter: nil)
      try await wait { bubble.isInBar }
      #expect(!bubble.isCardVisible && inBar?.line == "abre o Safari")
      bubble.caption("abre o Safari\nAbrir o Safari…", .working, hidingAfter: nil)
      #expect(inBar?.line == "Abrir o Safari…" && !bubble.isCardVisible)
      page.write([])
      try await wait { bubble.isCardVisible }
      #expect(inBar == nil && !bubble.isInBar)
      bubble.stepAside()
      #expect(!bubble.isShown)
      try await Task.sleep(for: .milliseconds(400))
      #expect(!bubble.panel.isVisible)
    }

    /// Sem a resposta nada anda, então a pergunta aparece mesmo com a tela cheia.
    @Test func aQuestionAlwaysAppears() async throws {
      let page = try Page(), bubble = page.bubble()
      page.write([page.everything])
      let answer = Task { await bubble.ask("Posso?") }
      try await wait { bubble.isAsking && bubble.isCardVisible }
      bubble.stepAside()
      #expect(bubble.isShown && !bubble.panel.ignoresMouseEvents)
      bubble.answerQuestion(false)
      #expect(await !answer.value)
      bubble.panel.orderOut(nil)
    }

    /// A caixa de escrever abre antes de o Rasante saber onde há texto.
    @Test func theWritingBoxAppearsOnceTheScreenIsKnown() async throws {
      let page = try Page(), bubble = page.bubble()
      page.write([page.everything])
      let request = Task { await bubble.readRequest("O que você quer fazer?") }
      try await wait { bubble.isTyping && bubble.isCardVisible }
      let place = bubble.cardFrame
      page.write([])
      // Quem está escrevendo não pode ver a caixa fugir.
      try await Task.sleep(for: .milliseconds(900))
      #expect(bubble.cardFrame == place)
      let editor = try #require(bubble.panel.firstResponder as? NSTextView)
      editor.doCommand(by: #selector(NSResponder.cancelOperation(_:)))
      #expect(await request.value == nil)
    }

    /// Num app em tela cheia a barra do topo some. O que ele precisa dizer aparece na tela; o que só acompanha, não.
    @Test func withoutTheMenuBarOnlyWhatMattersCoversText() async throws {
      let page = try Page()
      page.isFullScreen = true
      let bubble = page.bubble()
      page.write([page.everything])
      bubble.caption("abre o Safari", .heard, hidingAfter: nil)
      try await wait { bubble.isInBar }
      #expect(!bubble.isCardVisible)
      bubble.show("Não achei esse botão.")
      try await wait { bubble.isCardVisible }
      bubble.stepAside()
      bubble.panel.orderOut(nil)
    }

    /// Um app travado demora a dizer o que mostra. A legenda não pode esperar por ele para sempre.
    @Test func aFrozenAppDoesNotHoldTheCaption() async throws {
      let bubble = Bubble()
      bubble.readTexts = { try? await Task.sleep(for: .seconds(2)); return [] }
      bubble.caption("abre o Safari", .heard, hidingAfter: nil)
      try await wait(.milliseconds(1500)) { bubble.isInBar }
      bubble.stepAside()
      bubble.panel.orderOut(nil)
    }

    /// O texto aparece e some depressa: a legenda não pode sumir no meio da troca de lugar.
    @Test func changingItsMindMidwayStillEndsVisible() async throws {
      let page = try Page(), bubble = page.bubble()
      bubble.readTexts = nil
      bubble.caption("rola para baixo", .heard, hidingAfter: nil)
      try await Task.sleep(for: .milliseconds(50))
      let aim = page.flipped(bubble.cardFrame)
      bubble.avoid(CGPoint(x: aim.midX, y: aim.midY))
      try await Task.sleep(for: .milliseconds(30))
      bubble.avoid(CGPoint(x: 5, y: page.everything.maxY - 5))
      try await Task.sleep(for: .milliseconds(300))
      #expect(bubble.isCardVisible)
      bubble.panel.orderOut(nil)
    }

    /// Cresce a partir do canto: o canto não anda enquanto as palavras chegam.
    @Test func growsFromItsCornerAsTheWordsArrive() {
      let bubble = Bubble()
      bubble.caption("abre", .heard, hidingAfter: nil)
      let short = bubble.cardFrame
      bubble.caption("abre o Safari e procura o telefone da farmácia mais perto de casa que esteja aberta agora", .heard, hidingAfter: nil)
      let long = bubble.cardFrame
      #expect(short.maxX == long.maxX && short.maxY == long.maxY)
      #expect(long.width > short.width && long.height > short.height && long.width <= 500)
      bubble.panel.orderOut(nil)
    }

    @Test func theButtonsAnswerAClickAndEnterSendsTheText() async throws {
      let bubble = Bubble(), panel = bubble.panel
      let answer = Task { await bubble.ask("Posso enviar este e-mail?") }
      while !bubble.isAsking { await Task.yield() }
      try await Task.sleep(for: .milliseconds(400))
      // "Fazer" é o primeiro botão, embaixo à esquerda, depois do símbolo.
      let place = CGPoint(x: bubble.cardFrame.minX + 85 - panel.frame.minX, y: bubble.cardFrame.minY + 32 - panel.frame.minY)
      for type in [NSEvent.EventType.leftMouseDown, .leftMouseUp] {
        let made = NSEvent.mouseEvent(with: type, location: place, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
          windowNumber: panel.windowNumber, context: nil, eventNumber: 1, clickCount: 1, pressure: 1)
        panel.sendEvent(try #require(made))
      }
      try await Task.sleep(for: .milliseconds(100))
      #expect(!bubble.isAsking)
      bubble.answerQuestion(false)
      #expect(await answer.value)

      let request = Task { await bubble.readRequest("O que você quer fazer?") }
      while !bubble.isTyping { await Task.yield() }
      try await Task.sleep(for: .milliseconds(400))
      let editor = panel.firstResponder as? NSTextView
      #expect(editor != nil)
      editor?.insertText("abre o Mail", replacementRange: NSRange(location: 0, length: 0))
      editor?.doCommand(by: #selector(NSResponder.insertNewline(_:)))
      #expect(!bubble.isTyping && !panel.isVisible)
      if bubble.isTyping { bubble.answerQuestion(false); request.cancel() } else { #expect(await request.value == "abre o Mail") }
    }

    /// Com RASANTE_FOTOS=pasta, guarda uma foto de cada jeito da legenda.
    @Test func everyLookFitsTheStage() async throws {
      let level = VoiceLevel(), bubble = Bubble(level: level)
      level.set(0.9)
      let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"]
      func photo(_ name: String) async throws {
        try await Task.sleep(for: .milliseconds(450))
        let view = try #require(bubble.panel.contentView)
        #expect(bubble.cardFrame.width < view.bounds.width && bubble.cardFrame.height < view.bounds.height - 40, "\(name)")
        guard let folder, let image = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return }
        view.cacheDisplay(in: view.bounds, to: image)
        try image.representation(using: .png, properties: [:])?.write(to: URL(filePath: folder).appending(path: "legenda-\(name).png"))
      }
      bubble.caption("Abre o Safari e procura o telefone da farmácia mais perto de casa", .heard, hidingAfter: nil)
      try await photo("ouvindo")
      bubble.caption("Abre o Safari e procura o telefone da farmácia\nClicar em “Pesquisar”…", .working, hidingAfter: nil)
      try await photo("fazendo")
      bubble.caption("Feito.", .done, hidingAfter: nil)
      try await photo("feito")
      bubble.caption(String(repeating: "uma frase bem comprida que não acaba nunca ", count: 12), .heard, hidingAfter: nil)
      try await photo("longa")
      let answer = Task { await bubble.ask("Vou enviar o e-mail para a Ana. Posso? Diga “sim, pode” ou “não”.") }
      while !bubble.isAsking { await Task.yield() }
      try await photo("pergunta")
      bubble.answerQuestion(false)
      _ = await answer.value
      let request = Task { await bubble.readRequest("O que você quer fazer?") }
      while !bubble.isTyping { await Task.yield() }
      try await photo("escrevendo")
      let editor = try #require(bubble.panel.firstResponder as? NSTextView)
      editor.doCommand(by: #selector(NSResponder.cancelOperation(_:)))
      #expect(await request.value == nil)
      bubble.panel.orderOut(nil)
    }
  }
}
