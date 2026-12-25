import CoreGraphics
import Foundation

/// Por que não dá para olhar a tela agora. O texto aparece para a pessoa.
public enum SightRefused: LocalizedError, Equatable {
  case passwords, notAllowed, failed

  public var errorDescription: String? {
    switch self {
    case .passwords: tr("Há um app de senhas à vista, e assim eu não olho a tela. Esconda ele e peça de novo.", "A password app is showing, so I won't look at the screen. Hide it and ask again.")
    case .notAllowed: tr("Falta me deixar ver a tela em Ajustes do Sistema › Privacidade e Segurança › Gravação de Tela.", "I still need permission to see the screen, in System Settings › Privacy & Security › Screen Recording.")
    case .failed: tr("Não consegui ver a tela agora. Peça de novo.", "I couldn't see the screen just now. Ask again.")
    }
  }
}

/// Algo que só se acha olhando. As medidas contam de cima para baixo, a partir da tela principal, como as do mouse.
public struct Spot: Equatable, Sendable {
  public let name: String
  /// Sem tamanho quando é só um ponto.
  public let area: CGRect
  public let click: MouseClick

  public init(name: String, area: CGRect, click: MouseClick = .single) {
    self.name = name
    self.area = area
    self.click = click
  }

  private static let smallestSide = 48.0

  var center: CGPoint { CGPoint(x: area.midX, y: area.midY) }
  /// A área a contornar. Um ponto sozinho não se vê.
  var outline: CGRect { area.insetBy(dx: min(0, (area.width - Self.smallestSide) / 2), dy: min(0, (area.height - Self.smallestSide) / 2)) }
}

/// A foto de uma tela. Só existe na memória, enquanto o pedido dura.
public struct ScreenPhoto: Equatable, Sendable {
  /// Em grays, o que o próprio Rasante desenhou.
  public static let own: Int16 = -1
  /// O lado, em pontos da foto, de cada quadradinho de grays.
  public static let cell = 4
  /// Um cursor piscando ou o relógio mudando ficam abaixo disto.
  private static let fewestChanged = 5, smallestChange = 20
  /// O cursor piscando num campo ocupa uma ou duas colunas de quadradinhos. Uma palavra, mais.
  private static let fewestColumns = 3
  /// Os limites do modelo. Uma foto maior seria encolhida lá, e os pontos dele não bateriam com os da tela.
  private static let longestSide = 2576, mostTiles = 4784, tile = 28
  /// Na medição, com 1456 pontos ele acertou 49 de 50 lugares, o mesmo que com 1920. Numa tela muito larga, isso é pouco.
  private static let usualSide = 1456.0, smallestScale = 0.55

  public let jpeg: Data
  public let width: Int, height: Int
  /// O lugar desta tela entre as outras.
  public let frame: CGRect
  /// Se é só um pedaço da tela, visto de perto.
  public let isCloseUp: Bool
  /// Se há um anel desenhado onde o mouse está.
  public let showsMouse: Bool
  /// A tela em cinza e bem pequena, para saber se ela mudou.
  let grays: [Int16]

  public init(jpeg: Data, width: Int, height: Int, frame: CGRect, grays: [Int16], isCloseUp: Bool = false, showsMouse: Bool = false) {
    self.jpeg = jpeg
    self.width = width
    self.height = height
    self.frame = frame
    self.isCloseUp = isCloseUp
    self.showsMouse = showsMouse
    self.grays = grays
  }

  var inThousandths: ScreenPhoto { ScreenPhoto(jpeg: jpeg, width: 1000, height: 1000, frame: frame, grays: grays, isCloseUp: isCloseUp, showsMouse: showsMouse) }

  /// O tamanho da foto para uma tela deste tamanho.
  public static func size(for screen: CGSize) -> (width: Int, height: Int) {
    let long = max(screen.width, screen.height, 1)
    return fitting(screen, scale: min(1, max(usualSide / long, smallestScale)))
  }

  private static func fitting(_ screen: CGSize, scale: Double) -> (width: Int, height: Int) {
    var scale = min(scale, Double(longestSide) / max(screen.width, screen.height, 1))
    while true {
      let width = max(1, Int((screen.width * scale).rounded())), height = max(1, Int((screen.height * scale).rounded()))
      if ((width + tile - 1) / tile) * ((height + tile - 1) / tile) <= mostTiles { return (width, height) }
      scale *= 0.99
    }
  }

