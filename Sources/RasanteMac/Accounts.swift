import Foundation
import RasanteCore

public final class Accounts: Sendable {
  public let chatGPT: ChatGPTSignIn
  private let claude = BrowserSignIn()
  private let route: Route?

  public init(chatGPT: ChatGPTSignIn = ChatGPTSignIn(), route: Route? = nil) {
    self.chatGPT = chatGPT
    self.route = route
  }

  public func credential(for provider: Provider) async -> Credential? {
    if let key = KeyVault.read(provider) { return .apiKey(key) }
    return switch provider {
    case .claude: await claude.token().map(Credential.token)
    case .chatGPT: await chatGPT.token().map(Credential.token)
    case .gemini: nil
    }
  }

  public func brain(for choice: ModelChoice) -> ModelBrain {
    ModelBrain(choice.provider, model: choice.model?.id, credential: { await self.credential(for: choice.provider) }, onRejected: { await self.reject(choice.provider) },
               owner: NSFullUserName, route: route)
  }

  private func reject(_ provider: Provider) async {
    switch provider {
    case .claude: await claude.forget()
    case .chatGPT: await chatGPT.reject()
    case .gemini: break
    }
  }
}
