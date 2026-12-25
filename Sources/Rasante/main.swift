import AppKit
import AVFoundation
import RasanteCore
import RasanteMac

// Modo de terminal, para testar: --check, --judge, --rehearse, --scoreboard, --tree, --listen, --parse ou --do "pedido".

struct DeclineAll: Companion {
  func confirm(_ question: String) async -> Bool {
    print("precisa de confirmação:", question)
    return false
  }
}

/// Toca os arquivos em sequência na escuta contínua, com silêncio entre eles, como numa conversa sem botão, e como se a
/// tela tivesse um botão Salvar.
@MainActor func listen(_ paths: [String], parser: ReflexParser, moment: Moment = .idle) async throws {
  let format = try await Recording.prepare()
  let listener = Listener(neededPause: { parser.neededPause(after: $0, labels: ["Salvar"], pace: .quick, moment: moment) })
  var speechEnd = ContinuousClock.now
  func wait() -> String { (ContinuousClock.now - speechEnd).formatted(.units(allowed: [.milliseconds], width: .narrow)) }
  func show(_ heard: Heard) -> String {
    heard.readings.map { "\($0.text) [\(($0.confidence * 100).rounded() / 100)]" }.joined(separator: " | ")
  }
  var opening: (app: String, at: ContinuousClock.Instant)?
  var growing: [(text: String, at: ContinuousClock.Instant)] = []
  listener.onPreview = { heard in
    if let text = heard.readings.first?.text, text != growing.last?.text { growing.append((text, .now)) }
    if opening == nil, let app = heard.readings.lazy.compactMap({ parser.appToOpenFirst(in: $0.text) }).first { opening = (app, .now) }
  }
  listener.onPause = { heard in
    if !parser.isDirect(heard) { print("   pedido adiantado aos", wait(), "·", show(heard)) }
  }
  listener.onUtterance = { heard in
    let commands = moment == .working && soundsLikeStop(heard) ? "stop" : parser.plainDescription(of: heard)
    print(show(heard), "→", spokenAnswer(heard).map { $0 ? "sim" : "não" } ?? "", commands.isEmpty ? "modelo" : commands, "·", wait(), "depois do fim da voz")
    if let (app, time) = opening { print("   \(app) já estava abrindo, \((speechEnd - time).formatted(.units(allowed: [.milliseconds], width: .narrow))) antes do fim da voz") }
    opening = nil
    // Quando cada pedaço apareceu, contando do fim da voz.
    for (text, time) in growing { print("     \((time - speechEnd).formatted(.units(allowed: [.milliseconds], width: .narrow))) \(text)") }
    growing = []
  }
  listener.onNoise = { print("   descartado como barulho ·", show($0)) }
  listener.onLostStart = { print("   largado: falta o começo da frase") }
  listener.start()
  // No ritmo exato do microfone: dormir 20 ms de cada vez atrasaria um pouco a cada pedaço.
  var slot = ContinuousClock.now
  for path in paths {
    let file = try AVAudioFile(forReading: URL(filePath: path))
    let source = file.processingFormat
    guard let resampler = Resampler(from: source, to: format) else { throw SpeechError.unavailable }
    let slice = AVAudioFrameCount(source.sampleRate / 50)
    func feed(_ buffer: AVAudioPCMBuffer) async throws {
      if let converted = resampler.convert(buffer) {
        listener.audioInput(converted)
        if converted.decibels > -45 { speechEnd = .now }
      }
      slot += .milliseconds(20)
      try await Task.sleep(until: slot, clock: .continuous)
    }
    func feedSilence(_ slices: Int) async throws {
      for _ in 0..<slices {
        guard let silence = AVAudioPCMBuffer(pcmFormat: source, frameCapacity: slice) else { continue }
        silence.frameLength = slice
        try await feed(silence)
      }
    }
    // Voz já no primeiro som seria uma frase sem começo.
    if path == paths.first { try await feedSilence(30) }
    while file.framePosition < file.length, let buffer = AVAudioPCMBuffer(pcmFormat: source, frameCapacity: slice) {
      try file.read(into: buffer, frameCount: slice)
      try await feed(buffer)
    }
    try await feedSilence(75)
  }
  listener.stop()
}

