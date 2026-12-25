import Testing
@testable import RasanteCore

struct MicrophoneWatchTests {
  /// Um microfone aberto no instante zero e já mandando som.
  private func hearing(_ device: String = "fone") -> MicrophoneWatch {
    var watch = MicrophoneWatch()
    let move = watch.connected(device, at: .zero)
    #expect(move == .open)
    watch.sound(at: .zero)
    return watch
  }

  /// Foi o que travou o app: o fone Bluetooth muda de modo ao ser aberto, e cada aviso abria tudo de novo, 71 vezes em 50 s.
  @Test func opensOnceHoweverManyTimesTheSystemReportsTheSameDevice() {
    var watch = hearing(), moves: [MicrophoneWatch.Move] = []
    for notice in 1...71 {
      let time = Duration.milliseconds(700 * notice)
      watch.sound(at: time)
      moves += [watch.connected("fone", at: time), watch.next(at: time)].compactMap(\.self)
    }
    #expect(moves.isEmpty)
  }

  @Test func followsThePersonToAnotherMicrophone() {
    var watch = hearing()
    let move = watch.connected("mesa", at: .seconds(5))
    #expect(move == .open)
  }

  @Test func waitsWithoutAMicrophoneAndStartsWhenOneArrives() {
    var watch = MicrophoneWatch()
    let absent = watch.connected(nil, at: .zero), stillAbsent = watch.connected(nil, at: .seconds(1))
    let idle = watch.next(at: .seconds(60)), back = watch.connected("fone", at: .seconds(61))
    #expect(absent == .close)
    #expect(stillAbsent == nil)
    #expect(idle == nil)
    #expect(back == .open)
  }

  @Test func closesWhenTheMicrophoneLeaves() {
    var watch = hearing()
    let gone = watch.connected(nil, at: .seconds(5)), idle = watch.next(at: .seconds(60))
    #expect(gone == .close)
    #expect(idle == nil)
  }

  /// O fone Bluetooth leva até uns segundos para mandar o primeiro som.
  @Test func givesASlowHeadsetTimeToWakeUp() {
    var watch = MicrophoneWatch()
    _ = watch.connected("fone", at: .zero)
    let waking = watch.next(at: .seconds(3)), tooLong = watch.next(at: .seconds(5))
    #expect(waking == nil)
    #expect(tooLong == .open)
  }

  @Test func reopensAMicrophoneThatWentQuiet() {
    var watch = hearing()
    watch.sound(at: .seconds(10))
    let short = watch.next(at: .seconds(11)), long = watch.next(at: .seconds(13))
    #expect(short == nil)
    #expect(long == .open)
  }

  @Test func givesUpAfterThreeTries() {
    var watch = MicrophoneWatch(), moves: [MicrophoneWatch.Move] = []
    if let first = watch.connected("fone", at: .zero) { moves.append(first) }
    for second in 1...30 { if let move = watch.next(at: .seconds(second)) { moves.append(move) } }
    #expect(moves == [.open, .open, .open, .giveUp])
  }

  /// Uma ligação no celular emudece o fone por minutos. Quando ela acaba, ninguém deveria precisar religar a escuta.
  @Test func keepsTryingNowAndThenAfterGivingUp() {
    var watch = MicrophoneWatch(), retries: [Int] = []
    _ = watch.connected("fone", at: .zero)
    for second in 1...600 where watch.next(at: .seconds(second)) == .retry { retries.append(second) }
    #expect(retries.count >= 15)
    #expect(zip(retries, retries.dropFirst()).allSatisfy { $1 - $0 >= 30 })
    watch.sound(at: .seconds(601))
    let afterSound = watch.next(at: .seconds(602))
    #expect(afterSound == nil)
  }

  @Test func soundThatComesBackRestoresAllTheTries() {
    var watch = MicrophoneWatch()
    _ = watch.connected("fone", at: .zero)
    let second = watch.next(at: .seconds(5))
    watch.sound(at: .seconds(6))
    var moves: [MicrophoneWatch.Move] = []
    for time in 7...30 { if let move = watch.next(at: .seconds(time)) { moves.append(move) } }
    #expect(second == .open)
    #expect(moves == [.open, .open, .giveUp])
  }

  @Test func triesAgainWhenAnotherMicrophoneArrivesAfterGivingUp() {
    var watch = MicrophoneWatch()
    _ = watch.connected("fone", at: .zero)
    for second in 1...60 { _ = watch.next(at: .seconds(second)) }
    let another = watch.connected("mesa", at: .seconds(61))
    #expect(another == .open)
  }
}
