/// Separa voz de ruído de fundo pelo volume, aprendendo o ruído da sala. Supõe uma sala quieta até ouvir o contrário,
/// senão a primeira palavra passaria por ruído.
public struct VoiceMeter: Sendable {
  private static let margin = 12.0
  private static let faintestVoice = -55.0
  private static let quietRoom = -65.0
  /// Com a frase já começada, uma sílaba fraca ainda é voz. Sem isto, quem fala baixo é cortado no meio.
  private static let marginWhileSpeaking = 6.0
  private static let faintestWhileSpeaking = -62.0
  private static let speechMemory = Duration.milliseconds(300)
  /// O ruído aprendido desce na hora e sobe devagar: as quedas entre as sílabas o seguram durante a fala. Em decibéis por segundo.
  private static let rise = 3.0
  /// Clique de teclado e estalo duram menos que isto.
  private static let shortestVoice = Duration.milliseconds(80)

  private var noise = quietRoom
  private var loudFor = Duration.zero
  private var sinceVoice = speechMemory

  public init() {}

  public mutating func isVoice(decibels: Double, lasting time: Duration) -> Bool {
    noise = max(Self.quietRoom, min(decibels, noise + Self.rise * (time / .seconds(1))))
    let isSpeaking = sinceVoice < Self.speechMemory
    let isLoud = isSpeaking ? decibels > max(noise + Self.marginWhileSpeaking, Self.faintestWhileSpeaking)
      : decibels > max(noise + Self.margin, Self.faintestVoice)
    loudFor = isLoud ? loudFor + time : .zero
    let isVoice = loudFor >= Self.shortestVoice
    sinceVoice = isVoice ? .zero : sinceVoice + time
    return isVoice
  }
}

/// O fim da pausa em que estamos, em pedaços de som. Vazio enquanto há voz.
public struct RecentPause<Sound> {
  private static var length: Duration { .milliseconds(200) }
  private var parts: [(sound: Sound, length: Duration)] = []

  public init() {}

  public var sounds: [Sound] { parts.map(\.sound) }

  public mutating func add(_ sound: Sound, lasting time: Duration, isVoice: Bool) {
    if isVoice { return parts.removeAll() }
    parts.append((sound, time))
    while parts.dropFirst().map(\.length).reduce(.zero, +) >= Self.length { parts.removeFirst() }
  }
}

extension RecentPause: Sendable where Sound: Sendable {}

/// Decide quando uma frase acabou, pelo silêncio no som. As palavras chegam em blocos atrasados e não servem para isso.
public struct PauseDetector: Sendable {
  static let settlingPause = Duration.milliseconds(150)
  private static let longestPause = Duration.milliseconds(800)
  /// Depois de uma frase que não vale, a próxima já pode começar.
  private static let droppedPause = Duration.milliseconds(500)
  /// Quem espera o "Pode falar" não começa antes disto.
  private static let quickestStart = Duration.milliseconds(500)

  public enum Move: Equatable, Sendable {
    /// Pedir ao reconhecedor o texto de tudo que já foi dito.
    case settle
    /// A frase talvez tenha acabado: dá para adiantar o que não tem efeito. Sai uma vez por pausa.
    case mayHaveEnded
    case finish
    /// Era só barulho, ou uma frase esquecida.
    case discard
    /// A voz já vinha no primeiro som: falta o começo da frase, e o resto sozinho pode dizer o contrário.
    case lostStart
  }

  private enum Text { case partial, settling, settled, announced }

  private let neededPause: @Sendable (Heard) -> Duration?
  private var lastVoice: Duration?
  private var state = Text.partial
  public private(set) var heard = Heard("")
  private var soundSince: Duration?
  private var isForgotten = false
  private var lacksStart = false
  /// A frase que está sendo dita não será entregue.
  public var isDropped: Bool { isForgotten || lacksStart }

  /// neededPause diz quanto silêncio encerra o que foi ouvido, ou nil se aquilo não foi fala.
  public init(neededPause: @escaping @Sendable (Heard) -> Duration?) {
    self.neededPause = neededPause
  }

