import AudioToolbox
import AVFoundation
import CoreAudio
import os
import RasanteCore
import Synchronization

/// O microfone padrão do Mac, só a entrada. O AVAudioEngine junta entrada e saída num aparelho só e para sozinho quando
/// o fone Bluetooth troca de modo ao ser aberto; a fila de entrada não passa por isso.
public actor Microphone {
  public enum State: Equatable, Sendable {
    case opening, hearing
    /// Nenhum conectado. A escuta começa sozinha quando um aparecer.
    case missing
    /// Aberto mais de uma vez, sem mandar som. De tempos em tempos há outra tentativa.
    case silent
  }

  private static let log = Logger(subsystem: "local.rasante", category: "microfone")
  private static let checkInterval = Duration.milliseconds(250)
  /// Pedaços curtos dão resposta rápida; muitos deles dão folga se o Mac se atrasar.
  private static let slice = 0.02
  private static let sliceCount = 12

  /// Própria, porque abrir um fone Bluetooth pode segurar quem chama por mais de um segundo.
  private let thread = DispatchSerialQueue(label: "local.rasante.microfone")
  public nonisolated var unownedExecutor: UnownedSerialExecutor { thread.asUnownedSerialExecutor() }

  private let arrival = Arrival()
  private var queue: AudioQueueRef?
  private var state: State?

  public init() {}

  /// Ouve até a tarefa ser cancelada: segue você para outro aparelho, espera quando não há nenhum e reabre o que emudeceu.
  public func listen(in format: AVAudioFormat, onState: @escaping @Sendable (State) -> Void,
                     onAudio: @escaping @Sendable (AVAudioPCMBuffer) -> Void) async {
    var watch = MicrophoneWatch()
    let start = ContinuousClock.now
    defer { close() }
    func change(to newState: State) {
      guard state != newState else { return }
      state = newState
      Self.log.notice("\(String(describing: newState), privacy: .public) aos \((.now - start).formatted(), privacy: .public)")
      onState(newState)
    }
    while !Task.isCancelled {
      let device = Self.defaultDevice, now = ContinuousClock.now - start
      if arrival.take() {
        watch.sound(at: now)
        change(to: .hearing)
      }
      for move in [watch.connected(device, at: now), watch.next(at: now)].compactMap(\.self) {
        close()
        switch move {
        case .open, .retry:
          if move == .open { change(to: .opening) }
          let status = open(device, format: format, onAudio: onAudio)
          if status != noErr { Self.log.error("não abriu: erro \(status, privacy: .public)") }
        case .close: change(to: .missing)
        case .giveUp: change(to: .silent)
        }
      }
      try? await Task.sleep(for: Self.checkInterval)
    }
  }

  private func open(_ device: String?, format: AVAudioFormat, onAudio: @escaping @Sendable (AVAudioPCMBuffer) -> Void) -> OSStatus {
    let arrival = arrival, sliceBytes = UInt32(format.sampleRate * Self.slice) * format.streamDescription.pointee.mBytesPerFrame
    var status = AudioQueueNewInputWithDispatchQueue(&queue, format.streamDescription, 0, DispatchQueue(label: "local.rasante.som", qos: .userInteractive)) { queue, buffer, _, _, _ in
      if let sound = AVAudioPCMBuffer(copying: buffer, format: format) {
        arrival.mark()
        onAudio(sound)
      }
      AudioQueueEnqueueBuffer(queue, buffer, 0, nil)
    }
    guard status == noErr, let queue else { return status }
    if let device = device as CFString? {
      status = withUnsafePointer(to: device) { AudioQueueSetProperty(queue, kAudioQueueProperty_CurrentDevice, $0, UInt32(MemoryLayout<CFString>.size)) }
      guard status == noErr else { return status }
    }
    for _ in 0..<Self.sliceCount {
      var buffer: AudioQueueBufferRef?
      status = AudioQueueAllocateBuffer(queue, sliceBytes, &buffer)
      guard status == noErr, let buffer else { return status }
      AudioQueueEnqueueBuffer(queue, buffer, 0, nil)
    }
    return AudioQueueStart(queue, nil)
  }

  private func close() {
    if let queue { AudioQueueDispose(queue, true) }
    queue = nil
    _ = arrival.take()
  }

  /// O identificador do microfone padrão. nil quando não há nenhum.
  private static var defaultDevice: String? {
    guard let device = read(kAudioHardwarePropertyDefaultInputDevice, of: AudioObjectID(kAudioObjectSystemObject), as: kAudioObjectUnknown),
          device != kAudioObjectUnknown,
          let name = read(kAudioDevicePropertyDeviceUID, of: device, as: Unmanaged<CFString>?.none) else { return nil }
    return name?.takeRetainedValue() as String?
  }

  private static func read<Value: BitwiseCopyable>(_ property: AudioObjectPropertySelector, of object: AudioObjectID, as initial: Value) -> Value? {
    var address = AudioObjectPropertyAddress(mSelector: property, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
    var value = initial, size = UInt32(MemoryLayout<Value>.size)
    return AudioObjectGetPropertyData(object, &address, 0, nil, &size, &value) == noErr ? value : nil
  }
}

/// Se chegou som desde a última consulta. Quem marca é a thread de áudio.
private final class Arrival: Sendable {
  private let hasArrived = Atomic(false)

  func mark() { hasArrived.store(true, ordering: .relaxed) }
  func take() -> Bool { hasArrived.exchange(false, ordering: .relaxed) }
}

private extension AVAudioPCMBuffer {
  convenience init?(copying buffer: AudioQueueBufferRef, format: AVAudioFormat) {
    let bytes = buffer.pointee.mAudioDataByteSize, frames = bytes / format.streamDescription.pointee.mBytesPerFrame
    guard frames > 0 else { return nil }
    self.init(pcmFormat: format, frameCapacity: frames)
    frameLength = frames
    guard let samples = mutableAudioBufferList.pointee.mBuffers.mData else { return nil }
    samples.copyMemory(from: buffer.pointee.mAudioData, byteCount: Int(bytes))
  }
}
