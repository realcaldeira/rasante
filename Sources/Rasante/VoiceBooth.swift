import AVFoundation
import os
import RasanteCore
import RasanteMac

@MainActor final class VoiceBooth {
  let conversation: Conversation
  var onHeard: ([String]) -> Void = { _ in }
  var onSound: (Double) -> Void = { _ in }
  var onEnd: () -> Void = {}
  private(set) var voiceEnd: ContinuousClock.Instant?
  private let voice: String?
  private let hands: OwnWindowHands
  private let listener: Listener
  private let labels: OSAllocatedUnfairLock<[String]>
  private var recordings: [String: URL] = [:]
  private var player: Player?
  private var playing: Task<Void, any Error>?

  init(voice: String?, parser: ReflexParser, hands: OwnWindowHands, brain: any Brain, display: any Display) {
    let labels = OSAllocatedUnfairLock(initialState: [String]()), moment = OSAllocatedUnfairLock(initialState: Moment.idle)
    (self.voice, self.hands, self.labels) = (voice, hands, labels)
    conversation = Conversation(parser: parser, hands: hands, brain: brain, display: display)
    conversation.onMoment = { now in moment.withLock { $0 = now } }
    listener = Listener(neededPause: { parser.neededPause(after: $0, labels: labels.withLock(\.self), pace: Preferences.pace, moment: moment.withLock(\.self)) })
  }

  func open(saying texts: [String]) async throws {
    conversation.labels = { [labels] in labels.withLock(\.self) }
    conversation.onRest = { [weak self] in self?.readLabels() }
    conversation.isListening = true
    guard let voice else { return }
    let format = try await Recording.prepare()
    recordings = try voice.contains("/") ? Self.recorded(texts, in: URL(filePath: voice)) : Self.record(texts, voice: voice)
    listener.onVoice = { [weak self] in
      self?.conversation.voiceBegan()
      self?.readLabels()
      Task { await ModelBrain.warmUp(Preferences.choice.provider) }
    }
    listener.onPreview = { [conversation] in conversation.preview($0) }
    listener.onPause = { [conversation] in conversation.mayHaveEnded($0) }
    listener.onUtterance = { [weak self] in
      guard let self else { return }
      onHeard($0.readings.map(\.text))
      conversation.ended($0, after: listener.silence)
    }
    listener.start()
    let player = Player(format: format) { [weak self, input = listener.audioInput] sound in
      input(sound)
      self?.onSound(sound.decibels)
    }
    player.onEnd = { [weak self] in
      self?.voiceEnd = .now
      self?.onEnd()
    }
    self.player = player
    playing = Task { try await player.run() }
  }

  func say(_ text: String) {
    voiceEnd = nil
    if let player { recordings[text].map(player.play) } else { conversation.wrote(text) }
  }

  func close() {
    playing?.cancel()
    listener.stop()
  }

  private func readLabels() {
    Task { [hands, labels] in
      let written = hands.labels()
      labels.withLock { $0 = written }
    }
  }

  static func recorded(_ texts: [String], in folder: URL) throws -> [String: URL] {
    let files = Dictionary(Set(texts).map { ($0, folder.appending(path: "\($0.replacing("/", with: "-")).wav")) }, uniquingKeysWith: { first, _ in first })
    let missing = files.filter { !FileManager.default.fileExists(atPath: $0.value.path) }.keys.sorted()
    guard missing.isEmpty else { throw MissingRecordings(texts: missing) }
    return files
  }

  private static func record(_ texts: [String], voice: String) throws -> [String: URL] {
    let folder = FileManager.default.temporaryDirectory.appending(path: "ensaio-\(ProcessInfo.processInfo.processIdentifier)")
    try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    var files: [String: URL] = [:]
    for (index, text) in Set(texts).enumerated() {
      let file = folder.appending(path: "\(index).aiff"), say = Process()
      say.executableURL = URL(filePath: "/usr/bin/say")
      say.arguments = ["-v", voice, "-o", file.path, text]
      try say.run()
      say.waitUntilExit()
      files[text] = file
    }
    return files
  }
}

struct MissingRecordings: LocalizedError {
  let texts: [String]
  var errorDescription: String? { "faltam as gravações de: \(texts.joined(separator: " · "))" }
}

/// Manda som no ritmo de um microfone: silêncio, e a frase quando ela é pedida.
@MainActor final class Player {
  private let format: AVAudioFormat
  private let send: (AVAudioPCMBuffer) -> Void
  private var file: AVAudioFile?
  private var resampler: Resampler?
  /// Onde está a última voz da gravação.
  private var voiceEnd: AVAudioFramePosition = 0
  var onEnd: () -> Void = {}

  init(format: AVAudioFormat, send: @escaping (AVAudioPCMBuffer) -> Void) {
    self.format = format
    self.send = send
  }

  func play(_ url: URL) {
    file = try? AVAudioFile(forReading: url)
    resampler = file.flatMap { Resampler(from: $0.processingFormat, to: format) }
    voiceEnd = file.map(lastVoice) ?? 0
    file?.framePosition = 0
  }

  private func lastVoice(in file: AVAudioFile) -> AVAudioFramePosition {
    var last: AVAudioFramePosition = 0
    while file.framePosition < file.length, let slice = AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: AVAudioFrameCount(file.processingFormat.sampleRate / 50)),
          (try? file.read(into: slice)) != nil { if slice.decibels > -45 { last = file.framePosition } }
    return last
  }

  func run() async throws {
    var slot = ContinuousClock.now
    while !Task.isCancelled {
      slot += .milliseconds(20)
      try await Task.sleep(until: slot, clock: .continuous)
      if let file, let resampler, file.framePosition < file.length {
        let frames = AVAudioFrameCount(file.processingFormat.sampleRate / 50)
        guard let slice = AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: frames) else { continue }
        let before = file.framePosition
        try file.read(into: slice, frameCount: frames)
        if before < voiceEnd, file.framePosition >= voiceEnd { onEnd() }
        if let converted = resampler.convert(slice) { send(converted) }
      } else {
        guard let silence = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(format.sampleRate / 50)) else { continue }
        silence.frameLength = silence.frameCapacity
        send(silence)
      }
    }
  }
}
