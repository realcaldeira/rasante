import Testing
@testable import RasanteCore

func heard(_ sentence: String, _ confidence: Double, _ dictation: String, _ dictationConfidence: Double) -> Heard {
  Heard(sentence: Reading(sentence, confidence: confidence), dictation: Reading(dictation, confidence: dictationConfidence))
}

extension Heard: ExpressibleByStringLiteral {
  public init(stringLiteral text: String) { self.init(text) }
}

/// Os pares vêm de gravações: o que cada reconhecedor do Mac devolveu para a mesma fala, com a certeza que declarou.
struct HeardTests {
  private let parser = ReflexParser(installedApps: ["Safari", "Finder", "Notas"])

  @Test(arguments: [
    (heard("Castela", 0.73, "Cancela", 0.98), Step.stop), (heard("Mas.", 0.37, "Para", 0.97), .stop),
    (heard("Abre o saforinho.", 0.71, "Abre o Safari", 0.70), .openApp("Safari")),
    (heard("Abriu um safári.", 0.68, "Abre", 0.04), .openApp("Safari")),
    (heard("Rola para abjur.", 0.75, "Rola pra baixo", 0.67), .scroll(.down)),
    (heard("Clica em salvar.", 0.95, "Clica em salvar", 0.77), .click("salvar")),
  ])
  func eitherRecognizerCanCatchTheCommand(said: Heard, command: Step) {
    #expect(parser.commands(in: said) == [command])
  }

  @Test func keepsBothCommandsWhenTheReadingsDisagree() {
    #expect(parser.commands(in: heard("Clica em celular.", 0.93, "Clica em salvar", 0.54)) == [.click("celular"), .click("salvar")])
  }

  /// Só um dos dois ouviu o "não". Obedecer ao outro faria o contrário do pedido.
  @Test(arguments: [
    heard("Salva.", 0.8, "Não salva", 0.6), heard("Clica em não salvar.", 0.7, "Clica em salvar", 0.8),
  ])
  func neverObeysTheReadingThatLostTheNo(said: Heard) {
    #expect(parser.commands(in: said) == [])
  }

  @Test func aNoInBothReadingsIsPartOfTheCommand() {
    #expect(parser.commands(in: "clica em não salvar") == [.click("não salvar")])
  }

  /// Parar, na dúvida, nunca faz mal.
  @Test func stopsEvenWhenOneReadingHeardANo() {
    #expect(parser.commands(in: heard("Não para.", 0.5, "Para", 0.9)) == [.stop])
  }

  /// O ditado às vezes perde o fim da frase. Obedecer ao pedaço faria metade do pedido.
  @Test func neverObeysHalfOfWhatWasSaid() {
    let said = heard("Abre as notas e escreve comprar leite.", 0.9, "Abre as notas", 0.33)
    #expect(parser.commands(in: said) == [])
    #expect(said.readings.first?.text == "Abre as notas e escreve comprar leite.")
  }

  @Test func trustsTheSentenceRecognizerOnlyWhenItIsSure() {
    let clear = heard("Escreve um e-mail para Ana dizendo que eu chego às nove.", 0.95, "Escreve um e-mail para Ana dizendo que chego às nove", 0.61)
    let blurred = heard("Muda o homem da pasta para a conta de dezembro.", 0.65, "Muda o nome da pasta para contas de dezembro", 0.61)
    #expect(clear.readings.map(\.confidence) == [0.95, 0.61])
    #expect(blurred.readings.map(\.confidence) == [0.61, 0.65])
  }

  @Test func readingsThatAgreeAreOne() {
    #expect(heard("Rola para baixo.", 0.58, "rola para baixo", 0.93).readings == [Reading("Rola para baixo.", confidence: 0.93)])
    #expect(heard("", 0, "", 0).readings == [])
  }

  @Test(arguments: [
    ("Clica em salvar e no recado escreve e entregue", "C em salvar no recado escreve entregue", "Clica em salvar e no recado escreve entregue", "C em salvar no recado escreve entregue"),
    ("No recado bota enviado hoje", "No recado escreve e enviado hoje", "No recado bota enviado hoje", "No recado escreve enviado hoje"), ("Digite e estou chegando", "Digita estou chegando", "Digite estou chegando", "Digita estou chegando"), ("Escreve e estou chegando.", "escreve estou chegando", "Escreve estou chegando.", "escreve estou chegando"),
    ("No recado escreve e aí tudo bem", "No recado escreve aí tudo bem", "No recado escreve e aí tudo bem", "No recado escreve aí tudo bem"), ("No recado escreve e entregue", "No recado escreve entregues", "No recado escreve e entregue", "No recado escreve entregues"),
    ("Coloca Ana e Elisa no nome", "Coloca Ana Elisa no nome", "Coloca Ana e Elisa no nome", "Coloca Ana Elisa no nome"), ("Coloca nome e endereço no recado", "Coloca endereço no recado", "Coloca nome e endereço no recado", "Coloca endereço no recado"), ("Escreve e entrega a carta", "Abre a entrega a carta", "Escreve e entrega a carta", "Abre a entrega a carta"),
    ("Escreve e", "Escreve", "Escreve e", "Escreve"), ("Digita e estamos combinados", "Digita estamos combinados", "Digita e estamos combinados", "Digita estamos combinados"),
    ("No recado escreve é ela", "No recado escreve ela", "No recado escreve é ela", "No recado escreve ela"), ("No recado escreve e isso é tudo", "No recado escreve isso é tudo", "No recado escreve e isso é tudo", "No recado escreve isso é tudo"),
    ("Abre e entrega a carta", "Abre entrega a carta", "Abre e entrega a carta", "Abre entrega a carta"), ("No recado escreve e entregue", "o recado entregue", "No recado escreve e entregue", "o recado entregue"),
  ])
  func theOtherReadingTellsAnEchoFromAWord(sentence: String, dictation: String, cleanSentence: String, cleanDictation: String) {
    let said = heard(sentence, 0.9, dictation, 0.8)
    #expect([said.sentence.text, said.dictation.text] == [cleanSentence, cleanDictation])
    #expect([said.sentence.confidence, said.dictation.confidence] == [0.9, 0.8])
  }

