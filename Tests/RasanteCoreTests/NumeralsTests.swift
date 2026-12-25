import Testing
@testable import RasanteCore

struct NumeralsTests {
  private static let parser = ReflexParser(installedApps: [])

  private static func heard(_ sentence: String, _ dictation: String, _ confidence: Double = 0.95) -> Heard {
    Heard(sentence: Reading(sentence, confidence: confidence), dictation: Reading(dictation, confidence: 0.9))
  }

  private static func value(_ said: String) -> [String] {
    let numerals = Numerals(said)
    return numerals.runs.map(numerals.value)
  }

  @Test(arguments: [
    ("nove sete cinco", "975"), ("novecentos e setenta e cinco", "975"), ("novecentos e15", "915"), ("mil duzentos e quatro", "1204"), ("dois mil e sessenta e seis", "2066"), ("mil e trezentos", "1300"),
    ("três mil e três", "3003"), ("20 mil", "20000"), ("cento e dezasseis", "116"), ("um zero dois", "102"), ("três meia sete", "367"), ("zero um três um zero um zero zero", "01310 100"),
    ("um dois três, quatro cinco meia, sete oito nove, zero nove", "123.456.789-09"), ("sessenta cento e sessenta e cinco cento e vinte e um", "60 165 121"), ("20 e três", "23"),
    ("vinte e três do cinco de dois mil e vinte e sete", "23/5/2027"), ("quatorze e trinta", "14h30"), ("mil duzentos e cinquenta reais", "R$ 1.250,00"), ("mil e cinquenta reais", "R$1.050"),
    ("quarenta e oito reais e noventa centavos", "R$48,90"), ("doze vírgula cinco", "12,5"), ("dezoito por cento", "18%"), ("18 por cento", "18%"), ("oitenta e cinco, três dois dois dois, sete zero sete zero", "(85) 3222 7070"),
  ])
  func theSameNumberIsKnownHoweverItWasWritten(_ spelled: String, _ written: String) {
    #expect(Self.value(spelled) == Self.value(written))
    #expect(Self.value(spelled).count == 1)
  }

  @Test(arguments: [
    ("sessenta", "70"), ("sessenta dois", "62"), ("treze", "3"), ("dois mil e quinhentos", "20500"), ("cento e dois", "120"), ("oito um nove nove oito sete meia cinco quatro três dois", "(89) 9876 5432"),
    ("três e meia", "36"), ("quarenta e oito e noventa", "138"), ("vinte e três", "203"), ("dois reais e cinco centavos", "R$2,05"),
  ])
  func anotherNumberIsAnotherNumber(_ spelled: String, _ written: String) {
    #expect(Self.value(spelled) != Self.value(written))
  }

  @Test(arguments: [
    ("Escreve no valor quarenta e oito e noventa.", "Escreve no valor 48 e 90"),
    ("Coloque no telefone 81 99876 5432.", "Coloca no telefone (89) 9876 5432"),
    ("Coloca na data 20 e 23 do 5 de 2027.", "Coloca na data 23/5/2027"),
    ("Marca a reunião para as quatorze e trinta", "Marcar reunião para as 14h30"),
    ("O telefone novo é vinte e um nove nove sete zero zero três30 zero, anota aí.", "O telefone novo era (21) 99700 3300 anota aí"),
  ])
  func theModelSeesWhatEachOneHeardAndTheWrittenDigitsFirst(_ sentence: String, _ dictation: String) {
    let heard = Self.heard(sentence, dictation)
    #expect(heard.readings.map(\.text) == [dictation, sentence])
    #expect(heard.otherReading == sentence)
  }

  @Test(arguments: [
    ("Abre o pedido novecentos e setenta e cinco", "Abre o pedido 975"),
    ("Abre o pedido nove sete cinco", "Abre o pedido 975"),
    ("Abriu o pedido mil duzentos e quatro", "Abriu o pedido 1204"),
    ("Vai para a página cento e doze.", "Vai para a página 112"),
    ("Coloca dezoito por cento no desconto.", "Coloca 18% no desconto"),
    ("Coloca vinte e cinco na quantidade e três no desconto.", "Coloca 25 na quantidade e 3 no desconto"),
  ])
  func withoutTheModelTheSameNumberIsReadAsItWasWrittenInDigits(_ sentence: String, _ dictation: String) {
    #expect(Self.heard(sentence, dictation).wholeReadings.map { words($0.text) } == [words(dictation), words(dictation)])
    #expect(Self.heard(dictation, sentence).wholeReadings.map { words($0.text) } == [words(dictation), words(dictation)])
  }

