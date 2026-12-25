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

  private static let openings: Set = ["ta", "bom", "ok", "vai", "isso", "entao", "nao"]
  private static let firstWords: Set = ["espera", "espere", "pera", "perai", "pausa", "pause", "calma", "aguarda", "aguarde"]
  private static let playing: Set = ["pausa", "pause", "pausar"]
  private static let pauses: Set = [
    "espera", "espere", "esperar", "espera ai", "espera um pouco", "espera um pouquinho", "espera um momento", "espera um minuto",
    "pera", "pera ai", "perai", "calma", "calma ai", "um momento", "um minuto", "so um momento", "so um minuto", "um instante",
    "pausa", "pause", "pausar", "aguarda", "aguarde", "aguarda ai", "segura", "segura ai",
  ]
  private static let goingOn: Set = [
    "continua", "continue", "continuar", "pode continuar", "continua ai", "segue", "siga", "pode seguir", "segue ai", "retoma", "retome",
    "retomar", "pode retomar", "pode prosseguir", "prossiga", "prossegue", "pode ir",
  ]
}