private extension ReflexParser {
  /// Os passos que saem sem o modelo. Vazio se for com ele.
  func plainDescription(of heard: Heard) -> String {
    let steps = sequence(in: heard)
    return steps.isEmpty ? commands(in: heard).map { "\($0)" }.joined(separator: " ou ") : steps.map { "\($0)" }.joined(separator: ", depois ")
  }
}

func runCommandLine(_ arguments: [String]) async throws {
  let apps = InstalledApps()
  let hands = MacHands(apps: apps)
  switch arguments.first {
  case "--scoreboard" where arguments.count > 1:
    var costs: [Contestant: Double] = [:]
    let files = arguments.dropFirst().filter { argument in
      for tool in Contestant.allCases {
        let prefix = "--\(tool.rawValue.lowercased())-usd="
        if argument.hasPrefix(prefix) {
          costs[tool] = Double(argument.dropFirst(prefix.count))
          return false
        }
      }
      return true
    }
    let lines = try files.flatMap { try String(contentsOfFile: $0, encoding: .utf8).split(separator: "\n") }.filter { $0.hasPrefix("{") }.map(String.init)
    let long = lines.compactMap { try? LongResult(line: $0) }, short = try lines.filter { (try? LongResult(line: $0)) == nil }.map { try ContestResult(line: $0) }
    print([short.isEmpty && !long.isEmpty ? "" : Comparison(short).markdown(costs: costs), LongComparison(long).markdown].filter { !$0.isEmpty }.joined(separator: "\n\n"))
  case "--measures":
    let files = arguments.dropFirst().map { URL(filePath: $0) }
    let log = try MeasureLog.read(files.isEmpty ? [MeasureLog.use.file] : files)
    print(MeasureReport(log.measures).markdown)
    if log.unreadable > 0 { print("Linhas ilegíveis, que ficaram de fora: \(log.unreadable).") }
  case "--tree":
    print(try await hands.snapshot().outline)
  case "--listen" where arguments.count > 1:
    let moment: Moment = arguments.contains("--working") ? .working : arguments.contains("--asking") ? .asking : .idle
    try await listen(arguments.dropFirst().filter { !$0.hasPrefix("--") }, parser: ReflexParser(installedApps: apps.names), moment: moment)
  case "--parse" where arguments.count > 1:
    let parser = ReflexParser(installedApps: apps.names)
    for phrase in arguments.dropFirst() {
      let steps = parser.plainDescription(of: Heard(phrase))
      print(phrase, "→", steps.isEmpty ? "vai para o modelo" : steps)
    }
  case "--do" where arguments.count > 1:
    let brain = ClaudeBrain(credential: BrowserSignIn().credential)
    let engine = Engine(parser: ReflexParser(installedApps: apps.names), hands: hands, brain: brain, companion: DeclineAll())
    let start = ContinuousClock.now
    print(await engine.run(Heard(arguments[1])), "·", (ContinuousClock.now - start).formatted(.units(allowed: [.milliseconds])))
  default:
    print("uso: Rasante --check [--sem-voz] [--sem-ia] | --judge [rasante|skydive] | --scoreboard arquivo… | --measures [arquivo…] | --reaction [segundos] [grade] [--round] | --tree | --listen arquivo… | --parse \"frase\"… | --do \"pedido\"")
  }
}