  @Test func whatWasWrittenHasNoEcho() {
    #expect(Heard("No recado escreve e entregue").readings.map(\.text) == ["No recado escreve e entregue"])
  }

  /// "Quantos clientes" chega muitas vezes como "quando os clientes", e a pergunta parecia um pedaço de conversa.
  @Test func aCountHeardAsAWhenIsOfferedToo() {
    #expect(heard("Quando os círculos aparecem na tela", 0.9, "Contos aparecem na tela", 0.6).otherReading == "Contos aparecem na tela\nQuantos círculos aparecem na tela")
    #expect(Heard("quanto as contas somam").otherReading == "quantas contas somam")
    #expect(heard("Quando os círculos aparecem na tela", 0.9, "Quantos círculos aparecem na tela", 0.6).otherReading == "Quantos círculos aparecem na tela")
    #expect(Heard("quando a foto chegar me avisa").otherReading == nil)
    #expect(Heard("clica em Salvar quando os dados aparecerem").otherReading == nil)
  }

  @Test(arguments: [
    ("Bota quatro na quantidade não bota dois", "Bota quatro na quantidade", "não, bota dois"),
    ("Coloca Pedro no nome, não, coloca Paulo.", "Coloca Pedro no nome,", "não, coloca Paulo."),
    ("Bota quatro na quantidade. Não Vota dois.", "Bota quatro na quantidade.", "não, bota dois."), ("Bota quatro não volta dois", "Bota quatro", "não, bota dois"),
    ("Bota quatro na quantidade não volta 12", "Bota quatro na quantidade", "não, bota 12"),
  ])
  func theSameVerbAfterANoIsACorrection(said: String, first: String, then: String) {
    let correction = Heard(said).correction
    #expect(correction?.first == first)
    #expect(correction?.then == then)
  }

  @Test(arguments: [
    "Clica em Salvar não clica em Cancelar", "Não bota dois", "Escreve que não escreve", "Bota quatro na quantidade", "Escreve não sei",
    "Bota no recado que ele não volta hoje", "Bota no recado que ele não volta", "Escreve que o João não volta duas vezes",
  ])
  func anyOtherNoStaysAsItWasSaid(said: String) { #expect(Heard(said).correction == nil) }

  /// Como o reconhecedor do Mac escreveu o nome.
  @Test(arguments: [
    ("Rasante, abre o Safari", "abre o Safari"), ("Razante. Abre um safári", "Abre um safári"), ("O rasante. Desce a página.", "Desce a página."),
    ("Ei Rasante abre o Mail", "abre o Mail"), ("Rasante", ""),
  ])
  func theNameIsACallAndNotPartOfTheRequest(text: String, rest: String) {
    let heard = Heard(text)
    #expect(heard.isCalled && heard.sentence.text == rest)
  }

  @Test(arguments: ["abre o Safari", "o restante fica para depois", "passa um voo rasante", "e o Rasante ouviu"])
  func otherWordsAreNotTheName(text: String) {
    let heard = Heard(text)
    #expect(!heard.isCalled && heard.sentence.text == text)
  }

  /// Um dos dois reconhecedores às vezes perde o nome.
  @Test func oneReadingWithTheNameIsEnough() {
    let heard = Heard(sentence: Reading("Coloca Ana Lima no campo nome", confidence: 0.7), dictation: Reading("Razante. Coloca Ana Lima no campo nome", confidence: 0.74))
    #expect(heard.isCalled && heard.readings.count == 1)
  }

  @Test func aCommandWithTheNameIsStillDirect() {
    #expect(ReflexParser(installedApps: ["Safari"]).commands(in: Heard("Rasante, abre o Safari")) == [.openApp("Safari")])
  }

  /// "Rasante, clica em Continuar": um dos dois só pegou o "Clica". Faltou pedaço nele, não na frase.
  @Test func aReadingThatLostWordsDoesNotMakeAWholeCommandWait() {
    let heard = heard("Clica aí continuar", 0.79, "Clica", 0.29)
    #expect(parser.neededPause(after: heard, labels: ["Salvar", "Continuar"]) == .milliseconds(200))
  }

  @Test(arguments: ["pode parar com isso", "pare com isso", "para com isso", "agora para com isso", "pode parar com isso, por favor"])
  func askingToStopNeverNeedsTheModel(_ said: String) {
    #expect(ReflexParser(installedApps: []).commands(in: Heard(said)) == [.stop])
  }
}
