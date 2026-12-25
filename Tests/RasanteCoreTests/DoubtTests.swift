import CoreGraphics
import Testing
@testable import RasanteCore

/// "Abre a conversa com a Ana", com Ana Lima e Ana Souza na tela: o modelo rápido abria a primeira.
struct DoubtTests {
  private func request(_ said: String, or other: String? = nil, on labels: [String], failures: Int = 0, screens: Int = 0, later: [String] = [], recent: [String] = []) -> BrainRequest {
    let elements = labels.enumerated().map { ScreenElement(ref: $0.offset + 1, role: "text", label: $0.element) }
    return BrainRequest(utterance: said, otherReading: other, snapshot: Snapshot(appID: "a", appName: "A", elements: elements), history: [],
                        failures: failures, screens: screens, later: later, recent: recent)
  }

  private func hesitates(_ said: String, or other: String? = nil, on labels: [String], choosing ref: Int = 1) -> Bool {
    request(said, or: other, on: labels).isForTheStrongModel(.step(.clickRef(ref)))
  }

  @Test func namesThatStartTheSameAreADoubt() {
    #expect(hesitates("abre a conversa com a Ana", on: ["Ana Lima", "Ana Souza"]))
    #expect(hesitates("abre o contrato", on: ["Fotos", "Contrato 2025.pdf", "Contrato 2026.pdf"], choosing: 3))
    #expect(hesitates("tira a camiseta", on: ["Remover camiseta azul", "Remover camiseta preta"]))
    // "Salva" e "Salvar" são a mesma palavra.
    #expect(hesitates("salva", on: ["Salvar como…", "Salvar tudo"]))
  }

  @Test func sayingWhichOneIsNotADoubt() {
    #expect(!hesitates("abre a conversa com a Ana Souza", on: ["Ana Lima", "Ana Souza"], choosing: 2))
    #expect(!hesitates("abre o contrato de 2026", on: ["Contrato 2025.pdf", "Contrato 2026.pdf"], choosing: 2))
    #expect(!hesitates("aumenta a quantidade", on: ["Quantidade: aumentar", "Quantidade: diminuir"]))
    #expect(!hesitates("clica no botão B", on: ["Botão A", "Botão B"], choosing: 2))
    #expect(!hesitates("abre o pedido 2", on: ["Pedido 1", "Pedido 2"], choosing: 2))
    // Basta um dos dois ouvidos ter entendido o sobrenome.
    #expect(!hesitates("abre a conversa com a Ana", or: "abre a conversa com a Ana Souza", on: ["Ana Lima", "Ana Souza"], choosing: 2))
    #expect(!request("abre a conversa com a Ana", on: ["Ana Lima", "Ana Souza"], later: ["a Souza"]).isForTheStrongModel(.step(.clickRef(2))))
  }

  @Test(arguments: [
    "Eu gráfico do relatório escreve no campo qual foi o melhor", "Milho relatório abre as mensagens", "Hoje a mensagem da Ana responde no campo que eu vou", "O preço do relatório anota na mensagem",
  ]) func anOrderAboutThisScreenIsNotDroppedAtOnce(_ said: String) {
    let labels = ["Relatório", "Mensagens", "Ana Lima"]
    #expect(request(said, on: labels).isForTheStrongModel(.ignore))
    #expect(request("Tem mais", or: said, on: labels).isForTheStrongModel(.ignore))
    #expect(!request(said, on: labels, failures: 1).isForTheStrongModel(.ignore))
  }

  @Test(arguments: [
    "então amanhã a gente vê isso com o João", "ela escreve no relatório toda semana", "quem abre o relatório é o chefe", "o relatório ficou muito bom", "você viu as mensagens dela", "ele não anota o relatório",
    "abre a porta para o cachorro", "escreve para ele qualquer hora", "a gente manda o relatório amanhã",
  ]) func talkNearbyDoesNotCallTheStrongModel(_ said: String) {
    #expect(!request(said, on: ["Relatório", "Mensagens", "Ana Lima"]).isForTheStrongModel(.ignore))
  }

  @Test(arguments: ["meu chefe pede o relatório e responde a mensagem sem ler", "a Carla abre as mensagens dela toda hora", "o gerente marca o pedido e some", "João fecha o relatório às seis",
                    "eu falei para ela abrir o relatório", "ele mandou apagar as mensagens", "a gente combinou de fechar o relatório na sexta", "minha mãe pediu para abrir as mensagens",
                    "na reunião o Pedro abre o relatório e mostra", "em casa a gente abre as mensagens cedo", "no mercado ela marca o pedido", "em casa meu irmão fecha o relatório", "em casa ninguém fecha o relatório",
                    "lá no trabalho eles copia tudo", "no fim do mês o chefe abre o relatório", "na reunião de ontem ela mandou abrir o relatório",
                    "na agenda a Ana cria um evento toda semana"])
  func talkThatNamesTheScreenIsDoubtedBeforeActing(_ said: String) {
    let one = request(said, on: ["Relatório", "Mensagens"])
    #expect(one.isForTheStrongModel(.step(.clickRef(1))))
    #expect(one.isForTheStrongModel(.step(.key("cmd+r"))))
    #expect(one.isForTheStrongModel(.tour(["Relatório", "Mensagens"])) && one.isForTheStrongModel(.yourTurn(.clickRef(1))) && one.isForTheStrongModel(.seek(.down, until: ["Relatório"])))
    #expect(!one.isForTheStrongModel(.step(.clickRef(1)), hasActed: true))
    #expect(!request(said, on: ["Relatório"], failures: 1).isForTheStrongModel(.step(.clickRef(1))))
    #expect(!request(said, on: ["Relatório"], screens: 1).isForTheStrongModel(.step(.clickRef(1))))
  }