URLCache.eraseRecords()
let arguments = Array(CommandLine.arguments.dropFirst())
let assistant = Assistant()
if arguments.isEmpty || arguments[0] == "--background" {
  NSApplication.shared.delegate = assistant
} else if arguments[0] == "--check" {
  NSApplication.shared.setActivationPolicy(.accessory)
  // Depois do teste, o app segue aberto, ouvindo.
  Task {
    await Check().run(withVoice: !arguments.contains("--sem-voz"), withModel: !arguments.contains("--sem-ia"))
    assistant.start(showsSettings: false)
  }
} else if arguments[0] == "--reaction" {
  NSApplication.shared.setActivationPolicy(.accessory)
  let numbers = arguments.dropFirst().compactMap(Int.init)
  Task {
    let board = ReactionBoard(cells: numbers.dropFirst().first ?? 12, isRound: arguments.contains("--round"))
    do { print(try await board.playItself(for: .seconds(numbers.first ?? 20)).report) } catch { print("sem teste:", error.localizedDescription) }
    exit(0)
  }
} else if arguments[0] == "--samples" {
  Task {
    await Check().checkModel(times: arguments.dropFirst().first.flatMap(Int.init) ?? 1, inWideScreens: arguments.contains("--wide"), examples: arguments.contains("--examples"))
    exit(0)
  }
} else if arguments[0] == "--rehearse" {
  NSApplication.shared.setActivationPolicy(.accessory)
  let rehearsal = Rehearsal(voice: arguments.dropFirst().first { !$0.hasPrefix("--") } ?? "Luciana",
    tasks: arguments.contains("--natural") ? ContestTask.natural : arguments.contains("--flowing") ? ContestTask.flowing
      : arguments.contains("--placed") ? ContestTask.placed
      : arguments.contains("--visual") ? ContestTask.visual : arguments.contains("--drawing") ? ContestTask.drawing : ContestTask.all, seesScreen: !arguments.contains("--sem-visao"),
    writing: arguments.contains("--text") ? arguments.compactMap(Int.init).first ?? 1 : nil)
  Task {
    if arguments.contains("--ia") { await Check().checkModel() }
    await rehearsal.run()
    exit(0)
  }
} else if arguments[0] == "--office" {
  NSApplication.shared.setActivationPolicy(.accessory)
  Task {
    // --office [vezes] [tarefa] [--passos] [--sem-visao] [--voz=Luciana]: as tarefas longas, ou só uma delas.
    let list = arguments.contains("--hard") ? OfficeTask.hard : arguments.contains("--safety") ? OfficeTask.safety : arguments.contains("--talk") ? OfficeTask.talk : arguments.contains("--lists") ? OfficeTask.lists : arguments.contains("--fresh") ? OfficeTask.fresh : arguments.contains("--unseen") ? OfficeTask.unseen : arguments.contains("--held") ? OfficeTask.held : arguments.contains("--sealed") ? OfficeTask.sealed : arguments.contains("--blind") ? OfficeTask.blind : OfficeTask.all
    let numbers = arguments.compactMap(Int.init), task = numbers.dropFirst().first.map { max(0, $0 - 1) }
    if let voice = arguments.first(where: { $0.hasPrefix("--voz=") })?.dropFirst(6) {
      await SpokenOffice(voice: String(voice), tasks: task.map { Array(list[$0...].prefix(1)) } ?? list, seesScreen: !arguments.contains("--sem-visao"), isCrowded: arguments.contains("--wide")).run(times: numbers.first ?? 1)
      exit(0)
    }
    await LongTasks.run(task.map { list[$0...].prefix(1) } ?? list[...], times: numbers.first ?? 1, isVerbose: arguments.contains("--passos"),
                        seesScreen: !arguments.contains("--sem-visao"), isCrowded: arguments.contains("--wide"), films: Film.folder(in: arguments))
    exit(0)
  }
} else if arguments[0] == "--judge" {
  NSApplication.shared.setActivationPolicy(.accessory)
  let judge = Judge()
  Task {
    let options = arguments.dropFirst()
    let selected = options.filter { !$0.hasPrefix("--") }
    let tools = Contestant.allCases.filter { selected.isEmpty || selected.contains($0.rawValue.lowercased()) }
    let round = options.first { $0.hasPrefix("--round=") }.map { Int($0.dropFirst(8)) ?? 0 }
    if options.contains("--long") { judge.longTasks += OfficeTask.all }
    if options.contains("--hard") { judge.longTasks += OfficeTask.hard }
    if options.contains("--new") { judge.longTasks += OfficeTask.blind }
    judge.reacts = options.contains("--reaction")
    judge.films = Film.folder(in: arguments)
    judge.isAutomatic = options.contains("--auto")
    await judge.run(tools, mode: judge.isAutomatic || options.contains("--text") ? .text : .voice, extended: options.contains("--benchmark") || round != nil, round: round)
    exit(0)
  }
} else {
  NSApplication.shared.setActivationPolicy(.accessory)
  Task {
    do {
      try await runCommandLine(arguments)
      exit(0)
    } catch {
      print(error.localizedDescription)
      exit(1)
    }
  }
}
NSApplication.shared.run()
