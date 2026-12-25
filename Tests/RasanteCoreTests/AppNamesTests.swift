import Testing
@testable import RasanteCore

struct AppNamesTests {
  private let parser = ReflexParser(installedApps: [
    "Google Chrome", "Visual Studio Code", "Code Signing Helper", "Xcode", "Microsoft Word", "Microsoft Excel", "Notas", "Safari",
  ])

  @Test(arguments: [
    ("abre o Chrome", "Google Chrome"), ("abre o Code", "Visual Studio Code"), ("abre o Visual Studio", "Visual Studio Code"),
    ("abre o Excel", "Microsoft Excel"), ("abre o Xcode", "Xcode"),
  ])
  func aPartOfTheNameIsEnoughWhenOnlyOneAppHasIt(said: String, app: String) {
    #expect(parser.parse(said) == .openApp(app))
  }

  @Test(arguments: ["abre a Microsoft", "abre o Spotify"])
  func neverGuessesBetweenAppsNorInventsOne(said: String) {
    #expect(parser.parse(said) == nil)
  }

  /// "imagem" ali é palavra comum: a pessoa quer abrir a imagem que está na tela.
  @Test(arguments: ["abre a imagem", "abre o texto"])
  func anOrdinaryWordInsideANameIsNotTheApp(said: String) {
    #expect(ReflexParser(installedApps: ["Captura de Imagem", "Editor de Texto"]).parse(said) == nil)
  }

  @Test(arguments: [
    ("Abre as notas e escreve comprar leite.", "Notas"), ("abre o Chrome e procura gatos", "Google Chrome"),
    ("Abriu um safári e", "Safari"), ("vai para o Safari depois volta a página", "Safari"),
    ("Abre o Chrome procura o telefone da farmácia", "Google Chrome"), ("abre as notas, escreve comprar leite", "Notas"),
  ])
  func findsTheAppToOpenBeforeTheRestOfTheSentence(said: String, app: String) {
    #expect(parser.appToOpenFirst(in: said) == app)
  }

  @Test(arguments: ["abre o Safari", "abre as notas da reunião", "fecha o Safari e abre as Notas", "abre a porta e entra", "abre", "abre a busca do Safari"])
  func leavesTheOthersForTheEndOfTheSentence(said: String) {
    #expect(parser.appToOpenFirst(in: said) == nil)
  }
}
