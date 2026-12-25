/// Decide quando abrir, fechar ou reabrir o microfone. Só a troca de aparelho conta: um fone Bluetooth muda de formato
/// ao ser aberto, e reabrir a cada mudança dessas nunca termina.
public struct MicrophoneWatch: Sendable {
  public enum Move: Equatable, Sendable {
    case open
    /// Abrir mais uma vez o que ficou mudo, sem alarde: isso já foi avisado.
    case retry
    /// Não há microfone.
    case close
    /// Está aberto, mas não manda som nem depois de reabrir.
    case giveUp
  }

  private static let maxTries = 3
  /// Um fone Bluetooth leva até uns segundos para mandar o primeiro som.
  private static let openingLimit = Duration.seconds(4)
  private static let silenceLimit = Duration.seconds(2)
  /// Uma ligação no celular emudece o fone por minutos. Quando ela acaba, a escuta volta sozinha.
  private static let retryInterval = Duration.seconds(30)

  /// nil até a primeira consulta. Depois, o aparelho ou a falta dele.
  private var device: String??
  private var isOpen = false
  private var isHearing = false
  private var tries = 0
  private var lastSign = Duration.zero

  public init() {}

  /// O microfone padrão do Mac agora, ou nil quando não há nenhum.
  public mutating func connected(_ device: String?, at time: Duration) -> Move? {
    if let known = self.device, known == device { return nil }
    self.device = .some(device)
    tries = 0
    isOpen = false
    guard device != nil else { return .close }
    open(at: time)
    return .open
  }

  public mutating func sound(at time: Duration) {
    isHearing = true
    tries = 1
    lastSign = time
  }

  public mutating func next(at time: Duration) -> Move? {
    guard case .some(.some) = device else { return nil }
    let quiet = time - lastSign
    guard isOpen else {
      guard quiet >= Self.retryInterval else { return nil }
      open(at: time)
      return .retry
    }
    guard quiet > (isHearing ? Self.silenceLimit : Self.openingLimit) else { return nil }
    if tries < Self.maxTries {
      open(at: time)
      return .open
    }
    isOpen = false
    lastSign = time
    return .giveUp
  }

  private mutating func open(at time: Duration) {
    tries += 1
    isOpen = true
    isHearing = false
    lastSign = time
  }
}