  /// O tamanho da foto de um pedaço da tela. scale é quantos pontos de verdade a tela tem em cada ponto dela.
  public static func closeUpSize(for area: CGSize, scale: Double) -> (width: Int, height: Int) { fitting(area, scale: scale) }

  /// O ponto da foto em que fica um lugar da tela. nil se ele está fora dela.
  func pixel(of place: CGPoint) -> CGPoint? {
    guard frame.contains(place) else { return nil }
    return CGPoint(x: ((place.x - frame.minX) / frame.width * Double(width)).rounded(), y: ((place.y - frame.minY) / frame.height * Double(height)).rounded())
  }

  /// Onde fica na tela um ponto da foto. nil quando ele cai longe dela.
  func place(_ x: Double, _ y: Double) -> CGPoint? {
    let slack = 0.02
    let across = x / Double(width), down = y / Double(height)
    guard (-slack...1 + slack).contains(across), (-slack...1 + slack).contains(down) else { return nil }
    // O último ponto da tela, e não o primeiro da tela ao lado.
    return CGPoint(x: frame.minX + min(max(across * frame.width, 0), frame.width - 1), y: frame.minY + min(max(down * frame.height, 0), frame.height - 1))
  }

  /// Como hasChanged, para uma foto em tamanho natural, em que até o cursor piscando passa do mínimo.
  public func hasChangedWidely(since before: ScreenPhoto) -> Bool {
    guard grays.count == before.grays.count else { return true }
    let across = max(1, width / Self.cell)
    var columns: Set<Int> = []
    for index in grays.indices where abs(Int(grays[index]) - Int(before.grays[index])) > Self.smallestChange {
      columns.insert(index % across)
      if columns.count == Self.fewestColumns { return true }
    }
    return false
  }

  public func hasChanged(since before: ScreenPhoto) -> Bool {
    guard grays.count == before.grays.count else { return true }
    var changed = 0
    for (now, then) in zip(grays, before.grays) where now != Self.own && then != Self.own && abs(Int(now) - Int(then)) > Self.smallestChange {
      changed += 1
      if changed == Self.fewestChanged { return true }
    }
    return false
  }
}

extension ReflexParser {
  private static let firstWords = 4

  /// Se o pedido fala de algo que só se acha olhando. Conversa sobre "a blusa azul" não conta: falta o pedido.
  func needsEyes(_ heard: Heard) -> Bool {
    heard.readings.contains { reading in
      let said = words(reading.asCount ?? reading.text)
      let isQuestion = Self.isQuestion(said)
      let start = said.prefix(Self.firstWords)
      if !Self.placeWords.isDisjoint(with: start), !Self.isDictation(said[...]) { return true }
      let isAsking = isQuestion || !Self.lookingWords.isDisjoint(with: start) && !Self.isDictation(said[...])
      if isAsking, !Self.movingWords.isDisjoint(with: said) { return true }
      return !Self.visualWords.isDisjoint(with: said) && (isQuestion || !Self.isDictation(said[...]))
        && start.contains { Self.requestVerbs.contains($0) || Self.nounLikeVerbs.contains($0) || Self.lookingWords.contains($0) }
    }
  }

  /// "O que diz esse gráfico" é uma pergunta. "Diz que a blusa é azul" é um texto para escrever.
  private static func isQuestion(_ said: [String]) -> Bool { Language.isEnglish ? said.first.map(["what", "whats", "which"].contains) ?? false : said.first == "que" || ["o", "para", "por"].contains(said.first) && said.dropFirst().first == "que" }

  /// Se a frase aponta para algo com o mouse, como em "o que é isso aqui".
  func pointsWithMouse(_ heard: Heard) -> Bool {
    heard.readings.contains { reading in
      let said = words(reading.text)
      return !Self.hereWords.isDisjoint(with: said) && (Self.isQuestion(said) || !Self.isDictation(said[...]))
    }
  }

