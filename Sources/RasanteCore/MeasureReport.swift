public enum Quantile: CaseIterable, Sendable {
  case median, p90, p95, p99

  private var share: Double {
    switch self {
    case .median: 0.5
    case .p90: 0.9
    case .p95: 0.95
    case .p99: 0.99
    }
  }

  private var fewestSamples: Int {
    switch self {
    case .median: 1
    case .p90: 10
    case .p95: 20
    case .p99: 100
    }
  }

  public func of(_ values: [Double]) -> Double? {
    guard values.count >= fewestSamples else { return nil }
    let sorted = values.sorted()
    if self == .median, sorted.count.isMultiple(of: 2) { return (sorted[sorted.count / 2 - 1] + sorted[sorted.count / 2]) / 2 }
    return sorted[max(0, Int((Double(sorted.count) * share).rounded(.up)) - 1)]
  }
}

public struct MeasureReport {
  private let measures: [Measure]

  public init(_ measures: [Measure]) { self.measures = measures }

  private struct Group: Hashable {
    let build: String
    let platform: String
    let mode: Measure.Mode
  }

  private struct Start: Hashable {
    let model: String
    let isWarm: Bool
  }

  public var markdown: String {
    guard !measures.isEmpty else { return "Nenhuma medida ainda." }
    let groups = Dictionary(grouping: measures) { Group(build: $0.build, platform: $0.platform, mode: $0.mode) }
    let ordered = groups.sorted { ($0.value.map(\.date).max() ?? .distantPast) > ($1.value.map(\.date).max() ?? .distantPast) }
    return ordered.map { group, measures in
      (["## Versão de \(group.build) · \(group.platform) · \(group.mode == .voice ? "por voz" : "por texto")", ""] + table(measures) + [""] + stages(measures)
        + answers(measures) + [""] + resources(measures)).joined(separator: "\n")
    }.joined(separator: "\n\n") + "\n\n“poucas” quer dizer que faltam amostras: P90 pede 10, P95 pede 20 e P99 pede 100."
  }

  private func table(_ measures: [Measure]) -> [String] {
    ["| Tipo | Pedidos | Feitos | Na 1ª tentativa | Depois de tropeçar | 1º passo da IA | 1ª ação | Entre ações | Total: mediana | P90 | P95 | P99 | Chamadas | Imagens | US$ por feito |",
     "|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|"]
      + Measure.Kind.allCases.compactMap { kind in
        let mine = measures.filter { $0.kind == kind && $0.outcome != "ignored" }
        guard !mine.isEmpty else { return nil }
        let done = mine.filter(\.isDone), totals = done.map(\.total)
        let cells = [
          kind.name, "\(mine.count)", "\(done.count)", "\(done.count { !$0.isRecovered })", "\(done.count(where: \.isRecovered))",
          time(.median, mine.compactMap(\.firstStep)), time(.median, done.compactMap(\.firstAction)), time(.median, done.flatMap(\.gaps)),
          time(.median, totals), time(.p90, totals), time(.p95, totals), time(.p99, totals),
          "\(mine.map(\.rounds).reduce(0, +))", "\(mine.map(\.images).reduce(0, +))",
          done.isEmpty ? "—" : (mine.map(\.cost).reduce(0, +) / Double(done.count)).formatted(.number.precision(.fractionLength(5))),
        ]
        return "| \(cells.joined(separator: " | ")) |"
      }
  }

  private func stages(_ measures: [Measure]) -> [String] {
    ["| Etapa | Vezes | Média (ms) | Soma por pedido, mediana (ms) |", "|---|---|---|---|"] + Measure.Stage.allCases.compactMap { stage in
      let spent = measures.compactMap { $0.stages[stage.rawValue] }, times = spent.map(\.times).reduce(0, +)
      guard times > 0 else { return nil }
      let name = switch stage {
      case .screen: "ler a tela"
      case .photo: "fotografar"
      case .plan: "esperar a IA começar"
      case .aim: "mirar"
      case .act: "agir"
      case .confirm: "conferir o resultado"
      case .settle: "esperar a tela assentar"
      }
      return "| \(name) | \(times) | \(number(spent.map(\.total).reduce(0, +) / Double(times))) | \(time(.median, spent.map(\.total))) |"
    }
  }

  private func answers(_ measures: [Measure]) -> [String] {
    let starts = Dictionary(grouping: measures.flatMap(\.calls)) { Start(model: $0.model.replacing("claude-", with: ""), isWarm: $0.usage.cacheRead > 0) }
    guard !starts.isEmpty else { return [] }
    let ordered = starts.sorted { ($0.key.model, $0.key.isWarm ? 1 : 0) < ($1.key.model, $1.key.isWarm ? 1 : 0) }
    return ["", "| Modelo | Partida | Respostas | Até começar: mediana (ms) | P90 | P95 |", "|---|---|---|---|---|---|"] + ordered.map { start, calls in
      let times = calls.compactMap(\.firstToken)
      return "| \(start.model) | \(start.isWarm ? "quente" : "fria") | \(calls.count) | \(time(.median, times)) | \(time(.p90, times)) | \(time(.p95, times)) |"
    } + ["", "Na partida quente, as instruções já estavam guardadas do lado da IA; na fria, foram inteiras."]
  }

  private func resources(_ measures: [Measure]) -> [String] {
    let tokens = measures.map(\.tokens)
    return [
      "Processador por pedido: \(time(.median, measures.map(\.cpu))) ms. Memória: \(time(.median, measures.map(\.memory))) MB. Energia por pedido: \(time(.median, measures.compactMap(\.energy))) mJ.",
      "Tokens: \(tokens.map(\.input).reduce(0, +)) de entrada e \(tokens.map(\.output).reduce(0, +)) de saída, em \(measures.map(\.calls.count).reduce(0, +)) respostas.",
    ]
  }

  private func time(_ quantile: Quantile, _ values: [Double]) -> String {
    if values.isEmpty { return "—" }
    return quantile.of(values).map(number) ?? "poucas"
  }

  private func number(_ value: Double) -> String { value.formatted(.number.precision(.fractionLength(0))) }
}
