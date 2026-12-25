import AppKit
import Testing
import WebKit
@testable import Rasante

extension ScreenTests {
  @MainActor struct CheckPageTests {
    init() { _ = NSApplication.shared }

    private func open() async throws -> WKWebView {
      let view = WKWebView(frame: CGRect(x: 0, y: 0, width: 1200, height: 800))
      view.loadHTMLString(Check.page, baseURL: URL(string: "https://teste.invalid/"))
      for _ in 0..<200 {
        if try await view.evaluateJavaScript("document.readyState === 'complete' && !!document.querySelector('td')") as? Bool == true { return view }
        try await Task.sleep(for: .milliseconds(20))
      }
      Issue.record("a página não abriu")
      return view
    }

    private func count(_ view: WKWebView) async throws -> String { try await view.evaluateJavaScript("document.getElementById('count').textContent") as? String ?? "" }

    @Test func thePageTellsWhatHappenedToIt() async throws {
      let view = try await open()
      #expect(try await count(view) == "página 1, azul 0, cliques 0, rolagem 0")
      _ = try await view.evaluateJavaScript("document.querySelectorAll('button')[0].click(); document.querySelectorAll('button')[1].click(); 0")
      #expect(try await count(view) == "página 1, azul 1, cliques 1, rolagem 0")
    }

    @Test func thereIsOnlyOneBlueButtonAndAFullScreenOfItems() async throws {
      let view = try await open()
      let blue = try await view.evaluateJavaScript("[...document.querySelectorAll('button')].filter(b => getComputedStyle(b).backgroundColor === 'rgb(13, 110, 253)').map(b => b.textContent).join()") as? String
      #expect(blue == "Continuar")
      let shown = try await view.evaluateJavaScript("[...document.querySelectorAll('td')].filter(c => c.getBoundingClientRect().top < innerHeight).length") as? Int ?? 0
      #expect((120...260).contains(shown))
      #expect(try await view.evaluateJavaScript("[...document.querySelectorAll('td')].find(c => c.textContent === 'Pedido 120').getBoundingClientRect().top > innerHeight") as? Bool == true)
    }
  }
}
