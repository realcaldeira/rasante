import Foundation

public struct LabelCorrection: Codable, Equatable, Sendable {
  public let appID: String
  public let spoken: String
  public let label: String

  public init(appID: String, spoken: String, label: String) {
    self.appID = appID
    self.spoken = spoken
    self.label = label
  }
}

extension ReflexParser {
  func recoveredLabel(_ heard: Heard, among labels: [String]) -> String? {
    guard !Language.isEnglish, heard.readings.count == 2, heard.readings.allSatisfy({ !$0.hasNo }),
          let short = heard.readings.first(where: { $0.length == 1 }),
          let long = heard.readings.first(where: { $0.length >= 3 }),
          words(long.text).starts(with: ["e", "em"]), words(long.text).dropFirst(2).first == words(short.text).first else { return nil }
    let exact = labels.filter { words($0) == words(short.text) }
    return exact.count == 1 ? exact.first : nil
  }

  func correctedLabel(_ heard: Heard, in screen: Snapshot, corrections: [LabelCorrection]) -> String? {
    let readings = heard.readings
    guard !readings.isEmpty, readings.allSatisfy({ !$0.hasNo }), heard.pending == nil else { return nil }
    let labels = screen.elements.filter { $0.isEnabled && !$0.isSecure && ["button", "radio", "link", "item", "menu", "toggle", "checkbox"].contains($0.role) }
    if let name = recoveredLabel(heard, among: labels.map(\.label)),
       SafetyPolicy().verdict(for: .click(name), frontmostApp: screen.appID) == .allow { return name }
    let candidates = readings.compactMap { reading -> String? in
      guard case .click(let label) = parse(reading.text) else { return nil }
      return label
    }
    guard candidates.count == readings.count, candidates.allSatisfy({ label in
      !labels.contains { words($0.label) == words(label) }
    }) else { return nil }
    let matches = candidates.compactMap { name -> String? in
      let saved = corrections.filter { $0.appID == screen.appID && words($0.spoken) == words(name) }
      let sound = letters(name)
      let options = labels.filter { item in
        if saved.count == 1 { return words(item.label) == words(saved[0].label) }
        guard saved.isEmpty, (6...36).contains(sound.count), abs(letters(item.label).count - sound.count) <= 1,
              words(item.label).count == words(name).count else { return false }
        return editDistance(sound, letters(item.label)) == 1
      }
      guard options.count == 1, let option = options.first,
            SafetyPolicy().verdict(for: .click(option.label), frontmostApp: screen.appID) == .allow else { return nil }
      return option.label
    }
    guard matches.count == candidates.count, Set(matches).count == 1 else { return nil }
    return matches.first
  }

  func visualReading(_ heard: Heard, labels: [String]) -> Heard {
    guard !Language.isEnglish, heard.pending == nil, !heard.readings.contains(where: \.hasNo) else { return heard }
    let colors = ["azul", "verde", "vermelho", "amarelo", "roxo", "preto", "branco", "laranja"]
    let choices = heard.readings.compactMap { reading -> String? in
      guard case .click(let name) = parse(reading.text), !labels.contains(where: { words($0) == words(name) }) else { return nil }
      let parts = words(name)
      guard parts.count == 2, ["circo", "ciclo", "circulo"].contains(parts[0]), colors.contains(parts[1]) else { return nil }
      return parts[1]
    }
    guard choices.count == heard.readings.count, Set(choices).count == 1, let color = choices.first else { return heard }
    return Heard("Clica no círculo \(color)")
  }
}
