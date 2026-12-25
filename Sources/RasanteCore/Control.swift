public enum Control: Equatable, Sendable {
  case pause, resume

  public init?(_ heard: Heard) {
    let said = Self.orders(in: heard)
    if said.contains(where: Self.pauses.contains) { self = .pause }
    else if said.contains(where: Self.goingOn.contains) { self = heard.readings.contains(where: \.hasNo) ? .pause : .resume }
    else { return nil }
  }

  static func isForThePlayer(_ heard: Heard) -> Bool { orders(in: heard).contains(where: playing.contains) }

  private static func orders(in heard: Heard) -> [String] {
    heard.readings.map { reading in words(reading.text).drop { openings.contains($0) }.joined(separator: " ") }
  }

  public static func mayBePausing(_ heard: Heard) -> Bool {
    Control(heard) == .pause || heard.readings.contains { words($0.text).drop { openings.contains($0) }.first.map(firstWords.contains) ?? false }
  }

  private static let openings = Worded(["ta", "bom", "ok", "vai", "isso", "entao", "nao"], english: ["ok", "okay", "now", "so", "yes", "yeah", "alright", "right", "no", "please", "well", "just", "oh"])
  private static let firstWords = Worded(["espera", "espere", "pera", "perai", "pausa", "pause", "calma", "aguarda", "aguarde"], english: ["wait", "pause", "hold", "hang"])
  private static let playing = Worded(["pausa", "pause", "pausar"], english: ["pause"])
  private static let pauses = Worded([
    "espera", "espere", "esperar", "espera ai", "espera um pouco", "espera um pouquinho", "espera um momento", "espera um minuto",
    "pera", "pera ai", "perai", "calma", "calma ai", "um momento", "um minuto", "so um momento", "so um minuto", "um instante",
    "pausa", "pause", "pausar", "aguarda", "aguarde", "aguarda ai", "segura", "segura ai",
  ], english: [
    "wait", "wait a second", "wait a sec", "wait a minute", "wait a moment", "wait a bit", "wait up", "hold on", "hold on a second", "hold on a minute",
    "hold on a moment", "hold it", "hang on", "hang on a second", "hang on a minute", "pause", "pause it", "a second", "a minute", "a moment", "one second",
    "one sec", "one minute", "one moment", "give me a second", "give me a minute", "don t continue", "do not continue",
  ])
  private static let goingOn = Worded([
    "continua", "continue", "continuar", "pode continuar", "continua ai", "segue", "siga", "pode seguir", "segue ai", "retoma", "retome",
    "retomar", "pode retomar", "pode prosseguir", "prossiga", "prossegue", "pode ir",
  ], english: [
    "continue", "you can continue", "go on", "you can go on", "keep going", "resume", "you can resume", "carry on", "proceed", "you can proceed", "go ahead",
    "you can go ahead",
  ])
}