  @Test(arguments: [
    "abre o relatório", "Pega o telefone da Elisa e coloca na observação", "Mostra os três botões e escreve do lado", "o primeiro não, abre o segundo", "Recife", "Quero três unidades", "você pode abrir o relatório",
    "Prefiro buscar no balcão", "agora o segundo", "por favor, abre o relatório", "Só os que são de Recife: marca como urgente", "eu quero que você abra o relatório", "o relatório, abre ele", "Circula o relatório e abre",
    "Ana Lima no nome", "dá para fechar o relatório?", "abre as mensagens que ela mandou", "fecha o relatório que a Ana pediu", "grava e escreve", "Turbina o relatório e depois abre as mensagens",
    "em arquivos cria as pastas faturas fotos e notas e move cada arquivo", "no Chrome abre uma aba nova", "nas mensagens responde o Fábio", "na lista de clientes marca a Ana como urgente", "na página do pedido clica em conferir",
    "no e-mail da Ana copia o telefone", "lá em cima clica em Ajuda", "ali do lado abre o menu", "na agenda cria um evento amanhã às dez", "agora em vendas escreve Recife na cidade",
    "aqui em cima clica em Ajuda", "nos pedidos abre o da Ana",
  ]) func aRequestIsNotTalk(_ said: String) {
    #expect(!request(said, on: ["Relatório", "Mensagens"]).isForTheStrongModel(.step(.clickRef(1))))
  }

  @Test func pointingAtSomethingNobodyAskedToSeeIsADoubt() {
    #expect(request("Marca a Elisa Prado como urgente", on: ["Elisa Prado"]).isForTheStrongModel(.step(.pointRef(1))))
    #expect(request("Marca a Elisa Prado como urgente", on: ["Elisa Prado"], failures: 1).isForTheStrongModel(.step(.pointRef(1))) == false)
  }

  @Test func pointingOnThePhotoOrDrawingIsTheSameDoubt() throws {
    let area = CGRect(x: 0, y: 0, width: 100, height: 20), circle = try #require(Sketch(.circle, path: [.zero, CGPoint(x: 100, y: 20)]))
    for step in [Step.pointAt(Spot(name: "Elisa Prado", area: area), Mark()), .draw(circle)] {
      #expect(request("Marca a Elisa Prado como urgente", on: ["Elisa Prado"]).isForTheStrongModel(.step(step)))
      #expect(!request("circula a Elisa Prado", on: ["Elisa Prado"]).isForTheStrongModel(.step(step)))
    }
  }

  @Test(arguments: ["mostra a Elisa Prado", "onde fica a Elisa Prado", "cadê a Elisa Prado", "qual é a Elisa Prado?", "circula a Elisa Prado"])
  func pointingAtWhatWasAskedForIsNotADoubt(_ said: String) {
    #expect(!request(said, on: ["Elisa Prado"]).isForTheStrongModel(.step(.pointRef(1))))
  }

  @Test func sayingItIsDoneWithNothingDoneIsADoubt() {
    let request = request("Marca a Elisa Prado como urgente", on: ["Elisa Prado"])
    #expect(request.isForTheStrongModel(.done("Marquei.")))
    #expect(!request.isForTheStrongModel(.done("Marquei."), hasActed: true))
  }

  @Test(arguments: ["quanto a Elisa deve", "a Elisa está em dia?", "me diz o telefone da Elisa", "lê a mensagem da Elisa", "quem deve mais", "resume essa página", "o que falta pagar", "como eu pago"])
  func answeringAQuestionIsNotADoubt(_ said: String) {
    #expect(!request(said, on: ["Elisa Prado"]).isForTheStrongModel(.done("Deve 200.")))
  }

  @Test(arguments: ["Marca a conta da Elisa como paga", "Apaga a soma da planilha", "Coloca essa conta como vencida", "Corrige a fala do João"])
  func aNounThatLooksLikeAQuestionIsNotOne(_ said: String) {
    #expect(request(said, on: ["Elisa Prado"]).isForTheStrongModel(.done("Pronto.")))
  }

  @Test(arguments: ["me conta o que a Elisa escreveu", "soma as contas da Elisa", "a conta da Elisa está paga?", "qual a soma das contas", "Elisa, conta quantos pedidos tem"])
  func theSameWordAsAVerbStillAsks(_ said: String) {
    #expect(!request(said, on: ["Elisa Prado"]).isForTheStrongModel(.done("São três.")))
  }