  @Test(arguments: [
    ("Coloca quinze na quantidade.", "Coloca 15 na quantidade", "quantidade", "15"), ("Coloca dezasseis na quantidade", "Coloca 16 na quantidade", "quantidade", "16"),
    ("Coloca dezoito por cento no desconto", "Coloca 18% no desconto", "desconto", "18%"), ("Coloca dois mil e quinhentos no orçamento", "Coloca 2500 no orçamento", "orcamento", "2500"),
  ])
  func aNumberThatBothHeardIsTypedRightAway(_ sentence: String, _ dictation: String, _ field: String, _ value: String) {
    #expect(Self.parser.commands(in: Self.heard(sentence, dictation)) == [.fillField(name: field, text: value, replaces: false)])
  }

  @Test(arguments: [
    ("Coloca sessenta na quantidade", "Coloca 70 na quantidade"), ("Coloca treze no desconto", "Coloca 3 no desconto"), ("Coloca 13 no desconto", "Coloca 3 no desconto"),
    ("Coloca doze na quantidade", "Coloca doze na quantidade"), ("Coloca trezentos na quantidade", "Coloca trezentos na quantidade"), ("Coloca cinquenta na quantidade", "Coloca cinquenta na quantidade"),
    ("Coloca dez de dezembro na data", "Coloca 10 de dezembro na data"), ("Coloca quatorze e trinta no horário", "Coloca 14h30 no horário"), ("Coloca mil duzentos e cinquenta reais no valor", "Coloca R$1250 no valor"),
  ])
  func aNumberThatOnlyOneHeardOrThatHasManyFormsIsForTheModel(_ sentence: String, _ dictation: String) {
    #expect(Self.parser.commands(in: Self.heard(sentence, dictation)).isEmpty)
  }

  @Test func aValueInTheMiddleOfASequenceAlsoNeedsBoth() {
    #expect(Self.parser.sequence(in: Self.heard("Coloca 13 na quantidade e clica em Salvar", "Coloca 3 na quantidade e clica em Salvar")).isEmpty)
    #expect(Self.parser.sequence(in: Self.heard("Coloca treze na quantidade e clica em Salvar", "Coloca 13 na quantidade e clica em Salvar"))
      == [.fillField(name: "quantidade", text: "13", replaces: false), .click("Salvar")])
    #expect(Self.parser.sequence(in: Self.heard("Clica em Clientes e clica em Ana", "Clica em Cliente e clica em Ana")).count == 2)
  }

  @Test(arguments: [
    ("Escreve três porquinhos", "Escreve três porquinhos"),
    ("Abre a ficha da Ana e a do Davi", "Abre a ficha da Ana e a do Davi"),
    ("Clica em Vinte e Cinco de Março", "Clica em Vinte e Cinco de Março"),
    ("Aumenta para 3", "Aumenta para três"),
    ("Coloca um boné e duas camisas", "Coloca o boné e 2 camisas"),
  ])
  func whatEachOneHeardIsNeverRewritten(_ sentence: String, _ dictation: String) {
    let heard = Self.heard(sentence, dictation)
    #expect(heard.sentence.text == sentence)
    #expect(heard.dictation.text == dictation)
  }

  @Test func theNumbersOfTheDictationComeFirstWhenTheyDiffer() {
    let heard = Self.heard("Abre um pedido e coloca nove sete cinco", "Abre o pedido e coloca 975")
    #expect(heard.readings.first?.text == "Abre o pedido e coloca 975")
  }

  @Test(arguments: [
    "Coloca R$1250 no valor", "Coloca 1250 reais no valor", "Coloca 23/5/2027 na data", "Coloca (85) 3222 7070 no telefone", "Coloca 53 020 140 no cep", "Coloca 10 de dezembro na data", "Coloca 14h30 no horário",
    "Coloca 14h no horário", "Coloca 2 horas na duração",
  ])
  func aNumberThatEachFieldWritesInItsOwnWayIsForTheModel(_ said: String) {
    #expect(Self.parser.fieldOrder(said) == nil)
  }

  @Test(arguments: [("Coloca 15 na quantidade", "quantidade", "15"), ("Coloca 18% no desconto", "desconto", "18%"), ("Coloca 18 por cento no desconto", "desconto", "18%"), ("Coloca 12,5 no peso", "peso", "12,5"), ("Coloca Rua das Flores 120 no endereço", "endereco", "Rua das Flores 120")])
  func aPlainNumberIsTypedRightAway(_ said: String, _ field: String, _ value: String) {
    #expect(Self.parser.fieldOrder(said) == .fillField(name: field, text: value, replaces: false))
  }

  @Test func whatWasWrittenIsLeftAsItIs() {
    #expect(Heard("Digita vinte e cinco").readings.map(\.text) == ["Digita vinte e cinco"])
  }

  @Test func aReadingThatLostWordsIsStillIncomplete() {
    let heard = Self.heard("Abre o pedido novecentos e setenta e cinco e marca como conferido", "Abre o pedido 975")
    #expect(heard.wholeReadings.map(\.text) == ["Abre o pedido 975 e marca como conferido"])
    #expect(Self.heard("Abre o pedido nove sete cinco, e marca", "Abre o pedido 975.").wholeReadings.map(\.text) == ["Abre o pedido 975, e marca"])
  }
}
