import Foundation

public struct Chase: Equatable, Sendable {
  public enum Target: Equatable, Sendable {
    case named(String)
    case shape(String)
  }

  public let target: Target
  public let times: Int?
  public let limit: Duration

  public init(target: Target, times: Int?, limit: Duration) {
    self.target = target
    self.times = times
    self.limit = limit
  }
}

public enum ChaseSignal: Sendable { case go, hold, stop }

public struct ChaseStopped: LocalizedError {
  let name: String

  public init(name: String) { self.name = name }

  public var errorDescription: String? { tr("Parei: ali está “\(name)”, e isso eu só faço com a sua confirmação.", "I stopped: that's “\(name)”, and I only do that with your confirmation.") }
}

public struct ShapeName: Hashable, Sendable {
  public enum Form: Sendable { case circle, square }
  public enum Color: Int, Sendable { case red, green, blue }

  public let form: Form
  public let color: Color
  public let side: Int

  private static let circles: Set = ["circulo", "circulos", "bola", "bolas", "bolinha", "bolinhas", "circle", "circles", "ball", "balls", "dot", "dots"]
  private static let squares: Set = ["quadrado", "quadrados", "quadradinho", "quadradinhos", "square", "squares"]
  private static let colors: [(Color, Set<String>)] = [
    (.red, ["vermelho", "vermelha", "vermelhos", "vermelhas", "red"]), (.green, ["verde", "verdes", "green"]), (.blue, ["azul", "azuis", "blue"]),
  ]

  public init?(_ text: String) {
    let said = Set(words(text))
    let isCircle = !said.isDisjoint(with: Self.circles), isSquare = !said.isDisjoint(with: Self.squares)
    let named = Self.colors.filter { !said.isDisjoint(with: $0.1) }.map(\.0)
    guard isCircle != isSquare, let color = named.first, named.count == 1 else { return nil }
    form = isCircle ? .circle : .square
    self.color = color
    side = said.contains(byLanguage("esquerda", "left")) ? -1 : said.contains(byLanguage("direita", "right")) ? 1 : 0
  }
}

extension ReflexParser {
  static let mostTime = 300
  static let usualTime = 60
  static let amounts = [
    "um": 1, "uma": 1, "dois": 2, "duas": 2, "tres": 3, "quatro": 4, "cinco": 5, "dez": 10, "quinze": 15, "vinte": 20, "trinta": 30, "quarenta": 40,
    "cinquenta": 50, "sessenta": 60,
  ]

  public func chase(in heard: Heard) -> Chase? {
    guard heard.pending == nil, !heard.disagreesOnNo, !heard.forbidsSomething else { return nil }
    return heard.wholeReadings.lazy.compactMap { chase(in: $0.text) }.first
  }

  func endsInAChase(_ heard: Heard) -> Bool {
    heard.wholeReadings.contains { pieces(in: $0.text).last.flatMap(chase(in:)) != nil }
  }

  func chase(in text: String) -> Chase? {
    if Language.isEnglish { return englishChase(in: text) }
    let said = words(text).joined(separator: " ")
    let coming = /^(?:assim que|logo que|quando) (?:aparecer|surgir) (?:um |uma |o |a )?(?:botao |link |opcao )?(.+?) (?:clica|clique|aperta|aperte)(?: nele| nela| em cima)?$/
    if let match = said.wholeMatch(of: coming) { return once(String(match.1)) }
    let pattern = /^(fica |fique |vai |va |continua |continue )?(?:clica|clique|clicar|clicando|aperta|aperte|apertar|apertando) (todos |todas |cada )?(?:em |no |na |nos |nas |o |a |os |as )*(todos |todas |cada )?(?:os |as )?(.+?)(?: (assim que|logo que|quando|sempre que|toda vez que|cada vez que|conforme|que) (?:ele |ela |eles |elas )?(?:aparecer|aparecerem|surgir|surgirem|for aparecendo|forem aparecendo))?(?: (?:por|durante) (\w+) (segundos?|minutos?))?$/
    guard let match = said.wholeMatch(of: pattern) else { return nil }
    let marker = match.5.map(String.init), isSteady = match.1 != nil || match.2 != nil || match.3 != nil
    let comesOnce = ["assim que", "logo que", "quando"].contains(marker ?? "")
    guard marker != nil || match.1 != nil else { return nil }
    let name = String(match.4)
    guard isOneOrder("clica em \(name)") else { return nil }
    guard ShapeName(name) != nil else { return comesOnce && !isSteady ? once(name) : nil }
    let seconds = match.6.flatMap { Int($0) ?? Self.amounts[String($0)] }.map { min($0, Self.mostTime) * (match.7?.hasPrefix("minuto") == true ? 60 : 1) }
    return Chase(target: .shape(name), times: comesOnce && !isSteady ? 1 : nil, limit: .seconds(min(seconds ?? Self.usualTime, Self.mostTime)))
  }