  @Test func aQuestionThatOnlyOneOfThemHeardOrThatCameLaterCounts() {
    #expect(!request("Marca a Elisa Prado", or: "quanto a Elisa Prado deve", on: ["Elisa Prado"]).isForTheStrongModel(.done("Deve 200.")))
    #expect(!request("Abre a Elisa Prado", on: ["Elisa Prado"], later: ["quanto ela deve"]).isForTheStrongModel(.done("Deve 200.")))
  }

  @Test(arguments: ["Não, confere a Elisa", "Confere a Elisa também", "Olha a mesma coisa na Elisa", "Lê o mesmo da Elisa", "Vê se está igual na Elisa", "Eu quis dizer para ler, lê a Elisa"])
  func aQuestionThatLeansOnTheLastRequestIsADoubt(_ said: String) {
    #expect(request(said, on: ["Elisa Prado"], recent: ["“Confere o Bruno” → Está em dia."]).isForTheStrongModel(.done("Está em dia.")))
    #expect(!request(said, on: ["Elisa Prado"]).isForTheStrongModel(.done("Está em dia.")))
  }

  @Test func choosingTheOtherNameIsADoubtToo() {
    #expect(hesitates("abre a conversa com a Ana Souza", on: ["Ana Lima", "Ana Souza"], choosing: 1))
  }

  @Test(arguments: ["abre o primeiro contrato", "abre o último contrato", "abre o contrato de baixo", "abre o contrato mais recente", "abre qualquer contrato"])
  func sayingThePlaceOrTheOrderChooses(_ said: String) {
    #expect(!hesitates(said, on: ["Contrato 2025.pdf", "Contrato 2026.pdf"]))
  }

  @Test(arguments: ["abre os contratos", "abre cada contrato", "apaga todas as fotos dos contratos"])
  func wantingAllOfThemIsNotADoubt(_ said: String) {
    #expect(!hesitates(said, on: ["Contrato 2025.pdf", "Contrato 2026.pdf"]))
  }

  @Test func aWordInTheMiddleOfAnotherItemIsNotADoubt() {
    #expect(!hesitates("abre a conversa com a Ana", on: ["Ana Lima: oi", "Bruno: falei com a Ana"]))
    #expect(!hesitates("abre o contrato", on: ["Contrato", "Contrato 2025.pdf"]))
    #expect(!hesitates("clica em mais", on: ["+", "−"]))
  }

  /// O título da conversa aberta repete o nome da lista, e o que está apagado não pode ser clicado.
  @Test func onlyAnotherItemOfTheSameKindCounts() {
    let ana = ScreenElement(ref: 1, role: "row", label: "Ana Lima")
    func hesitates(with other: ScreenElement) -> Bool {
      BrainRequest(utterance: "abre a Ana", snapshot: Snapshot(appID: "a", appName: "A", elements: [ana, other]), history: []).isForTheStrongModel(.step(.clickRef(1)))
    }
    #expect(hesitates(with: ScreenElement(ref: 2, role: "row", label: "Ana Souza")))
    #expect(!hesitates(with: ScreenElement(ref: 2, role: "row", label: "Ana Lima")))
    #expect(!hesitates(with: ScreenElement(ref: 2, role: "text", label: "Ana Lima, online")))
    #expect(!hesitates(with: ScreenElement(ref: 2, role: "row", label: "Ana Souza", isEnabled: false)))
  }

  /// Numa tela cheia, o modelo rápido às vezes ignorava "não, o Paulo" logo depois de escrever Pedro.
  @Test func aNoAfterARequestIsNotIgnoredByTheFastModelAlone() {
    let pedro = ["“Coloca Pedro no campo nome” → Coloquei Pedro no campo Nome."]
    #expect(request("Não o Paulo", on: ["Nome"], recent: pedro).isForTheStrongModel(.ignore))
    #expect(!request("Não o Paulo", on: ["Nome"], failures: 1, recent: pedro).isForTheStrongModel(.ignore))
    #expect(!request("Não sei o que ela disse", on: ["Nome"]).isForTheStrongModel(.ignore))
    #expect(!request("Amanhã eu não vou", on: ["Nome"], recent: pedro).isForTheStrongModel(.ignore))
  }

  @Test func onlyTheFastModelOnTheFirstScreenHesitates() {
    let names = ["Ana Lima", "Ana Souza"], click = PlanLine.step(.clickRef(1))
    #expect(!request("abre a Ana", on: names, failures: 1).isForTheStrongModel(click))
    #expect(!request("abre a Ana", on: names, screens: 1).isForTheStrongModel(click))
    #expect(request("abre a Ana", on: names).isForTheStrongModel(.ask("Qual Ana?")))
    #expect(!request("abre a Ana", on: names, failures: 1).isForTheStrongModel(.ask("Qual Ana?")))
    #expect(!request("mostra a Ana", on: names).isForTheStrongModel(.step(.pointRef(1))))
    #expect(!request("abre a Ana", on: names).isForTheStrongModel(.step(.clickRef(9))))
  }
}
