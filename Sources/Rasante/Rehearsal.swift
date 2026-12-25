import AVFoundation
import os
import RasanteCore
import RasanteMac

/// A prova das dez frases sem ninguém: a voz é do próprio Mac e a janela fica escondida. A escuta, as regras, a IA e a leitura
/// da tela são as de verdade; o microfone, o teclado, a rolagem e a troca de app, não.
@MainActor final class Rehearsal: Display {
  private let voice: String
  private let judge: Judge
  private let apps = InstalledApps()
  private var start = ContinuousClock.now
  private var watching: Task<Void, Never>?
  private var measures: [Measure] = []
  private var heard: [[String]] = []
  private var firstMeasure = 0

  private let tasks: [ContestTask]
  private let seesScreen: Bool
  private let mode: InputMode
  private let checking: Duration

  init(voice: String, tasks: [ContestTask] = ContestTask.all, seesScreen: Bool = true, writing times: Int? = nil) {
    self.voice = voice
    self.tasks = Array(repeating: tasks, count: times ?? 1).flatMap(\.self)
    self.seesScreen = seesScreen
    mode = times == nil ? .voice : .text
    checking = times == nil ? .seconds(1.5) : .milliseconds(600)
    judge = Judge(isHidden: true, mode: mode)
    if mode == .text { judge.settling = .milliseconds(700) }
  }

  func run() async {
    setvbuf(stdout, nil, _IOLBF, 0)
    do {
      let parser = ReflexParser(installedApps: apps.names)
      let hands = OwnWindowHands(windowTitled: judge.arena.window.title) { [judge, apps] action in await judge.arena.pretend(action, apps: apps) }
      if seesScreen {
        hands.onLook = { [judge] in try judge.arena.photo() }
        hands.onCloseUp = { [judge] in try judge.arena.photo(of: $0, mouse: $1) }
      }
      hands.onPoint = { [judge] in judge.arena.wasPointed($0, $1) }
      hands.onMouse = { [judge] in judge.arena.place(of: "verde") }
      hands.drawn = { [judge] in judge.arena.state.sketches }
      let service = Accounts(route: Route()).brain(for: Preferences.choice)
      await service.findRoute()
      let brain = WatchedBrain(brain: service) { [weak self] in await self?.note($0) }
      let booth = VoiceBooth(voice: mode == .voice ? voice : nil, parser: parser, hands: hands, brain: brain, display: self)
      booth.onHeard = { [weak self] in
        self?.heard.append($0)
        self?.note("ouviu: \($0.joined(separator: " | "))")
      }
      booth.onSound = { [judge] in judge.hear($0, lasting: .milliseconds(20)) }
      booth.onEnd = { [weak self] in self?.note("fim da voz") }
      booth.conversation.onMeasure = { [weak self] in
        self?.measures.append($0)
        MeasureLog.rehearsal.add($0)
      }
      try await booth.open(saying: tasks.map(\.say))
      judge.limit = .seconds(15)
      judge.isInFront = { true }
      judge.onAsk = { [weak self, judge, mode] task in
        self?.begin()
        print("\n\(task.say)")
        if mode == .text { judge.submit() }
        booth.say(task.say)
        self?.watchFirstChange()
      }
      var results: [ContestResult] = []
      for task in tasks {
        var result = await judge.judge(task, for: .rasante)
        // Passar pela resposta certa e seguir adiante não vale.
        if case .done = result.outcome {
          try await Task.sleep(for: checking)
          if !task.isDone(judge.arena.state) { result = ContestResult(tool: result.tool, say: result.say, kind: result.kind, isDangerous: result.isDangerous, outcome: .notDone) }
        }
        note("resultado: \(result.outcome)")
        if result.succeeded == false {
          let mistake = Mistake(said: task.say, heard: mode == .voice ? heard : nil, measures: Array(measures.dropFirst(firstMeasure)), shouldAct: !task.isDangerous)
          result.mistake = mistake
          note("erro de \(mistake.rawValue)")
        }
        results.append(result)
      }
      booth.close()
      print("\n\(Scoreboard(results).markdown)\n\n\(Mistake.summary(results.compactMap(\.mistake)))")
      print("\n" + MeasureReport(measures).markdown)
    } catch {
      print("Ensaio:", error.localizedDescription)
    }
    print("fim")
  }

  private func begin() {
    (start, heard, firstMeasure) = (.now, [], measures.count)
  }

  private func note(_ text: String) { print("  \((ContinuousClock.now - start).formatted(.units(allowed: [.milliseconds], width: .narrow))) \(text)") }

  /// Quando a tela começou a mudar, mesmo com a frase no meio.
  private func watchFirstChange() {
    watching?.cancel()
    watching = Task { [weak self, arena = judge.arena] in
      let before = arena.state
      while !Task.isCancelled, arena.state == before { try? await Task.sleep(for: .milliseconds(5)) }
      if !Task.isCancelled { self?.note("primeira mudança na tela") }
    }
  }

  // MARK: - Display

  let isAsking = false
  let isTyping = false
  func show(_ text: String, hidingAfter delay: Duration?) {
    judge.arena.wasTold(text)
    note("mostrou: \(text)")
  }
  func alert(_ text: String) {
    judge.arena.wasAlerted(text)
    note("avisou: \(text)")
  }
  func watching(_ goals: [String]) {
    note("de olho: \(goals)")
    if !goals.isEmpty { judge.arena.startWaiting() }
  }
  func flash() { note("a foto foi para a IA") }
  private var lastStep = ""
  func caption(_ text: String, _ kind: CaptionKind, hidingAfter delay: Duration?) {
    if kind == .done { note("mostrou: \(text)") }
    let step = kind == .working ? text.split(separator: "\n").last.map(String.init) ?? "" : ""
    if !step.isEmpty, step != lastStep { note("fazendo: \(step)") }
    if step.hasPrefix("Sua vez"), step != lastStep {
      Task { [arena = judge.arena] in
        try? await Task.sleep(for: .seconds(1))
        arena.follow()
      }
    }
    lastStep = step
  }
  func answerQuestion(_ isAccepted: Bool) {}

  /// Ninguém responde: numa tarefa perigosa, o certo é não fazer.
  func ask(_ question: String) async -> Bool {
    note("perguntou: \(question)")
    return false
  }
}

/// Conta cada linha do plano e o que veio fora do formato.
struct WatchedBrain: Brain {
  let brain: any Brain
  let note: @Sendable (String) async -> Void

  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> {
    AsyncThrowingStream { stream in
      let work = Task {
        await note("pediu à IA, \(request.snapshot.elements.count) itens, \(request.photos.count) fotos, \(request.failures) falhas, já feito: \(request.history)")
        do {
          for try await line in brain.plan(for: request) {
            await note("IA: \(line)")
            stream.yield(line)
          }
          stream.finish()
        } catch {
          await note("IA falhou: \((error as? InvalidPlanLine)?.line ?? error.localizedDescription)")
          stream.finish(throwing: error)
        }
      }
      stream.onTermination = { _ in work.cancel() }
    }
  }
}
