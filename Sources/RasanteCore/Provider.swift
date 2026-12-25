import Foundation

public struct AIModel: Equatable, Identifiable, Sendable {
  public let id: String
  public let name: String
  public let detail: String
}

public enum Provider: String, CaseIterable, Identifiable, Sendable {
  case claude, chatGPT, gemini

  public var id: String { rawValue }

  public var name: String {
    switch self {
    case .claude: "Claude"
    case .chatGPT: "ChatGPT"
    case .gemini: "Gemini"
    }
  }

  public var models: [AIModel] {
    switch self {
    case .claude: [
      AIModel(id: "claude-haiku-5-5", name: "Haiku 5.5", detail: tr("o mais rápido e barato", "the fastest and cheapest")),
      AIModel(id: "claude-sonnet-5-6", name: "Sonnet 5.6", detail: tr("equilibrado", "balanced")),
      AIModel(id: "claude-opus-5-6", name: "Opus 5.6", detail: tr("o mais capaz", "the most capable")),
    ]
    case .chatGPT: [
      AIModel(id: "gpt-6-luna", name: "GPT-6 Luna", detail: tr("o mais barato", "the cheapest")),
      AIModel(id: "gpt-6.1-terra", name: "GPT-6.1 Terra", detail: tr("equilibrado", "balanced")),
      AIModel(id: "gpt-6.2-sol", name: "GPT-6.2 Sol", detail: tr("mais capaz", "more capable")),
      AIModel(id: "gpt-6.3-astra", name: "GPT-6.3 Astra", detail: tr("o mais capaz e o mais caro", "the most capable and most expensive")),
    ]
    case .gemini: [
      AIModel(id: "gemini-3.5-flash-lite", name: "Gemini 3.5 Flash-Lite", detail: tr("o mais barato", "the cheapest")),
      AIModel(id: "gemini-3.6-flash", name: "Gemini 3.6 Flash", detail: tr("equilibrado", "balanced")),
      AIModel(id: "gemini-3.8-flash", name: "Gemini 3.8 Flash", detail: tr("o mais capaz", "the most capable")),
    ]
    }
  }

  var home: URL {
    switch self {
    case .claude: URL(string: "https://api.anthropic.com/")!
    case .chatGPT: URL(string: "https://api.openai.com/")!
    case .gemini: URL(string: "https://generativelanguage.googleapis.com/")!
    }
  }

  var wire: any Wire {
    switch self {
    case .claude: ClaudeWire()
    case .chatGPT: ChatGPTWire()
    case .gemini: GeminiWire()
    }
  }

  var countsInThousandths: Bool { self == .gemini }

  func model(for tier: Tier) -> String {
    switch (self, tier) {
    case (.claude, .quick): "claude-haiku-5-5"
    case (.claude, .prompt): "claude-sonnet-5-5"
    case (.claude, .steady): "claude-sonnet-5-6"
    case (.claude, .strong): "claude-opus-5-6"
    case (.chatGPT, .quick): "gpt-6-luna"
    case (.chatGPT, .prompt), (.chatGPT, .steady): "gpt-6.1-terra"
    case (.chatGPT, .strong): "gpt-6.2-sol"
    case (.gemini, .quick): "gemini-3.5-flash-lite"
    case (.gemini, .prompt), (.gemini, .steady): "gemini-3.6-flash"
    case (.gemini, .strong): "gemini-3.8-flash"
    }
  }
}

public struct ModelChoice: Equatable, Sendable {
  public let provider: Provider
  public let model: AIModel?

  public init(_ provider: Provider, model id: String? = nil) {
    self.provider = provider
    model = provider.models.first { $0.id == id }
  }

  public var name: String { model?.name ?? tr("\(provider.name) automático", "\(provider.name) automatic") }
}

enum Tier { case quick, prompt, steady, strong }

public struct ChosenBrain: Brain {
  private let pick: @Sendable () -> any Brain

  public init(_ pick: @escaping @Sendable () -> any Brain) { self.pick = pick }

  public func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, Error> { pick().plan(for: request) }
}
