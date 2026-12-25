import AVFoundation
import RasanteCore
import Synchronization

/// Separa o som contínuo em frases, uma a cada pausa. A frase seguinte já entra numa gravação nova, sem perder áudio.
@MainActor public final class Listener {
  /// Alguém começou a falar depois de um silêncio.
  public var onVoice: () -> Void = {}
  /// O que foi entendido até agora, com a pessoa ainda falando.
  public var onPreview: (Heard) -> Void = { _ in }
  /// A frase talvez tenha acabado. Ainda não vale como pedido.
  public var onPause: (Heard) -> Void = { _ in }
  public var onUtterance: (Heard) -> Void = { _ in }
  /// O que parecia voz era barulho, ou a frase foi esquecida.
  public var onNoise: (Heard) -> Void = { _ in }
  /// O microfone abriu com a frase já no meio, e ela foi largada.
  public var onLostStart: () -> Void = {}

  private static let tick = Duration.milliseconds(20)
  /// No silêncio, a gravação é trocada de tempos em tempos para não crescer sem fim.
  private static let longestSilence = Duration.seconds(60)

  private let inlet = Inlet()
  private let neededPause: @Sendable (Heard) -> Duration?
  private var pause: PauseDetector
  private var recording: Recording?
  private var recordingSince = Duration.zero
  private var generation = 0
  private var ticking: Task<Void, Never>?
  private var lastVoice = Duration.zero

  /// neededPause diz quanto silêncio encerra o que foi ouvido, ou nil se aquilo não foi fala.
  public init(neededPause: @escaping @Sendable (Heard) -> Duration?) {
    self.neededPause = neededPause
    pause = PauseDetector(neededPause: neededPause)
  }

  /// Por onde o áudio entra, de qualquer thread.
  public nonisolated var audioInput: @Sendable (AVAudioPCMBuffer) -> Void { { [inlet] in inlet.append($0) } }

  public func start() {
    stop()
    beginRecording()
    pause.soundBegan(at: inlet.now)
    ticking = Task { [weak self] in
      while !Task.isCancelled {
        try? await Task.sleep(for: Self.tick)
        self?.check()
      }
    }
  }

  public func stop() {
    ticking?.cancel()
    inlet.recording = nil
    recording?.cancel()
    recording = nil
    generation += 1
  }

  /// Esquece a frase que está sendo dita, até a próxima pausa.
  public func forget() { pause.forget() }

  public private(set) var silence = Duration.zero

  private func check() {
    let (now, voice) = inlet.progress()
    if let voice {
      if pause.isQuiet { onVoice() }
      pause.voice(at: voice)
      lastVoice = voice
    }
    switch pause.next(at: now) {
    case .settle: settle(upTo: now)
    case .mayHaveEnded: onPause(pause.heard)
    case .finish: deliver()
    case .discard:
      onNoise(pause.heard)
      beginRecording()
    case .lostStart:
      onLostStart()
      beginRecording()
    case nil:
      if pause.isQuiet, now - recordingSince > Self.longestSilence { beginRecording() }
    }
  }

  private func settle(upTo time: Duration) {
    guard let recording else { return }
    Task { [generation] in
      let heard = await recording.settle()
      guard generation == self.generation else { return }
      pause.didSettle(heard, upTo: time)
      check()
    }
  }

  private func deliver() {
    let heard = pause.heard
    silence = inlet.now - lastVoice
    beginRecording()
    onUtterance(heard)
  }

  private func beginRecording() {
    generation += 1
    pause.reset()
    recordingSince = inlet.now
    let next = Recording { [weak self, generation] heard in
      Task { @MainActor in
        // O que o reconhecedor imagina ter ouvido num barulho não aparece na tela.
        guard let self, generation == self.generation, !self.pause.isDropped, self.neededPause(heard) != nil else { return }
        self.onPreview(heard)
      }
    }
    let previous = recording
    recording = next
    inlet.begin(next)
    previous?.cancel()
  }
}

/// Ninguém mexe num pedaço de som depois que ele chega do microfone.
private struct Sound: @unchecked Sendable { let buffer: AVAudioPCMBuffer }

/// Conta o tempo pelo áudio recebido, não pelo relógio: se o som engasga, isso não vira pausa na fala.
private final class Inlet: Sendable {
  private struct State {
    var recording: Recording?
    var meter = VoiceMeter()
    var now = Duration.zero
    var voice: Duration?
    var pause = RecentPause<Sound>()
  }

  private let state = Mutex(State())

  var now: Duration { state.withLock { $0.now } }

  var recording: Recording? {
    get { state.withLock { $0.recording } }
    set { state.withLock { $0.recording = newValue } }
  }

  /// Sem um pouco de silêncio antes, o reconhecedor troca a primeira palavra: "clica em continuar" virava "explica e continuar".
  /// Então a gravação nova recebe também o fim da pausa que a separa da anterior.
  func begin(_ recording: Recording) {
    state.withLock { state in
      state.pause.sounds.forEach { recording.append($0.buffer) }
      state.recording = recording
    }
  }

  /// Até onde o áudio chegou e quando foi a última voz desde a consulta anterior.
  func progress() -> (now: Duration, voice: Duration?) {
    state.withLock { state in
      defer { state.voice = nil }
      return (state.now, state.voice)
    }
  }

  func append(_ buffer: AVAudioPCMBuffer) {
    let decibels = buffer.decibels, duration = buffer.duration
    let sound = Sound(buffer: buffer)
    state.withLock { state in
      state.now += duration
      let isVoice = state.meter.isVoice(decibels: decibels, lasting: duration)
      if isVoice { state.voice = state.now }
      state.pause.add(sound, lasting: duration, isVoice: isVoice)
      // Dentro da trava: na troca de gravação, nenhum som pode chegar fora de ordem.
      state.recording?.append(sound.buffer)
    }
  }
}