  public var isQuiet: Bool { lastVoice == nil }

  /// O microfone abriu agora. Voz que já vem no primeiro som é de uma frase que começou antes dele.
  public mutating func soundBegan(at time: Duration) { soundSince = time }

  public mutating func voice(at time: Duration) {
    if isQuiet, let soundSince { lacksStart = time - soundSince < Self.quickestStart }
    lastVoice = time
    state = .partial
  }

  /// Tudo que foi dito até time. Se a voz voltou depois disso, falta o fim, e não vale.
  public mutating func didSettle(_ heard: Heard, upTo time: Duration) {
    guard state == .settling, let lastVoice, lastVoice <= time else { return }
    state = .settled
    self.heard = heard
  }

  /// Esquece a frase que está sendo dita, inteira: quem aperta Esc no meio não quer nem o começo nem o resto.
  public mutating func forget() { isForgotten = !isQuiet }

  public mutating func next(at time: Duration) -> Move? {
    guard let lastVoice else { return nil }
    let silence = time - lastVoice
    switch state {
    case .settling: return nil
    case .partial:
      guard silence >= Self.settlingPause else { return nil }
      state = .settling
      return .settle
    case .settled, .announced:
      if isForgotten { return silence >= Self.droppedPause ? .discard : nil }
      guard let needed = neededPause(heard) else { return silence >= Self.longestPause ? .discard : nil }
      if lacksStart { return silence >= Self.droppedPause ? .lostStart : nil }
      if silence >= needed { return .finish }
      guard state == .settled else { return nil }
      state = .announced
      return .mayHaveEnded
    }
  }

  public mutating func reset() {
    lastVoice = nil
    state = .partial
    heard = Heard("")
    isForgotten = false
    lacksStart = false
  }
}

/// A resposta falada a uma pergunta, quando ela é a frase inteira. "Pode fazer" e "confirma" não autorizam nada: são o que
/// sobra de "não pode fazer" quando o reconhecedor perde o "não".
public func spokenAnswer(_ heard: Heard, to question: String = "") -> Bool? {
  if heard.wholeReadings.contains(where: { refusals.contains(words($0.text).joined(separator: " ")) }) { return false }
  let isYes = heard.readings.map { words($0.text) }.allSatisfy { !Language.isEnglish && $0 == ["claro", "que", "sim"] || agrees($0, to: question) }
  // Uma batida na mesa ou um "assim" às vezes viram "sim": ele só vale com certeza e sem outra leitura.
  return isYes && heard.readings.contains { $0.confidence >= 0.7 } ? true : nil
}

private func agrees(_ said: [String], to question: String) -> Bool {
  let asked = question.prefix { $0 != "?" }, opening = said.prefix(while: yesWords.contains)
  let closing = !assents.isDisjoint(with: words(String(asked))) ? [] : Array(said.reversed().prefix(while: yesWords.contains))
  guard !assents.isDisjoint(with: opening) || !assents.isDisjoint(with: closing) else { return false }
  let rest = Array(said.dropFirst(opening.count).dropLast(closing.count))
  guard let verb = rest.first else { return true }
  return changesOfMind.isDisjoint(with: rest) && asked.ranges(of: /“|Posso |dizer |^(?=Executar)|May I |mean |^(?=Run)/).contains { start in
    let act = Array(words(String(asked[start.upperBound...])).drop(while: yesWords.contains))
    return act.first.map { isOrder(verb, of: $0) } ?? false && act.dropFirst().starts(with: rest.dropFirst())
  }
}

private func isOrder(_ word: String, of verb: String) -> Bool {
  if Language.isEnglish { return word == verb }
  guard verb.hasSuffix("r"), word != verb else { return word == verb }
  let root = verb.dropLast(2)
  return ["a", "e", "ue"].contains { word == root + $0 } || word == root + "i" && root.last.map("aeou".contains) ?? false
}

