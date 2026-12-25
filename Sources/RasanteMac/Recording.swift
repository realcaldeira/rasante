import AVFoundation
import RasanteCore
import Speech
import Synchronization

public enum SpeechError: LocalizedError {
  case unavailable, notDownloaded, microphoneNotAllowed

  public var errorDescription: String? {
    switch self {
    case .unavailable: tr("O reconhecimento de fala em português não está instalado neste Mac.", "Speech recognition in English isn't installed on this Mac.")
    case .notDownloaded: tr("Não consegui baixar o reconhecimento de fala em português. Confira a internet e ligue a escuta de novo.", "I couldn't download English speech recognition. Check your internet and turn listening on again.")
    case .microphoneNotAllowed: tr("Falta liberar o microfone em Ajustes do Sistema › Privacidade e Segurança › Microfone.", "Allow the microphone in System Settings › Privacy & Security › Microphone.")
    }
  }
}

/// Uma frase, do começo à pausa, ouvida pelos dois reconhecedores do Mac ao mesmo tempo. O áudio entra na fila desde o
/// começo, mesmo que eles ainda estejam subindo.
public final class Recording: Sendable {
  private let feed: AsyncStream<AnalyzerInput>.Continuation
  private let analyzer: SpeechAnalyzer
  private let transcript = Transcript()
  private let work: [Task<Void, any Error>]

  public init(onPreview: @escaping @Sendable (Heard) -> Void = { _ in }) {
    let (input, feed) = AsyncStream<AnalyzerInput>.makeStream()
    let sentences = Self.makeSentences(), dictation = Self.makeDictation()
    let analyzer = SpeechAnalyzer(modules: [sentences, dictation])
    self.feed = feed
    self.analyzer = analyzer
    work = [
      Task { [transcript] in
        for try await result in sentences.results { onPreview(transcript.add(result.text, of: result, from: \.sentence)) }
      },
      Task { [transcript] in
        for try await result in dictation.results { onPreview(transcript.add(result.text, of: result, from: \.dictation)) }
      },
      Task { try await analyzer.start(inputSequence: input) },
    ]
  }

  /// O formato de áudio que os reconhecedores querem. Também os deixa carregados, para a primeira fala não pagar por isso.
  public static func prepare(onDownload: @escaping @Sendable (Double) -> Void = { _ in }) async throws -> AVAudioFormat {
    try await AssetInventory.reserve(locale: locale)
    let modules: [any SpeechModule] = [makeSentences(), makeDictation()]
    // O macOS pode ter apagado o reconhecimento em português para liberar espaço.
    if let request = try await AssetInventory.assetInstallationRequest(supporting: modules) { try await download(request, onDownload) }
    guard let format = await SpeechAnalyzer.bestAvailableAudioFormat(compatibleWith: modules) else { throw SpeechError.unavailable }
    try await SpeechAnalyzer(modules: modules).prepareToAnalyze(in: format)
    return format
  }

  private static func download(_ request: AssetInstallationRequest, _ onDownload: @escaping @Sendable (Double) -> Void) async throws {
    let progress = request.progress
    let following = Task {
      while !Task.isCancelled {
        onDownload(progress.fractionCompleted)
        try? await Task.sleep(for: .milliseconds(400))
      }
    }
    defer { following.cancel() }
    do { try await request.downloadAndInstall() } catch {
      if Task.isCancelled { throw error }
      throw SpeechError.notDownloaded
    }
  }

  public func append(_ buffer: AVAudioPCMBuffer) {
    transcript.received(buffer.duration)
    feed.yield(AnalyzerInput(buffer: buffer))
  }

  /// Todo o áudio recebido até aqui, em texto. A gravação continua, para o caso de a pessoa só ter parado para respirar.
  public func settle() async -> Heard {
    let end = transcript.end
    try? await analyzer.finalize(through: nil)
    // O texto vem por outra fila: espera ele alcançar o áudio. Se não houve fala ele não vem, daí o limite.
    let deadline = ContinuousClock.now + .milliseconds(80)
    while transcript.settledEnd < end - .milliseconds(40), .now < deadline { try? await Task.sleep(for: .milliseconds(1)) }
    return transcript.heard
  }

