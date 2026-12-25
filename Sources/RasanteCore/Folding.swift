import Foundation

/// Minúsculas, sem acento e com um espaço entre palavras: a forma em que fala e tela são comparadas.
func fold(_ text: String) -> String {
  text.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "pt_BR"))
    .split(whereSeparator: \.isWhitespace)
    .joined(separator: " ")
}

/// As palavras do texto já normalizado, sem pontuação.
func words(_ text: String) -> [String] {
  fold(text).split { !$0.isLetter && !$0.isNumber }.map(String.init)
}

/// Só o que se ouve: "e-mail" e "email" são o mesmo som, e "y" soa como "i".
func letters(_ text: String) -> [Character] {
  fold(text).filter { $0.isLetter || $0.isNumber }.map { $0 == "y" ? "i" : $0 }
}

/// Quantas letras é preciso trocar, pôr ou tirar para um virar o outro.
func editDistance(_ first: [Character], _ second: [Character]) -> Int {
  var previous = Array(0...second.count)
  for (row, letter) in first.enumerated() {
    var current = [row + 1]
    for (column, other) in second.enumerated() {
      current.append(min(previous[column] + (letter == other ? 0 : 1), previous[column + 1] + 1, current[column] + 1))
    }
    previous = current
  }
  return previous[second.count]
}
