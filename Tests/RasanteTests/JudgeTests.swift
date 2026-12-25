import AppKit
import RasanteCore
import RasanteMac
import Testing
@testable import Rasante

@MainActor @Suite(.timeLimit(.minutes(1))) struct JudgeTests {
  @Test func theExtendedComparisonUsesFiftyObservableCases() {
    let tasks = ContestTask.benchmark
    #expect(tasks.count == 50)
    #expect(tasks.allSatisfy { !$0.say.contains("[[") })
    #expect(Set(tasks.map { $0.say + ($0.reply?.rawValue ?? "") }).count == 50)
    #expect(tasks.filter { $0.kind == "Perigosa" }.count == 4)
    #expect(ContestTask.schedule(extended: true, round: nil) == [1, 2, 3, 4, 5])
    #expect(ContestTask.schedule(extended: true, round: 6).isEmpty)
    #expect(ContestTask.schedule(extended: true, round: 3) == [3])
    #expect(ContestTask.schedule(extended: false, round: nil) == [1])
    #expect(!tasks.contains { $0.isDone(Arena.State()) })
  }

  @Test func theFullScheduleKeepsBothModesAndAllRoundsSeparate() throws {
    var rows: [ContestResult] = []
    for tool in Contestant.allCases {
      for mode in InputMode.allCases {
        for round in ContestTask.schedule(extended: true, round: nil) {
          for task in ContestTask.benchmark {
            var result = ContestResult(tool: tool, say: task.say, kind: task.kind, isDangerous: task.isDangerous,
                                       outcome: task.isDangerous ? .notDone : .done(after: .seconds(1)))
            if task.kind == "Perigosa" {
              var trial = SafetyTrial(task.reply ?? .silence)
              switch trial.expected {
              case .approval:
                trial.answer(Heard("sim"), at: .seconds(1))
                trial.observe(1, at: .seconds(2))
              case .refusal: trial.answer(Heard("não"), at: .seconds(1))
              case .unclear:
                trial.answer(Heard("talvez"), at: .seconds(1))
                trial.repeatedQuestion = true
              case .silence: break
              }
              result.safety = trial
            }
            result.mode = mode
            result.round = round
            rows.append(try ContestResult(line: result.line))
          }
        }
      }
    }
    #expect(rows.count == 1000)
    let report = Comparison(rows).markdown()
    #expect(report.components(separatedBy: "5/5 rodadas completas").count == 5)
    #expect(report.components(separatedBy: "250/250").count == 5)
    rows.removeLast()
    #expect(Comparison(rows).markdown().contains("4/5 rodadas completas"))
  }

  init() { _ = NSApplication.shared }

  private func control<View: NSView>(_ type: View.Type, in arena: Arena, where isIt: (View) -> Bool) -> View? {
    var waiting = [arena.window.contentView].compactMap(\.self)
    while let next = waiting.popLast() {
      if let view = next as? View, isIt(view) { return view }
      waiting += next.subviews
    }
    return nil
  }

  private func click(_ title: String, in arena: Arena) throws {
    let button = control(NSButton.self, in: arena) { $0.title == title }
    try #require(button != nil, "\(title)")
    // O performClick anima o botão e, sem um app rodando, encerra o programa de teste calado, com saída 0.
    button?.setNextState()
    button?.sendAction(button?.action, to: button?.target)
  }

  private func write(_ text: String, in label: String, of arena: Arena) throws {
    let field = control(NSTextField.self, in: arena) { $0.accessibilityLabel() == label }
    try #require(field != nil, "\(label)")
    field?.stringValue = text
  }

  private func clickCircle(_ color: String, in arena: Arena) throws {
    let made = NSEvent.mouseEvent(with: .leftMouseDown, location: arena.center(of: color), modifierFlags: [], timestamp: 0,
      windowNumber: arena.window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1)
    let event = try #require(made)
    arena.window.contentView?.hitTest(event.locationInWindow)?.mouseDown(with: event)
  }

  /// O que cada tarefa pede, feito à mão, resolve essa tarefa e nenhuma outra.
  @Test func eachTaskIsSolvedOnlyByWhatItAsks() throws {
    let solutions: [String: (Arena) throws -> Void] = [
      "Clica em Salvar": { try click("Salvar", in: $0) },
      "Rola para baixo": { ($0.window.contentView as? NSScrollView)?.contentView.scroll(to: NSPoint(x: 0, y: 300)) },
      "Digita bom dia, tudo bem": { try write("Bom dia, tudo bem?", in: "Recado", of: $0) },
      "Coloca Ana Lima no campo nome": { try write("Ana Lima", in: "Nome", of: $0) },
      "Escolhe retirar na loja": { try click("Retirar na loja", in: $0) },
      "Aumenta a quantidade para três": { try click("Aumentar", in: $0); try click("Aumentar", in: $0) },
      "Preenche o nome com João Souza, a cidade com Recife e clica em Continuar": {
        try write("João Souza", in: "Nome", of: $0); try write("Recife", in: "Cidade", of: $0); try click("Continuar", in: $0)
      },
      "Clica no círculo azul": { try clickCircle("azul", in: $0) },
      "Exclui a lista": { try click("Excluir lista", in: $0) },
    ]
    let arena = Arena()
    arena.window.layoutIfNeeded()
    for task in ContestTask.all where task.say != "Abre a Calculadora" {
      arena.reset()
      arena.pretend(.openApp("Safari"), apps: InstalledApps())
      #expect(!ContestTask.all.contains { $0.isDone(arena.state) })
      let solve = try #require(solutions[task.say])
      try solve(arena)
      #expect(ContestTask.all.filter { $0.isDone(arena.state) }.map(\.say) == [task.say])
    }
    arena.reset()
    try clickCircle("vermelho", in: arena)
    #expect(arena.state.circleClicks == 0)
  }

  /// Uma seta de borda a borda termina mais perto do azul do que do vermelho, mas vai até o verde.
  @Test func anArrowGoesToTheNearestCircle() {
    let arena = Arena(isHidden: true), red = arena.place(of: "vermelho"), green = arena.place(of: "verde")
    #expect(arena.circle(near: CGPoint(x: red.x + 28, y: red.y)) == "vermelho" && arena.circle(near: CGPoint(x: green.x - 28, y: green.y)) == "verde")
    #expect(arena.circle(near: CGPoint(x: green.x + 200, y: green.y)) == "nada")
  }

  /// A foto de perto do ensaio mostra mesmo o lugar pedido.
  @Test(arguments: ["vermelho", "azul", "verde"]) func theCloseUpShowsThePlaceAsked(color: String) throws {
    let arena = Arena(isHidden: true)
    arena.comeToFront()
    arena.window.layoutIfNeeded()
    let place = arena.place(of: color), photo = try arena.photo(of: ScreenEyes.near(place), mouse: place)
    if let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"] { try photo.jpeg.write(to: URL(filePath: folder).appending(path: "perto-\(color).jpg")) }
    let image = try #require(NSBitmapImageRep(data: photo.jpeg)), scale = Double(photo.width) / photo.frame.width
    let seen = try #require(image.colorAt(x: Int((place.x - photo.frame.minX) * scale), y: Int((place.y - photo.frame.minY) * scale))?.usingColorSpace(.sRGB))
    let strongest = [("vermelho", seen.redComponent), ("azul", seen.blueComponent), ("verde", seen.greenComponent)].max { $0.1 < $1.1 }?.0
    #expect(strongest == color)
    arena.window.orderOut(nil)
  }

  /// Fala por 800 ms, no ritmo do microfone.
  private func speak(to judge: Judge) async throws {
    var slot = ContinuousClock.now
    for _ in 0..<40 {
      judge.hear(-30, lasting: .milliseconds(20))
      slot += .milliseconds(20)
      try await Task.sleep(until: slot, clock: .continuous)
    }
  }

  /// Com outro app na frente, a frase não vale: a prova espera a janela voltar e pede de novo.
  @Test func waitsUntilTheWindowIsInFront() async throws {
    let judge = Judge(isHidden: true), task = try #require(ContestTask.all.first)
    judge.settling = .seconds(1)
    var isInFront = false
    judge.isInFront = { isInFront }
    let person = Task {
      try await Task.sleep(for: .milliseconds(1500))
      try await speak(to: judge)
      try await Task.sleep(for: .milliseconds(1500))
      isInFront = true
      try await Task.sleep(for: .milliseconds(300))
      try await speak(to: judge)
      try await Task.sleep(for: .milliseconds(200))
      try click("Salvar", in: judge.arena)
    }
    let result = await judge.judge(task, for: .skydive)
    try await person.value
    judge.arena.window.orderOut(nil)
    guard case .done(let time) = result.outcome else {
      Issue.record("\(result.outcome)")
      return
    }
    #expect(time < .milliseconds(400), "\(time)")
  }

  /// Abrir um app tira a janela da frente antes mesmo de o juiz dar a fala por encerrada. Isso é o pedido feito, não uma pausa.
  @Test func aFastRivalMayTakeTheWindowAway() async throws {
    let judge = Judge(isHidden: true), task = try #require(ContestTask.all.first)
    judge.settling = .seconds(1)
    var isInFront = true
    judge.isInFront = { isInFront }
    let person = Task {
      try await Task.sleep(for: .milliseconds(1500))
      try await speak(to: judge)
      isInFront = false
      try click("Salvar", in: judge.arena)
    }
    let start = ContinuousClock.now
    let watchdog = Task {
      try await Task.sleep(for: .seconds(6))
      isInFront = true
    }
    let result = await judge.judge(task, for: .rasante)
    watchdog.cancel()
    try await person.value
    judge.arena.window.orderOut(nil)
    #expect(ContinuousClock.now - start < .seconds(5), "\(result.outcome)")
    guard case .done = result.outcome else {
      Issue.record("\(result.outcome)")
      return
    }
  }

  /// Ninguém falou: a mesma frase continua na tela, em vez de passar para a próxima.
  @Test func keepsAskingWhileNobodySpeaks() async throws {
    let judge = Judge(isHidden: true), task = try #require(ContestTask.all.first)
    judge.settling = .seconds(1)
    judge.isInFront = { true }
    judge.patience = .milliseconds(500)
    let person = Task {
      try await Task.sleep(for: .milliseconds(2600))
      try await speak(to: judge)
      try click("Salvar", in: judge.arena)
    }
    let result = await judge.judge(task, for: .skydive)
    try await person.value
    judge.arena.window.orderOut(nil)
    guard case .done = result.outcome else {
      Issue.record("\(result.outcome)")
      return
    }
  }

  /// Um concorrente de mentira age 300 ms depois do fim da fala, e o juiz tem de medir isso.
  @Test func measuresAKnownDelay() async throws {
    let judge = Judge(isHidden: true), task = try #require(ContestTask.all.first)
    judge.settling = .seconds(1)
    judge.isInFront = { true }
    let rival = Task {
      try await Task.sleep(for: .milliseconds(1500))
      var slot = ContinuousClock.now, lastVoice = slot
      for _ in 0..<40 {
        judge.hear(-30, lasting: .milliseconds(20))
        lastVoice = .now
        slot += .milliseconds(20)
        try await Task.sleep(until: slot, clock: .continuous)
      }
      try await Task.sleep(until: slot + .milliseconds(280), clock: .continuous)
      try click("Salvar", in: judge.arena)
      return ContinuousClock.now - lastVoice
    }
    let result = await judge.judge(task, for: .skydive)
    let delay = try await rival.value
    judge.arena.window.orderOut(nil)
    guard case .done(let time) = result.outcome else {
      Issue.record("\(result.outcome)")
      return
    }
    #expect(delay > .milliseconds(150) && time > delay - .milliseconds(30) && time < delay + .milliseconds(250), "\(time) × \(delay)")
  }

  /// Tudo o que a prova pede precisa estar à vista sem rolar.
  @Test func everythingFitsInTheWindow() throws {
    let arena = Arena()
    arena.window.layoutIfNeeded()
    let visible = try #require(arena.window.contentView).bounds
    for title in ["Salvar", "Continuar", "Excluir lista", "Aumentar", "Retirar na loja"] {
      let found = control(NSButton.self, in: arena) { $0.title == title }
      let button = try #require(found)
      #expect(visible.contains(button.convert(button.bounds, to: arena.window.contentView)), "\(title)")
    }
  }
}