private let assents = Worded(["sim"], english: ["yes", "yeah", "yep"])
private let yesWords = Worded(["sim", "pode", "fazer", "confirmo", "claro"], english: ["yes", "yeah", "yep", "sure", "please", "go", "ahead", "do", "it", "okay", "ok", "confirm"])
private let changesOfMind = Worded([
  "aguarda", "aguarde", "ainda", "amanha", "calma", "cancela", "cancelar", "cancele", "chega", "deixa", "deixe", "depois", "desiste", "espera", "esperar", "espere", "esquece", "logo", "mas", "nao", "nem", "nunca",
  "para", "parar", "pare", "pera", "perai", "porem", "tarde", "volta",
], english: [
  "wait", "hold", "hang", "later", "tomorrow", "cancel", "stop", "never", "not", "no", "don", "t", "dont", "but", "forget", "back", "leave", "actually",
  "instead", "yet", "nevermind", "except", "unless",
])
private let refusals = Worded([
  "nao", "nao faz", "nao faca", "nao pode", "nao pode fazer", "nao confirma", "nao confirmo", "nao quero", "agora nao",
  "cancela", "cancelar", "para", "pare",
], english: [
  "no", "nope", "nah", "no thanks", "no thank you", "no don t", "don t", "don t do it", "don t do that", "do not", "do not do it", "no way", "not now",
  "not yet", "no not now", "cancel", "stop", "never mind", "nevermind",
])

public func soundsLikeStop(_ heard: Heard) -> Bool {
  heard.readings.contains { reading in
    var said = words(reading.text)[...]
    if let first = said.first, said.count > 1, beforeAStop.contains(first) { said = said.dropFirst() }
    if let last = said.last, said.count > 1, afterAStop.contains(last) { said = said.dropLast() }
    return (1...3).contains(said.count) && said.allSatisfy(stopSounds.contains)
  }
}

private let stopSounds = Worded(["par", "para", "paraes", "parai", "paras", "parasi", "pare", "parece", "parei", "parem", "paris", "paro", "parou", "pra"], english: ["stop", "stops", "stopped", "stopping", "stopp"])
private let beforeAStop = Worded(["a", "ah", "ai", "ei", "e", "o", "oh"], english: ["oh", "hey", "ah", "no", "just", "please", "and", "ok", "okay"])
private let afterAStop = Worded(["ai", "ir", "ja"], english: ["now", "it", "that", "please", "there"])

public enum Moment: Sendable { case idle, working, asking }

extension ReflexParser {
  /// Quanto silêncio encerra a frase, ou nil se era só barulho. Um comando inteiro quase não espera; o resto precisa
  /// de folga para respirar no meio. labels é o que está escrito na tela.
  public func neededPause(after heard: Heard, labels: [String] = [], pace: Pace, moment: Moment = .idle) -> Duration? {
    if moment == .working, soundsLikeStop(heard) { return .milliseconds(200) }
    guard var pause = neededPause(after: heard, labels: labels) else { return moment == .asking && !heard.readings.isEmpty ? .milliseconds(500) : nil }
    if moment != .asking, heard.readings.contains(where: { isOnlyAPlace($0.text) }) { pause = max(pause, .milliseconds(1000)) }
    return commands(in: heard).contains(.stop) || Control(heard) != nil ? pause : pause + pace.extraPause
  }

  public func neededPause(after heard: Heard, labels: [String] = []) -> Duration? {
    if Control(heard) != nil { return .milliseconds(300) }
    // Com vários pedidos numa frase, quem diz se ela acabou é o último.
    let last = [heard.sentence, heard.dictation].map { side in
      let pieces = pieces(in: side.text)
      return pieces.count > 1 ? Reading(pieces[pieces.count - 1], confidence: side.confidence) : side
    }
    let isWhole = last == [heard.sentence, heard.dictation]
    return pause(after: isWhole ? heard : Heard(sentence: last[0], dictation: last[1]), labels: labels) ?? (isWhole ? nil : .milliseconds(600))
  }

