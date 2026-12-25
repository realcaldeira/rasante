import Testing
@testable import RasanteCore

struct ReflexParserTests {
  let parser = ReflexParser(installedApps: ["Mail", "Notas", "Google Chrome", "Ajustes do Sistema"])

  @Test(arguments: [
    ("abre o Mail", Step.openApp("Mail")),
    ("Abra o Google Chrome, por favor.", .openApp("Google Chrome")),
    ("abrir notas", .openApp("Notas")),
    ("vai para os ajustes do sistema", .openApp("Ajustes do Sistema")),
    ("clica em Salvar", .click("Salvar")),
    ("Clique no botão Enviar convite.", .click("Enviar convite")),
    ("clique em Salvar e fechar", .click("Salvar e fechar")),
    ("desce a página", .scroll(.down)),
    ("sobe", .scroll(.up)),
    ("Desce um pouco a página.", .scroll(.down)),
    ("desce mais um pouquinho", .scroll(.down)),
    ("sobe um pouco para cima, por favor", .scroll(.up)),
    ("salva", .key("cmd+s")),
    ("Desfaz.", .key("cmd+z")),
    ("para", .stop),
    ("Pare!", .stop),
    ("cancela", .stop),
  ])
  func resolvesDirectCommand(utterance: String, expected: Step) {
    #expect(parser.parse(utterance) == expected)
  }

  @Test func typesTheTextExactlyAsSpoken() {
    #expect(parser.parse("Digita Pão, leite e café") == .type("Pão, leite e café"))
  }

  @Test(arguments: [
    "abre o relatório de vendas",
    "desce até o fim da página",
    "sobe o arquivo para a nuvem",
    "desce para cima",
    "abre o Mail e responde o João",
    "não clica em Salvar",
    "para o João, escreve que chego às 9",
    "salva o arquivo como relatório",
    "qual é a previsão do tempo",
    "clica",
    "",
  ])
  func leavesEverythingElseToTheModel(utterance: String) {
    #expect(parser.parse(utterance) == nil)
  }

  @Test(arguments: [
    ("abre o Mail e rola para baixo", [Step.openApp("Mail"), .scroll(.down)]),
    ("Clica em Salvar, depois abre o Mail e digita bom dia e boa sorte", [.click("Salvar"), .openApp("Mail"), .type("bom dia e boa sorte")]),
    ("desce, desce e salva", [.scroll(.down), .scroll(.down), .key("cmd+s")]),
  ])
  func severalCommandsInOneSentence(said: String, steps: [Step]) {
    #expect(ReflexParser(installedApps: ["Mail"]).sequence(in: Heard(said)) == steps)
  }

  @Test(arguments: ["clica em Termos e condições", "clica e enviar", "abre o Mail e responde a Ana", "rola para baixo", "salva e para", "digita sal e desce"])
  func aSentenceWithAnythingElseIsNotASequence(said: String) {
    #expect(ReflexParser(installedApps: ["Mail"]).sequence(in: Heard(said)) == [])
  }
}
