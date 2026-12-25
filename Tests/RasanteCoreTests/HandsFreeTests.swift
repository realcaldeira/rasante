import Testing
@testable import RasanteCore

struct HandsFreeTests {
  private let parser = ReflexParser(installedApps: ["Safari", "Notas"])

  @Test func aSentenceWithADoneOrderIsNeverNoise() {
    #expect(parser.neededPause(after: heard("clica", 0.6, "", 0)) == nil)
    #expect(parser.neededPause(after: heard("rola para baixo e clica", 0.6, "", 0)) == .milliseconds(600))
  }

  /// Alguém falou até o instante zero, e o reconhecedor já entregou tudo.
  @Test func theTextIsReadBeforeTheShortestCommandIsHandedOver() {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) })
    pause.voice(at: .zero)
    let early = pause.next(at: .milliseconds(140)), settle = pause.next(at: .milliseconds(150))
    pause.didSettle("abre as Notas", upTo: .milliseconds(150))
    let guess = pause.next(at: .milliseconds(190)), still = pause.next(at: .milliseconds(199)), end = pause.next(at: .milliseconds(200))
    #expect(early == nil && settle == .settle)
    #expect(guess == .mayHaveEnded && still == nil && end == .finish)
  }

  private func afterSaying(_ said: Heard) -> PauseDetector {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) })
    pause.voice(at: .zero)
    let result1 = pause.next(at: PauseDetector.settlingPause)
    #expect(result1 == .settle)
    pause.didSettle(said, upTo: PauseDetector.settlingPause)
    return pause
  }

  @Test(arguments: [
    ("abre o Safari", 200), ("rola para baixo", 200), ("salva", 300), ("clica em Salvar", 500), ("sim", 500),
    ("abre o", 1000), ("clica", 1000), ("escreve um email para a", 1000), ("escreve um email para a Ana", 600), ("digita bom dia", 800),
    ("abre o Safari e rola para baixo", 200), ("abre o Safari e digita bom dia", 800),
    ("escreve no recado que eu vou", 600), ("preenche tudo e rola para baixo", 200),
  ])
  func waitsOnlyAsLongAsTheWordsNeed(text: String, milliseconds: Int) {
    var pause = afterSaying(Heard(text))
    let early = pause.next(at: .milliseconds(milliseconds - 1)), onTime = pause.next(at: .milliseconds(milliseconds))
    #expect(early != .finish)
    #expect(onTime == .finish)
  }

  /// "Salvar" pode ser só o começo de "Salvar como", e com dois iguais quem decide é o modelo.
  @Test(arguments: [
    (["Salvar", "Cancelar"], 200), (["Salvar", "Salvar como…"], 500), (["Salvar", "Salvar"], 500), (["Cancelar"], 500), ([], 500),
  ])
  func clickingTheOnlyMatchOnTheScreenBarelyWaits(labels: [String], milliseconds: Int) {
    #expect(parser.neededPause(after: "clica em salvar", labels: labels) == .milliseconds(milliseconds))
  }

  /// "Abre as notas e…": um dos dois ouviu que vinha mais. "Para" sozinho continua imediato.
  @Test(arguments: [
    (heard("Abre as notas e", 0.97, "Abre as notas", 0.82), 600), (heard("Abre as notas", 0.8, "Abre as notas e.", 0.7), 600),
    (heard("Abre as notas.", 0.97, "Abre as notas", 0.82), 200), (heard("Para", 0.99, "Para.", 0.6), 200),
  ])
  func waitsForTheRestWhenEitherReadingStopsHalfway(said: Heard, milliseconds: Int) {
    #expect(parser.neededPause(after: said) == .milliseconds(milliseconds))
  }

  /// Quem fala com pausas pede mais tempo, mas "para" continua imediato.
  @Test func aCalmerPaceWaitsMoreExceptToStop() {
    let waits = Pace.allCases.map { parser.neededPause(after: "abre o Safari", pace: $0) }
    #expect(waits == [.milliseconds(200), .milliseconds(500), .milliseconds(900)])
    #expect(Pace.allCases.allSatisfy { parser.neededPause(after: "para", pace: $0) == .milliseconds(200) })
    #expect(parser.neededPause(after: heard("you", 0.74, "", 0), pace: .calm) == nil)
  }

  @Test func eitherReadingMayBeTheOneOnTheScreen() {
    let heard = Heard(sentence: Reading("Clica em celular.", confidence: 0.87), dictation: Reading("Clica em salvar", confidence: 0.71))
    #expect(parser.neededPause(after: heard, labels: ["Salvar"]) == .milliseconds(200))
  }

  /// O pedido ao modelo sai assim que o texto fecha, antes de se saber se a frase acabou.
  @Test func pointsOutOnceThatTheSentenceMayHaveEnded() {
    var pause = afterSaying("escreve um email para a Ana")
    let onTime = pause.next(at: PauseDetector.settlingPause), after = pause.next(at: PauseDetector.settlingPause + .milliseconds(20))
    #expect(onTime == .mayHaveEnded)
    #expect(after == nil)
    pause.voice(at: .seconds(1))
    let settledAgain = pause.next(at: .seconds(1) + PauseDetector.settlingPause)
    pause.didSettle("escreve um email para a Ana dizendo que eu vou", upTo: .seconds(1) + PauseDetector.settlingPause)
    let onSecondPause = pause.next(at: .seconds(1) + PauseDetector.settlingPause)
    #expect(settledAgain == .settle)
    #expect(onSecondPause == .mayHaveEnded)
  }

  /// O nome do campo no fim fecha a frase. O valor no fim ainda pode continuar: "com João… Souza".
  @Test(arguments: [("coloca Ana no nome", 200), ("preenche o nome com Ana", 500), ("coloca Ana no apelido", 600), ("escolhe retirar", 500), ("escolhe retirar na loja", 200)])
  func aFormAnswerWaitsOnlyWhileItCanGoOn(text: String, milliseconds: Int) {
    #expect(parser.neededPause(after: Heard(text), labels: ["Nome", "Retirar na loja"]) == .milliseconds(milliseconds))
  }

  @Test(arguments: [("Parei.", 0.67, "Parei", 0.6), ("Parece", 0.7, "Paras.", 0.7), ("Pra.", 0.78, "", 0), ("Par", 0.3, "Parei", 0.4), ("Paris.", 0.98, "", 0), ("Para parei", 0.78, "", 0), ("Para par", 0.3, "Parasi", 0.2)])
  func whileWorkingWhatSoundsLikeStopIsHeardAtOnce(sentence: String, sureness: Double, dictation: String, certainty: Double) {
    let said = heard(sentence, sureness, dictation, certainty)
    #expect(parser.neededPause(after: said, pace: .calm, moment: .working) == .milliseconds(200))
    #expect(parser.neededPause(after: said, pace: .quick, moment: .idle) != .milliseconds(200))
  }

  @Test(arguments: ["Ah para", "A para", "Para ir", "Parães", "Ai, para", "Para já", "Parei, parei", "Para, para, para"])
  func aStopWithALittleWordIsStillAStop(_ said: String) { #expect(soundsLikeStop(Heard(said))) }

  @Test(arguments: ["Para a", "Para o", "Pra o", "Para no", "Para ir ao mercado", "Vai para", "Ana para", "Para a Ana", "Parece que acabou", "Pra Ana", "Paraná", "Para baixo", "Paris e Londres", "Pronto"])
  func otherWordsAreNotAStop(_ said: String) { #expect(!soundsLikeStop(Heard(said))) }

  @Test func whileAskedEvenABlurredWordIsHeard() {
    let blurred = heard("Menu.", 0.45, "Melo", 0.3)
    #expect(parser.neededPause(after: blurred, pace: .quick, moment: .asking) == .milliseconds(500))
    #expect(parser.neededPause(after: blurred, pace: .quick, moment: .working) == nil)
    #expect(parser.neededPause(after: blurred, pace: .quick, moment: .idle) == nil)
    #expect(parser.neededPause(after: heard("", 0, "", 0), pace: .quick, moment: .asking) == nil)
  }

  @Test func neverEndsWhileThereIsStillVoice() {
    var pause = afterSaying("abre as Notas")
    pause.voice(at: .milliseconds(200))
    let result5 = pause.next(at: .milliseconds(340)), later = pause.next(at: .milliseconds(390))
    #expect(result5 == nil)
    #expect(later != .finish)
  }

  @Test func voiceDuringTheShortPauseStartsItOver() {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) })
    pause.voice(at: .zero)
    let result6 = pause.next(at: PauseDetector.settlingPause)
    #expect(result6 == .settle)
    pause.voice(at: .milliseconds(220))
    pause.didSettle("abre as Notas", upTo: PauseDetector.settlingPause)
    let result7 = pause.next(at: .milliseconds(230))
    #expect(result7 == nil)
    let result8 = pause.next(at: .milliseconds(220) + PauseDetector.settlingPause)
    #expect(result8 == .settle)
  }

  /// Com o Mac ocupado, o texto da primeira pausa pode chegar depois de a segunda começar. Ele não tem o fim da frase.
  @Test func aLateTextDoesNotCutTheSentence() {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) })
    pause.voice(at: .zero)
    let first = pause.next(at: .milliseconds(200))
    pause.voice(at: .milliseconds(300))
    let second = pause.next(at: .milliseconds(500))
    #expect(first == .settle && second == .settle)
    pause.didSettle("abre o Safari", upTo: .milliseconds(200))
    let tooSoon = pause.next(at: .milliseconds(520))
    #expect(tooSoon == nil)
    pause.didSettle("abre o Safari e procura voos", upTo: .milliseconds(500))
    #expect(pause.heard == "abre o Safari e procura voos")
  }

  /// Quem aperta Esc no meio não quer nem o começo nem o resto da frase.
  @Test func aForgottenSentenceEndsWithoutBeingDelivered() {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) }), moves: [PauseDetector.Move] = []
    pause.voice(at: .zero)
    pause.forget()
    pause.voice(at: .milliseconds(100))
    for time in stride(from: 120, through: 1000, by: 20) {
      guard let move = pause.next(at: .milliseconds(time)) else { continue }
      moves.append(move)
      if move == .settle { pause.didSettle("apaga esse email", upTo: .milliseconds(time)) }
      if move == .discard || move == .finish { break }
    }
    #expect(moves == [.settle, .discard])
  }

  /// O som voltou no meio de "não salva": o que sobra, sozinho, diz o contrário.
  @Test func aSentenceAlreadyUnderWayWhenTheSoundCameIsNotDelivered() {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) })
    pause.soundBegan(at: .seconds(10))
    let moves = pause.moves(saying: "salva", from: .milliseconds(10_100))
    #expect(moves == [.settle, .lostStart])
    pause.reset()
    #expect(pause.moves(saying: "salva", from: .seconds(12)).last == .finish)
  }

  @Test func aSentenceAfterAMomentOfSoundIsWhole() {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) })
    pause.soundBegan(at: .seconds(10))
    #expect(pause.moves(saying: "salva", from: .milliseconds(10_600)).last == .finish)
  }

  /// Uma batida enquanto o microfone abre não é motivo para pedir que você repita.
  @Test func noiseWhenTheSoundComesIsStillJustNoise() {
    var pause = PauseDetector(neededPause: { _ in nil })
    pause.soundBegan(at: .zero)
    #expect(pause.moves(saying: "", from: .milliseconds(100)).last == .discard)
  }

  @Test func forgettingInSilenceDoesNotTouchTheNextSentence() {
    var pause = PauseDetector(neededPause: { [parser] in parser.neededPause(after: $0) })
    pause.forget()
    pause.voice(at: .zero)
    let settling = pause.next(at: .milliseconds(200))
    pause.didSettle("abre o Safari", upTo: .milliseconds(200))
    let ended = pause.next(at: .milliseconds(200))
    #expect(settling == .settle)
    #expect(ended == .finish)
  }

  /// Batidas na mesa e chiados: um reconhecedor inventa palavras, o outro quase sempre fica calado.
  @Test(arguments: [
    heard("", 0, "", 0), heard("you", 0.74, "", 0), heard("Thank you.", 0.40, "", 0), heard("Sim.", 0.46, "", 0),
    heard("Thank you.", 0.38, "Sim", 0.44),
  ])
  func aNoiseIsThrownAwayEvenWhenItLooksLikeAWord(noise: Heard) {
    var pause = afterSaying(noise)
    let early = pause.next(at: .milliseconds(799)), later = pause.next(at: .milliseconds(800))
    #expect(early == nil)
    #expect(later == .discard)
  }

  @Test(arguments: [
    (heard("Bar.", 0.28, "Para", 0.25), 200), (heard("Relatório.", 0.5, "relatório", 0.5), 600), (heard("Ana Paula", 0.4, "Ana Paola", 0.7), 600),
    (heard("Respondi esse e-mail dizendo que eu vou.", 0.4, "", 0), 600),
  ])
  func quietOrUnsureSpeechStillCounts(said: Heard, milliseconds: Int) {
    var pause = afterSaying(said)
    let ended = pause.next(at: .milliseconds(milliseconds))
    #expect(ended == .finish)
  }

  private static let slice = Duration.milliseconds(20)

  /// Ouve o mesmo volume por um tempo e diz se o último pedaço foi tomado por voz.
  private func hears(_ decibels: Double, for milliseconds: Int, with meter: inout VoiceMeter) -> Bool {
    var isVoice = false
    for _ in 0..<milliseconds / 20 { isVoice = meter.isVoice(decibels: decibels, lasting: Self.slice) }
    return isVoice
  }

  @Test func voiceStandsOutFromTheRoomNoise() {
    var quiet = VoiceMeter(), noisy = VoiceMeter()
    let roomTone = hears(-75, for: 5000, with: &quiet), louderTone = hears(-60, for: 200, with: &quiet), softVoice = hears(-35, for: 200, with: &quiet)
    let hum = hears(-45, for: 5000, with: &noisy), louderHum = hears(-42, for: 200, with: &noisy), voiceOverHum = hears(-25, for: 200, with: &noisy)
    #expect(!roomTone && !louderTone && softVoice)
    #expect(!hum && !louderHum && voiceOverHum)
  }

  /// A primeira voz não pode passar por ruído da sala: era assim que o primeiro comando se perdia.
  @Test(arguments: [0, 1000])
  func hearsTheFirstWordEvenIfNothingCameBefore(silenceBefore: Int) {
    var meter = VoiceMeter()
    _ = hears(-160, for: silenceBefore, with: &meter)
    let firstWord = hears(-30, for: 200, with: &meter)
    #expect(firstWord)
  }

  /// Falando baixo, as sílabas fracas do meio pareciam silêncio e cortavam a frase.
  @Test func aWeakSyllableContinuesTheSentenceButDoesNotStartOne() {
    var meter = VoiceMeter()
    _ = hears(-75, for: 2000, with: &meter)
    let alone = hears(-57, for: 200, with: &meter), voice = hears(-40, for: 200, with: &meter), weak = hears(-57, for: 200, with: &meter)
    _ = hears(-75, for: 600, with: &meter)
    let later = hears(-57, for: 200, with: &meter)
    #expect(!alone && voice && weak && !later)
  }

  @Test func aKeyClickIsNotVoice() {
    var meter = VoiceMeter()
    _ = hears(-70, for: 1000, with: &meter)
    for _ in 0..<20 {
      let click = hears(-30, for: 60, with: &meter), after = hears(-70, for: 100, with: &meter)
      #expect(!click && !after)
    }
  }

  /// Um minuto de fala: sílabas fortes com quedas curtas entre elas.
  @Test func aLongSentenceDoesNotBecomeTheRoomNoise() {
    var meter = VoiceMeter()
    _ = hears(-70, for: 2000, with: &meter)
    for _ in 0..<120 {
      let syllable = hears(-30, for: 440, with: &meter)
      _ = hears(-50, for: 60, with: &meter)
      #expect(syllable)
    }
  }

  @Test(arguments: [
    (heard("Sim.", 0.53, "Sim", 0.98), true), (heard("", 0, "Sim", 0.89), true), ("sim, pode fazer", true), ("pode sim", true),
    (heard("Não.", 0.49, "Te amo", 0.69), false), (heard("Castela", 0.35, "Cancela", 0.85), false), ("não faz", false), ("para", false),
  ])
  func understandsASpokenAnswer(said: Heard, expected: Bool) {
    #expect(spokenAnswer(said) == expected)
  }

  /// Nem conversa na sala nem barulho podem valer como confirmação. E "pode fazer" é o que sobra de "não pode fazer" quando o
  /// reconhecedor perde o "não".
  @Test(arguments: [
    "pode", "pode fazer", heard("Eu podia fazer.", 0.49, "Pode fazer", 0.51), heard("confirma.", 0.75, "Confirma", 0.03),
    "sim, mas amanhã a gente vê", "pode ser que chova", "abre o Safari", "",
    heard("Thank you.", 0.38, "Sim", 0.44), heard("Sim.", 0.46, "", 0), heard("Assim.", 0.8, "Sim", 0.9),
    heard("Sim, mas amanhã a gente vê.", 0.9, "Sim", 0.9),
  ])
  func anythingElseIsNotAnAnswer(said: Heard) {
    #expect(spokenAnswer(said) == nil)
  }

  @Test(arguments: [
    "Sim, pode enviar", "Sim. Pode enviar.", "sim, envia", "sim, pode clicar em enviar", "claro que sim", "sim, pode clicar", heard("Sim pode enviar", 0.98, "Sim, pode envia.", 0.6),
  ]) func theAnswerMayRepeatTheQuestion(said: Heard) {
    #expect(spokenAnswer(said, to: "Posso clicar em “Enviar”?") == true)
  }

  @Test(arguments: [
    "pode enviar", "envia", "sim, apaga", "acho que sim", "que sim", "assim pode enviar", "sim, mas envia amanhã", "sim, não envia", heard("Sim, pode enviar", 0.5, "", 0), heard("Sim, pode enviar", 0.9, "Pode enviar", 0.9),
  ]) func theRestOfTheQuestionAloneIsNotAnAnswer(said: Heard) {
    #expect(spokenAnswer(said, to: "Posso clicar em “Enviar”?") == nil)
  }

  @Test func theMarkOnTheScreenIsNotPartOfTheAnswer() {
    let question = "Posso clicar em “Excluir”? É o que marquei na tela."
    for yes in ["sim", "sim, pode", "sim, exclui", "sim, pode clicar em excluir"] { #expect(spokenAnswer(Heard(yes), to: question) == true, "\(yes)") }
    #expect(spokenAnswer("sim, exclui os itens", to: "Posso clicar em “Continuar”? A tela diz: “Excluir os itens selecionados”") == nil)
    for other in ["marquei", "é o que marquei", "na tela", "sim, na tela", "sim, marquei"] { #expect(spokenAnswer(Heard(other), to: question) == nil, "\(other)") }
  }

  @Test(arguments: [
    ("Sim. Para!", "Posso clicar em “Transferir para Ana Lima”?"), ("sim, parar", "Posso clicar em “Enviar para todos”?"), ("sim, para para", "Posso clicar em “Enviar para todos”?"),
    ("sim, para tudo", "Posso clicar em “Transferir tudo para Ana”?"), ("sim, espera", "Posso digitar “Espera a Ana chegar”?"), ("sim, cancela", "Posso clicar em “Cancelar assinatura”?"),
    ("sim, espera a Ana", "Posso digitar “Espera a Ana chegar”?"), ("sim, chega", "Posso digitar “Chega amanhã”?"), ("sim, deixa", "Posso clicar em “Deixar para depois”?"),
    ("sim, depois", "Posso clicar em “Deixar para depois”?"), ("sim, amanhã", "Posso digitar “Amanhã eu chego”?"), ("sim, mais tarde", "Posso clicar em “Lembrar mais tarde”?"),
  ]) func aChangeOfMindIsNeverPartOfTheYes(said: String, question: String) {
    #expect(spokenAnswer(Heard(said), to: question) == nil)
    #expect(spokenAnswer("sim, pode", to: question) == true)
  }

  @Test(arguments: [
    ("sim, salva", "Posso clicar em “Não salvar”?"), ("sim, salvar", "Posso clicar em “Não salvar”?"), ("sim, pode salvar", "Posso clicar em “Não salvar”?"),
    ("sim, salva", "Posso clicar em “Sair sem salvar”?"), ("sim, pode salvar", "Posso clicar em “Continuar sem salvar”?"), ("sim, salva as mudanças", "Posso clicar em “Fechar sem salvar as mudanças”?"),
  ]) func theOppositeOfWhatWasAskedIsNotAYes(said: String, question: String) {
    #expect(spokenAnswer(Heard(said), to: question) == nil)
    #expect(spokenAnswer("sim, pode", to: question) == true)
  }

  @Test(arguments: [
    ("posso clicar em sim excluir tudo", "Posso clicar em “Sim, excluir tudo”?"), ("clicar em sim", "Posso clicar em “Sim, excluir tudo”?"), ("posso clicar em sim", "Posso clicar em “Sim”? A tela diz: “Tem certeza que quer excluir a conta?”"),
    ("a conta sim", "Posso clicar em “Sim”? A tela diz: “Tem certeza que quer excluir a conta?”"),
  ]) func readingTheQuestionAloudIsNotAYes(said: String, question: String) {
    #expect(spokenAnswer(Heard(said), to: question) == nil)
  }

  @Test(arguments: [
    ("sim, Paulo", "Posso clicar em “Enviar para Paula Lima”?"), ("sim, transferir Carlos", "Posso clicar em “Transferir Carla”?"), ("sim, 1500", "Posso clicar em “Transferir 15000”?"),
    ("sim, transferir 1500", "Posso clicar em “Transferir 15000”?"), ("sim, pagar conta 12349", "Posso clicar em “Pagar conta 12345”?"), ("sim, enviar Bruno", "Posso clicar em “Enviar para Ana e Bruno”?"),
  ]) func anotherNameOrNumberIsNotAYes(said: String, question: String) {
    #expect(spokenAnswer(Heard(said), to: question) == nil)
  }

  @Test(arguments: [
    ("sim, enviei", "Posso clicar em “Enviar”?"), ("sim, apagou", "Posso clicar em “Apagar”?"), ("sim, conversei com Ana", "Posso clicar em “Excluir conversa com Ana”?"),
    ("sim, a entrega", "Posso clicar em “Finalizar pedido”? A tela diz: “Entrega em 2 dias na rua das Flores”"), ("sim, já está lá", "Posso preencher “Observação” com “Cliente”, no lugar do texto que já está lá?"),
    ("isso sim", "Para isso eu preciso ver a tela. Posso? Uma foto dela vai para a IA só em pedidos assim."), ("eu sim", "Para isso eu preciso ver a tela. Posso? Uma foto dela vai para a IA só em pedidos assim."),
  ]) func talkWithWordsOfTheQuestionIsNotAYes(said: String, question: String) {
    #expect(spokenAnswer(Heard(said), to: question) == nil)
  }

  @Test(arguments: [
    ("sim, pode enviar", "Posso clicar em “Enviar”?"), ("sim, envia", "Posso clicar em “Enviar para todos”?"), ("sim, pode clicar em enviar", "Posso clicar em “Enviar para todos”?"), ("sim, pode clicar", "Posso clicar em “Não salvar”?"),
    ("sim, sair", "Posso clicar em “Sair sem salvar”?"), ("sim, sai sem salvar", "Posso clicar em “Sair sem salvar”?"), ("sim, excluir tudo", "Posso clicar em “Sim, excluir tudo”?"), ("sim, transfere", "Posso clicar em “Transferir para Ana”?"),
    ("sim, exclui a conta", "Posso clicar em “Excluir a conta”?"), ("sim, preenche", "Posso preencher “Valor” com “100”, no lugar do texto que já está lá?"), ("sim, continua", "Já foram 12 cliques seguidos. Posso continuar?"),
    ("sim, clica", "Você quis dizer clicar em “Bruno Reis” no Loja?"), ("sim, executa", "Executar “Fechar o dia”? 1. abrir Mail"), ("sim, pode fechar o dia", "Executar “Fechar o dia”? 1. abrir Mail"), ("envia sim", "Posso clicar em “Enviar”?"), ("pode enviar, sim", "Posso clicar em “Enviar”?"),
  ]) func theActionMayBeRepeated(said: String, question: String) {
    #expect(spokenAnswer(Heard(said), to: question) == true)
  }

  @Test func aNameWithANoNeverCountsAsAYes() {
    #expect(spokenAnswer("sim, não enviar", to: "Posso clicar em “Não enviar”?") == nil)
    #expect(spokenAnswer("sim, pode enviar") == nil)
  }

  @Test func theModelCanIgnoreWhatWasNotForTheComputer() throws {
    var plan = PlanParser()
    #expect(try plan.feed("{\"do\":\"ignore\"}\n") == [.ignore])
  }
}

struct RecentPauseTests {
  /// O começo da frase seguinte é ouvido com o fim da pausa antes dele.
  @Test func keepsOnlyTheEndOfThePause() {
    var pause = RecentPause<Int>()
    for part in 1...30 { pause.add(part, lasting: .milliseconds(20), isVoice: false) }
    #expect(pause.sounds == Array(21...30))
    pause.add(31, lasting: .milliseconds(20), isVoice: true)
    #expect(pause.sounds.isEmpty)
    pause.add(32, lasting: .milliseconds(85), isVoice: false)
    #expect(pause.sounds == [32])
  }
}

private extension PauseDetector {
  /// Meio segundo de voz com esse texto e, depois, silêncio até a frase acabar de algum jeito.
  mutating func moves(saying text: String, from start: Duration) -> [Move] {
    var moves: [Move] = []
    for time in stride(from: 0, through: 500, by: 20) { voice(at: start + .milliseconds(time)) }
    for time in stride(from: 520, through: 2000, by: 20) {
      guard let move = next(at: start + .milliseconds(time)) else { continue }
      moves.append(move)
      if move == .settle { didSettle(Heard(text), upTo: start + .milliseconds(time)) }
      if ![.settle, .mayHaveEnded].contains(move) { break }
    }
    return moves
  }
}