  /// "Esta" fica de fora: quase sempre é "está".
  private static let hereWords = Worded([
    "aqui", "isso", "isto", "esse", "essa", "este", "nesse", "nessa", "neste", "nesta", "disso", "disto", "desse", "dessa", "deste", "desta",
  ], english: ["here", "this", "that", "these", "those"])
  /// Arrastar, desenhar e ensinar pedem um lugar na foto.
  private static let placeWords = Worded([
    "arrasta", "arraste", "arrastar", "desenha", "desenhe", "desenhar", "rabisca", "rabisque", "circula", "circule", "circular", "contorna", "contorne",
    "sublinha", "sublinhe", "risca", "risque", "ensina", "ensine", "ensinar",
  ], english: ["drag", "draw", "sketch", "doodle", "circle", "outline", "underline", "teach"])
  private static let movingWords = Worded([
    "video", "filme", "animacao", "jogo", "andando", "mexendo", "movendo", "girando", "piscando", "correndo", "passando", "acontecendo", "miuda", "miudo", "letrinha", "letrinhas",
  ], english: [
    "video", "movie", "animation", "game", "walking", "moving", "spinning", "blinking", "running", "passing", "happening", "tiny", "playing",
  ])
  private static let lookingWords = Worded([
    "mostra", "mostre", "acha", "ache", "encontra", "encontre", "pega", "pegue", "joga", "jogue", "qual", "quais", "quanto", "quantos", "quantas",
    "onde", "cade", "que", "quem", "como", "ve", "veja", "olha", "olhe", "le", "leia",
  ], english: [
    "show", "find", "locate", "get", "grab", "which", "what", "how", "where", "who", "see", "look", "read", "is", "are", "does",
  ])
  /// "Rosa" fica de fora: quase sempre é nome de gente.
  private static let visualWords = Worded([
    "azul", "azuis", "vermelho", "vermelha", "vermelhos", "vermelhas", "verde", "verdes", "amarelo", "amarela", "amarelos", "amarelas",
    "laranja", "roxo", "roxa", "preto", "preta", "branco", "branca", "cinza", "marrom", "colorido", "colorida", "cor", "cores",
    "circulo", "circulos", "bolinha", "bolinhas", "bola", "quadrado", "quadrados", "quadradinho", "triangulo", "retangulo", "estrela", "estrelinha",
    "seta", "setinha", "coracao", "coracaozinho", "engrenagem", "lupa", "sininho", "desenho", "figura", "imagem", "imagens", "foto", "fotos",
    "icone", "icones", "simbolo", "logo", "logotipo", "grafico", "graficos", "mapa", "tela", "aparece", "aparecendo", "vendo",
  ], english: [
    "blue", "red", "green", "yellow", "orange", "purple", "black", "white", "gray", "grey", "brown", "pink", "colorful", "colored", "color", "colors", "colour",
    "circle", "circles", "dot", "dots", "ball", "square", "squares", "triangle", "rectangle", "star", "arrow", "heart", "gear", "cog", "magnifier", "magnifying",
    "bell", "drawing", "figure", "image", "images", "picture", "pictures", "photo", "photos", "icon", "icons", "symbol", "logo", "chart", "charts", "graph",
    "graphs", "map", "screen", "appears", "showing", "seeing",
  ])
}

extension BrainRequest {
  /// Se fala de mostrar, desenhar, ensinar ou avisar. Com uma foto ou o mouse em jogo, também pode ser.
  var isAboutShowing: Bool {
    !photos.isEmpty || pointer != nil || ([utterance, otherReading, pending?.request].compactMap(\.self) + later).contains(where: Self.speaksOfShowing)
  }

  static func speaksOfShowing(_ text: String) -> Bool {
    let said = words(text)
    return !showingWords.isDisjoint(with: said) || byLanguage([["quando"], ["assim", "que"]], [["when"], ["whenever"], ["once"], ["as", "soon", "as"]]).contains(where: said.starts)
  }

  private static let showingWords = Worded([
    "mostra", "mostre", "mostrar", "ensina", "ensine", "ensinar", "guia", "guie", "passo", "explica", "explique", "aponta", "aponte", "destaca", "destaque",
    "desenha", "desenhe", "desenhar", "desenho", "desenhos", "rabisca", "rabisque", "circula", "circule", "contorna", "contorne", "sublinha", "sublinhe", "risca", "risque",
    "seta", "setas", "avisa", "avise", "avisar", "chama", "chame", "vigia", "vigie", "olho", "aproxima", "aproxime",
  ], english: [
    "show", "showing", "teach", "guide", "step", "steps", "explain", "point", "highlight", "draw", "drawing", "drawings", "sketch", "circle", "outline",
    "underline", "arrow", "arrows", "notify", "warn", "alert", "call", "watch", "tell", "zoom", "remind",
  ])
}

extension CGRect {
  func isAlmost(_ other: CGRect) -> Bool {
    let shared = intersection(other)
    return shared.width * shared.height * 3 >= width * height + other.width * other.height
  }
}