  func isOneOrder(_ text: String) -> Bool { pieces(in: text).count == 1 }

  func once(_ name: String) -> Chase? {
    guard case .click(let label) = parse(byLanguage("clica em ", "click ") + name), (1...5).contains(words(label).count), isOneOrder(byLanguage("clica em ", "click ") + name) else { return nil }
    return Chase(target: ShapeName(label) == nil ? .named(label) : .shape(label), times: 1, limit: .seconds(ShapeName(label) == nil ? Self.mostTime : Self.usualTime))
  }
}

extension Engine {
  private static let quickLook = Duration.milliseconds(100)
  private static let calmLook = Duration.milliseconds(300)
  private static let quickTime = Duration.seconds(10)

  func pursue(_ chase: Chase, history: inout [String], followUps: FollowUps) async throws -> Outcome? {
    switch chase.target {
    case .shape(let name): try await pursue(shape: name, chase, history: &history, followUps: followUps)
    case .named(let name): try await pursue(named: name, for: chase.limit, followUps: followUps)
    }
  }

  private func pursue(shape name: String, _ chase: Chase, history: inout [String], followUps: FollowUps) async throws -> Outcome? {
    guard await hands.canSee() else { return nil }
    let app = await hands.frontmostAppID(), policy = policy
    guard !policy.blocks(app: app) else { return .blocked }
    await companion.tell(tr("Clicando em “\(name)” quando aparece", "Clicking “\(name)” when it appears"))
    let signal = { @Sendable in !followUps.isEmpty ? ChaseSignal.stop : followUps.isPaused ? .hold : .go }
    let clicks: Int?
    do {
      clicks = try await hands.chase(chase, signal: signal, mayClick: { policy.verdict(for: .click($0.isEmpty ? name : $0), frontmostApp: app) == .allow })
    } catch is SecureFieldRefused {
      return .blocked
    }
    guard let count = clicks else { return nil }
    guard followUps.isEmpty else {
      if count > 0 { history.append("cliquei \(count) vezes em “\(name)”") }
      return nil
    }
    return .done(count == 0 ? tr("Não vi nenhum “\(name)” aparecer.", "I didn't see any “\(name)” appear.") : count == 1 ? tr("Cliquei uma vez.", "I clicked once.") : tr("Cliquei \(count) vezes.", "I clicked \(count) times."))
  }

  private func pursue(named name: String, for limit: Duration, followUps: FollowUps) async throws -> Outcome? {
    let app = await hands.frontmostAppID()
    guard !policy.blocks(app: app) else { return .blocked }
    await companion.tell(tr("Esperando “\(name)” aparecer", "Waiting for “\(name)” to appear"))
    let start = ContinuousClock.now
    var isLate = false, appName = ""
    while .now - start < limit {
      try Task.checkCancellation()
      let screen = await hands.frontmostAppID() == app ? try await hands.snapshot() : nil
      let hasWaited = try await waitOut(followUps)
      guard followUps.isEmpty else { return nil }
      if hasWaited { continue }
      if let screen, screen.appID == app { appName = screen.appName }
      if let screen, screen.appID == app, case .found(let item) = matchTarget(name, in: screen.elements.filter { $0.role != "text" }) {
        switch try await attempt(.clickRef(item.ref), on: screen, in: FrontApp(id: screen.appID, name: screen.appName)) {
        case .performed, .unseen, .different: return .done(tr("Cliquei em “\(shortName(item.label))”", "I clicked “\(shortName(item.label))”") + (isLate ? tr(" assim que apareceu", " as soon as it appeared") : "") + ".")
        case .ended(let outcome): return outcome
        case .stale: break
        }
      }
      isLate = true
      try await Task.sleep(for: .now - start < Self.quickTime ? Self.quickLook : Self.calmLook)
    }
    let minutes = limit.components.seconds / 60
    return .failed(tr("“\(name)” não apareceu em \(minutes) minutos\(appName.isEmpty ? "" : " no app \(appName)").", "“\(name)” didn't appear in \(minutes) minutes\(appName.isEmpty ? "" : " in \(appName)")."))
  }
}