  /// Encerra sem pedir o que falta: no fim, só há silêncio, e o reconhecedor inventa palavras para ele.
  public func cancel() {
    feed.finish()
    work.forEach { $0.cancel() }
    Task { [analyzer] in await analyzer.cancelAndFinishNow() }
  }

  private static var locale: Locale { Locale(identifier: Language.current.rawValue) }

  private static func makeSentences() -> SpeechTranscriber {
    SpeechTranscriber(locale: locale, transcriptionOptions: [],
                      reportingOptions: [.volatileResults, .fastResults], attributeOptions: [.transcriptionConfidence])
  }

  /// Sem frequentFinalization, ele não fecha o texto quando é pedido.
  private static func makeDictation() -> DictationTranscriber {
    DictationTranscriber(locale: locale, contentHints: [.shortForm], transcriptionOptions: [.punctuation],
                         reportingOptions: [.volatileResults, .frequentFinalization], attributeOptions: [.transcriptionConfidence])
  }
}

private final class Transcript: Sendable {
  struct Side {
    fileprivate var settled: [Reading] = [], preview: [Reading] = []
    /// Até onde o texto já não muda.
    fileprivate var settledEnd = Duration.zero

    fileprivate var reading: Reading { Reading(pieces: settled + preview) }
  }

  struct Sides {
    fileprivate(set) var sentence = Side(), dictation = Side()
    /// Até onde vai o áudio recebido.
    fileprivate var end = Duration.zero

    fileprivate var heard: Heard { Heard(sentence: sentence.reading, dictation: dictation.reading) }
  }

  private let sides = Mutex(Sides())

  var heard: Heard { sides.withLock { $0.heard } }
  var end: Duration { sides.withLock { $0.end } }
  var settledEnd: Duration { sides.withLock { min($0.sentence.settledEnd, $0.dictation.settledEnd) } }

  func received(_ duration: Duration) { sides.withLock { $0.end += duration } }

  func add(_ text: AttributedString, of result: some SpeechModuleResult, from side: WritableKeyPath<Sides, Side>) -> Heard {
    let parts = [Reading(" ")] + text.runs.map { Reading(String(text[$0.range].characters), confidence: $0.transcriptionConfidence ?? 1) }
    return sides.withLock { sides in
      sides[keyPath: side].preview = parts
      if result.isFinal {
        sides[keyPath: side].settled += parts
        sides[keyPath: side].preview = []
        sides[keyPath: side].settledEnd = .seconds(result.resultsFinalizationTime.seconds)
      }
      return sides.heard
    }
  }
}

/// Converte cada pedaço de áudio para o formato do reconhecedor. Usado por uma thread de cada vez.
public final class Resampler: @unchecked Sendable {
  private let converter: AVAudioConverter
  private let format: AVAudioFormat

  public init?(from source: AVAudioFormat, to format: AVAudioFormat) {
    guard let converter = AVAudioConverter(from: source, to: format) else { return nil }
    self.converter = converter
    self.format = format
  }

  public func convert(_ buffer: AVAudioPCMBuffer) -> AVAudioPCMBuffer? {
    let ratio = format.sampleRate / buffer.format.sampleRate
    guard let output = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(Double(buffer.frameLength) * ratio) + 32) else { return nil }
    nonisolated(unsafe) var pending: AVAudioPCMBuffer? = buffer
    converter.convert(to: output, error: nil) { _, status in
      defer { pending = nil }
      status.pointee = pending == nil ? .noDataNow : .haveData
      return pending
    }
    return output.frameLength > 0 ? output : nil
  }
}

extension AVAudioPCMBuffer {
  var duration: Duration { .seconds(Double(frameLength) / format.sampleRate) }

  /// Volume médio do pedaço, em decibéis abaixo do máximo.
  public var decibels: Double {
    let count = Int(frameLength)
    guard count > 0 else { return -160 }
    var energy = 0.0
    if let samples = int16ChannelData?[0] {
      for index in 0..<count { let value = Double(samples[index]) / 32768; energy += value * value }
    } else if let samples = floatChannelData?[0] {
      for index in 0..<count { let value = Double(samples[index]); energy += value * value }
    }
    return 10 * log10(max(energy / Double(count), 1e-16))
  }
}