  private func pause(after heard: Heard, labels: [String]) -> Duration? {
    let commands = commands(in: heard)
    // Um dos dois ouviu a frase parar no meio, como em "abre as notas e".
    if let first = commands.first, first != .stop, heard.wholeReadings.contains(where: { isUnfinished($0.text) }) { return .milliseconds(600) }
    return switch commands.first {
    case .scroll where heard.wholeReadings.allSatisfy { lacksASide($0.text) }: .milliseconds(500)
    case .openApp, .scroll, .stop: .milliseconds(200)
    case .key, .clear, .stopWatching: .milliseconds(300)
    case .click, .choose: .milliseconds(commands.contains { isComplete($0, among: labels) } || isWholeNaming(heard, among: labels) ? 200 : 500)
    case .fillField(let name, let text, _) where labels.map(words).contains(words(name)):
      // O nome do campo no fim fecha a frase. O valor no fim ainda pode continuar: "com João… Souza".
      .milliseconds(heard.readings.contains { words($0.text).suffix(words(text).count) == words(text)[...] } ? 500 : 200)
    case .fillField: .milliseconds(600)
    case .clickRef, .pointRef, .clickAt, .pointAt, .draw, .drag, .fill, .type: .milliseconds(800)
    case nil where spokenAnswer(heard) != nil: .milliseconds(500)
    case nil where !isSpeech(heard): nil
    case nil where isWholeNaming(heard, among: labels): .milliseconds(200)
    // Se a frase continuar depois disto, o resto entra no mesmo pedido.
    case nil: .milliseconds(heard.readings.first.map { isUnfinished($0.text) } ?? false ? 1000 : 600)
    }
  }

  /// Só com o modelo: não é um comando direto, ou é um que esta tela não tem como atender. Sem labels, na dúvida, é direto.
  func needsModel(_ heard: Heard, labels: [String] = []) -> Bool {
    let sequence = sequence(in: heard), steps = sequence.isEmpty ? commands(in: heard) : sequence
    if onlyPlace(of: namings(in: heard), in: labels) != nil { return false }
    guard let first = steps.first else { return true }
    guard !labels.isEmpty, sequence.isEmpty, first.needsScreen else { return false }
    let written = labels.map(words)
    return !steps.contains { step in
      switch step {
      case .click(let name): written.contains { $0.contains(words(name)) || RasanteCore.labels(saidAs: name).map(words).contains($0) }
      case .choose(let name): RasanteCore.labels(saidAs: name).map(words).contains(where: written.contains)
      case .fillField(let name, _, _): written.contains(words(name))
      default: true
      }
    }
  }

  private func isWholeNaming(_ heard: Heard, among labels: [String]) -> Bool {
    guard let place = onlyPlace(of: namings(in: heard), in: labels), !heard.wholeReadings.contains(where: { isUnfinished($0.text) }) else { return false }
    return isComplete(.click(labels[place]), among: labels)
  }

  /// O nome do botão já está inteiro: é o único na tela que começa com essas palavras.
  func isComplete(_ step: Step, among labels: [String]) -> Bool {
    let written = labels.map(words)
    if case .fillField(let name, _, _) = step { return written.filter { $0 == words(name) }.count == 1 }
    guard case .click(let name) = step.asClick else { return false }
    return RasanteCore.labels(saidAs: name).contains { name in
      let wanted = words(name)
      return written.filter { $0.starts(with: wanted) } == [wanted]
    }
  }

  /// De chiados e batidas, o reconhecedor de frases tira uma ou duas palavras soltas, e o de ditado quase nunca tira nada.
  private func isSpeech(_ heard: Heard) -> Bool {
    let length = max(heard.sentence.length, heard.dictation.length)
    return length > 2 || (length > 0 && (heard.areEqual || heard.dictation.confidence >= 0.6))
  }
}

/// Quanto tempo a mais esperar depois que você para de falar.
public enum Pace: String, CaseIterable, Sendable {
  case quick, relaxed, calm

  var extraPause: Duration {
    switch self {
    case .quick: .zero
    case .relaxed: .milliseconds(300)
    case .calm: .milliseconds(700)
    }
  }
}

extension Step {
  /// Escolher uma opção é clicar nela.
  var asClick: Step { if case .choose(let name) = self { .click(name) } else { self } }
}
