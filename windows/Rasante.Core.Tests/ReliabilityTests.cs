namespace Rasante.Core.Tests;

internal sealed class PausableAnswers : ICompanion
{
    private readonly Lock guard = new();
    private readonly List<string> questions = [];
    private int pauses;

    public string[] Questions { get { lock (guard) return [.. questions]; } }
    public int Pauses { get { lock (guard) return pauses; } }

    public Task<bool> Confirm(string question, CancellationToken cancel = default)
    {
        lock (guard) questions.Add(question);
        return Task.FromResult(true);
    }

    public Task Paused()
    {
        lock (guard) pauses++;
        return Task.CompletedTask;
    }
}

internal static class Shop
{
    public static readonly Snapshot Screen = new("loja", "Loja", elements:
    [
        new(1, "button", "Salvar"), new(2, "button", "Enviar"), new(3, "field", "Nome"), new(4, "button", "Filtrar"),
    ]);

    public static Engine Engine(IHands hands, IBrain brain, ICompanion? companion = null) =>
        new(new(["Notas"]), hands, brain, companion ?? new PausableAnswers(), Milliseconds(5));

    public static PlanLine Click(int number) => Do(new Step.ClickRef(number));
}

public class ReliabilityTests
{
    private const string CoveredReason = "O elemento está coberto por outra janela.";
    private static HandsException Covered => new(CoveredReason);

    [Fact] public async Task TheModelIsToldWhyAStepFailed()
    {
        var brain = new FakeBrain([[Shop.Click(4)], [Done()]]);
        await Shop.Engine(new FakeHands([Shop.Screen], Covered), brain).Run(new("mostra só os que estão em aberto"));
        Assert.Equal([$"falhou: clicar em “Filtrar”. {CoveredReason}"], brain.Requests[^1].History);
    }

    [Fact] public async Task AnUnexpectedErrorIsNotShownToTheModel()
    {
        var brain = new FakeBrain([[Shop.Click(4)], [Done()]]);
        await Shop.Engine(new FakeHands([Shop.Screen], new InvalidOperationException("segredo")), brain).Run(new("mostra só os que estão em aberto"));
        Assert.Equal(["falhou: clicar em “Filtrar”."], brain.Requests[^1].History);
    }

    [Fact] public async Task TheSameFailureThreeTimesInARowEndsTheRequest()
    {
        var brain = new FakeBrain([[Shop.Click(4)]]);
        var hands = new FakeHands([Shop.Screen], [.. Enumerable.Repeat(Covered, 20)]);
        var outcome = await Shop.Engine(hands, brain).Run(new("mostra só os que estão em aberto"));
        Assert.Equal(3, brain.Requests.Length);
        Assert.Equal(new Outcome.Asked($"Tentei três vezes clicar em “Filtrar” e não deu certo. {CoveredReason} Quer que eu tente de outro jeito?"), outcome);
    }

    [Fact] public async Task ProgressBetweenFailuresKeepsTheRequestAlive()
    {
        var brain = new FakeBrain([[Shop.Click(4)], [Shop.Click(1)], [Shop.Click(4)], [Done("pronto")], [Done("pronto")]]);
        Assert.Equal(new Outcome.Done("pronto"), await Shop.Engine(new FakeHands([Shop.Screen], Covered), brain).Run(new("mostra só os que estão em aberto")));
    }

    [Fact] public async Task AFieldThatKeptSomethingElseIsReportedToTheModel()
    {
        var hands = new FakeHands([Shop.Screen], new UnexpectedValueException("Ana Pau"));
        var brain = new FakeBrain([[Do(new Step.Fill(3, "Ana Paula Lima")), Done("Preenchi.")], [Done("O campo só aceita sete letras.")]]);
        Assert.Equal(new Outcome.Done("O campo só aceita sete letras."), await Shop.Engine(hands, brain).Run(new("põe o nome completo dela aí")));
        Assert.Equal("preencher “Nome” com “Ana Paula Lima”: o campo ficou com “Ana Pau”. Se não era isso, corrija", brain.Requests[^1].History[0]);
    }

    [Fact] public async Task ADirectFillThatKeptSomethingElseGoesToTheModel()
    {
        var brain = new FakeBrain([[Done("Ficou ANA.")]]);
        var outcome = await Shop.Engine(new FakeHands([Shop.Screen], new UnexpectedValueException("ANA")), brain).Run(new("Coloca Bruno no campo nome"));
        Assert.Equal(new Outcome.Done("Ficou ANA."), outcome);
        Assert.Single(brain.Requests);
    }
}

public class RebuiltScreenTests
{
    private sealed class Stepper(bool vanishes = false) : IHands
    {
        private int reads;
        private bool isRebuilt;
        public int Quantity { get; private set; } = 1;
        public bool IsNext { get; private set; }

        public Task<string> FrontmostAppId() => Task.FromResult("loja");
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            reads++;
            isRebuilt = false;
            string[] labels = vanishes && Quantity > 1 ? ["Continuar"] : ["Diminuir", "Aumentar", "Continuar"];
            return Task.FromResult(new Snapshot("loja", "Loja", elements:
                [new(reads * 100, "text", $"Quantidade: {Quantity}"), .. labels.Select((label, index) => new ScreenElement(reads * 100 + index + 1, "button", label))]));
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            if (action is not HandAction.Press(var number, _) || number / 100 != reads || isRebuilt) throw new ElementGoneException();
            if (number % 100 == 2) Quantity++;
            else IsNext = true;
            isRebuilt = true;
            return Task.CompletedTask;
        }
    }

    [Fact] public async Task AButtonThatWasRebuiltIsFoundAgainWithoutTheModel()
    {
        var hands = new Stepper();
        var brain = new FakeBrain([[Shop.Click(102), Shop.Click(102), Shop.Click(103), Done("São três.")]]);
        Assert.Equal(new Outcome.Done("São três."), await Shop.Engine(hands, brain).Run(new("quero três")));
        Assert.Equal(3, hands.Quantity);
        Assert.True(hands.IsNext);
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task AButtonThatIsReallyGoneGoesBackToTheModel()
    {
        var hands = new Stepper(vanishes: true);
        var brain = new FakeBrain([[Shop.Click(102), Shop.Click(102)], [Done("Só deu para dois.")], [Done("Só deu para dois.")]]);
        await Shop.Engine(hands, brain).Run(new("quero três"));
        Assert.Equal(2, hands.Quantity);
        Assert.Equal("falhou: clicar em “Aumentar”. O elemento saiu da tela.", brain.Requests[1].History[^1]);
    }

    [Fact] public async Task ItIsTriedAgainOnlyOnce()
    {
        var hands = new FakeHands([Shop.Screen], new ElementGoneException(), new ElementGoneException());
        var brain = new FakeBrain([[Shop.Click(4)], [Done()]]);
        await Shop.Engine(hands, brain).Run(new("mostra só os que estão em aberto"));
        Assert.Empty(hands.Performed);
        Assert.Equal("falhou: clicar em “Filtrar”. O elemento saiu da tela.", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task WhatNeedsAYesAsksAgainBeforeTheSecondTry()
    {
        var hands = new FakeHands([Shop.Screen], new ElementGoneException());
        var answers = new PausableAnswers();
        await Shop.Engine(hands, new FakeBrain([[Shop.Click(2), Done()]]), answers).Run(new("manda isso para ela agora"));
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
        Assert.Equal(["Posso clicar em “Enviar”?", "Posso clicar em “Enviar”?"], answers.Questions);
    }
}

public class RestrictionTests
{
    private static Restrictions Said(params string[] said) => new(said);
    private static string? Forbidden(string said, string label) => Said(said).Forbids(new Step.Click(label));

    [Theory]
    [InlineData("prepara uma cobrança para cada um e não envie nada", "Enviar")]
    [InlineData("responde a Ana mas não envia", "Enviar mensagem")]
    [InlineData("deixa tudo como rascunho", "Send")]
    [InlineData("preenche o nome com Ana sem salvar", "Salvar")]
    [InlineData("Espera, não salva ainda.", "Salvar alterações")]
    [InlineData("arruma a pasta e não apaga nada", "Mover para o Lixo")]
    [InlineData("arruma a pasta e não apaga nada", "Move to Recycle Bin")]
    [InlineData("monta o carrinho mas não finaliza a compra", "Finalizar pedido")]
    [InlineData("abre o cadastro e não clica em Continuar", "Continuar")]
    [InlineData("Não pica no Bruno Reis", "Bruno Reis")]
    [InlineData("abre o cadastro mas não quica em Continuar", "Continuar")]
    [InlineData("não clica em Voltar e me mostra o Bruno", "Voltar")]
    [InlineData("não clica em Continuar mas preenche o nome", "Continuar")]
    [InlineData("não aperta Filtrar, abre o Bruno", "Filtrar")]
    [InlineData("não clica em Filtrar depois abre o Bruno", "Filtrar")]
    [InlineData("não clica em Voltar e pode abrir o Bruno", "Voltar")]
    [InlineData("não clica em Continuar e sair", "Continuar e sair")]
    [InlineData("não clica em Salvar então mostre a lista", "Salvar")]
    [InlineData("não clica em Busca e troca", "Busca e troca")]
    [InlineData("não clica em Lembrar depois e abre o Bruno", "Lembrar depois")]
    [InlineData("não clica em Continuar mas depois abre o Bruno", "Continuar")]
    [InlineData("não clica em Continuar porque ainda falta o nome", "Continuar")]
    [InlineData("não clica em Continuar até eu mandar", "Continuar")]
    [InlineData("não clica em Continuar por favor", "Continuar")]
    [InlineData("não clica em Continuar ainda não", "Continuar")]
    [InlineData("não clica em Continuar de jeito nenhum", "Continuar")]
    [InlineData("não clica em Continuar que eu ainda vou mexer", "Continuar")]
    [InlineData("não clica em Continuar quero ver antes", "Continuar")]
    [InlineData("não clica em Continuar e espera", "Continuar")]
    [InlineData("não clica em Continuar e para", "Continuar")]
    [InlineData("não clica em Continuar e vai para a lista", "Continuar")]
    [InlineData("não clica em Continuar e depois me diz o total", "Continuar")]
    [InlineData("não clica em Continuar e você abre o Bruno", "Continuar")]
    [InlineData("não clica mais em Continuar", "Continuar")]
    [InlineData("não clica em Filtrar nem em Voltar", "Filtrar")]
    [InlineData("não clica em Filtrar nem em Voltar", "Voltar")]
    [InlineData("não clica em Filtrar, nem em Voltar", "Voltar")]
    [InlineData("não clica em Filtrar ou Voltar", "Voltar")]
    [InlineData("não clica em Filtrar nem Voltar", "Voltar")]
    [InlineData("não clica em Filtrar nem clica em Voltar", "Voltar")]
    [InlineData("não clica no Filtrar e no Voltar", "Filtrar")]
    [InlineData("não clica no Filtrar e no Voltar", "Voltar")]
    [InlineData("não clica em Ver mais", "Ver mais")]
    [InlineData("não clica em Salvar para depois", "Salvar para depois")]
    [InlineData("não clica em Sair sem salvar", "Sair sem salvar")]
    [InlineData("não clica em Voltar porém abre o Bruno", "Voltar")]
    [InlineData("não clica em Esqueci a senha", "Esqueci a senha")]
    [InlineData("não clica em Entrar no grupo", "Entrar no grupo")]
    [InlineData("não clica em A receber", "A receber")]
    [InlineData("não clica em Agora não", "Agora não")]
    [InlineData("não clica em Ver o recado e abre o Bruno", "Ver o recado")]
    [InlineData("não clica em Continuar e não clica em Voltar", "Continuar")]
    [InlineData("não clica em Continuar e não clica em Voltar", "Voltar")]
    [InlineData("não clica em Continuar não clica em Voltar", "Continuar")]
    [InlineData("não clica em Continuar tá bom", "Continuar")]
    [InlineData("não clica em Continuar viu", "Continuar")]
    [InlineData("abre o Bruno sem clicar em Continuar", "Continuar")]
    [InlineData("abre o Bruno, não quero que você clique em Continuar", "Continuar")]
    [InlineData("não quero que clique em Continuar", "Continuar")]
    [InlineData("nunca clica em Continuar", "Continuar")]
    [InlineData("jamais clique em Continuar", "Continuar")]
    [InlineData("não clica em Continuar ok", "Continuar")]
    [InlineData("fecha a janela sem eu salvar", "Salvar")]
    [InlineData("escreve obrigado a você, não salva", "Salvar")]
    [InlineData("você não pode clicar em Continuar", "Continuar")]
    [InlineData("escreve oi, só que não salva", "Salvar")]
    [InlineData("escreve oi só que não salva", "Salvar")]
    [InlineData("escreve oi, não quero que você salve", "Salvar")]
    [InlineData("escreve oi, você não pode salvar", "Salvar")]
    [InlineData("escreve oi e nunca salve", "Salvar")]
    [InlineData("escreve oi, eu não quero salvar", "Salvar")]
    [InlineData("escreve oi, eu não quero que você salve", "Salvar")]
    [InlineData("escreve oi, mas eu não quero que você salve", "Salvar")]
    [InlineData("escreve oi e você não vai salvar", "Salvar")]
    [InlineData("você não pode clicar em Voltar", "Voltar")]
    [InlineData("escreve oi, só que não envia", "Enviar")]
    [InlineData("escreve oi, não quero que você envie", "Enviar")]
    [InlineData("Não, não clica em Voltar", "Voltar")]
    [InlineData("Não, salva", "Salvar")]
    public void WhatWasForbiddenIsNotTouched(string said, string label) => Assert.NotNull(Forbidden(said, label));

    [Theory]
    [InlineData("responde dizendo que a loja não envia hoje", "Enviar")]
    [InlineData("marca os clientes que não pagaram", "Pagar")]
    [InlineData("abre quem não paga há dois meses", "Pagar")]
    [InlineData("não envie nada", "Salvar")]
    [InlineData("não salva ainda", "Enviar")]
    [InlineData("salva e envia", "Enviar")]
    [InlineData("não clica em Continuar", "Salvar")]
    [InlineData("deixa tudo como rascunho", "Salvar rascunho")]
    [InlineData("não envie, só salva", "Salvar")]
    [InlineData("não clica em Continuar e sair", "Continuar")]
    [InlineData("não clica em Voltar e abre o Bruno", "Bruno")]
    [InlineData("não clica em Salvar para depois", "Abrir")]
    [InlineData("não clica em Continuar e sair", "Sair")]
    [InlineData("não clica em Lista de compra", "Lista")]
    [InlineData("não clica em Salvar para depois", "Salvar")]
    [InlineData("não clica em Continuar se o nome estiver vazio", "Continuar")]
    [InlineData("escreve ana no nome, nem clica em Voltar", "Ana")]
    [InlineData("escreve ana no nome, nem no telefone", "telefone")]
    [InlineData("mostra os clientes sem compra", "Finalizar compra")]
    [InlineData("Não, clica em Voltar", "Voltar")]
    [InlineData("Não. Clica em Voltar.", "Voltar")]
    [InlineData("Não, não, clica em Voltar", "Voltar")]
    [InlineData("Não, pode clicar em Voltar", "Voltar")]
    [InlineData("não clica em Continuar e não clica em Voltar", "Bruno")]
    [InlineData("a Ana não salva nada, salva você", "Salvar")]
    [InlineData("quero que você salve", "Salvar")]
    [InlineData("quem não salvou perde, então salva", "Salvar")]
    [InlineData("o que eu não quero é perder, salva", "Salvar")]
    [InlineData("você salva para mim?", "Salvar")]
    [InlineData("eu quero salvar", "Salvar")]
    [InlineData("depois salva", "Salvar")]
    [InlineData("não esquece de salvar", "Salvar")]
    [InlineData("não deixa de salvar", "Salvar")]
    [InlineData("não quero esperar, salva logo", "Salvar")]
    [InlineData("não para, salva", "Salvar")]
    [InlineData("Avisa a Ana que não é para enviar o contrato", "Enviar")]
    [InlineData("Fala para a Ana que não precisa mandar o relatório", "Enviar")]
    [InlineData("Manda uma mensagem para a Ana dizendo para não mandar mais nada", "Enviar")]
    [InlineData("Avisa a Ana que eu não vou mandar o relatório", "Enviar")]
    [InlineData("Fala para a Ana para não mandar o relatório", "Enviar")]
    [InlineData("Manda para o Bruno que você não manda em mim", "Enviar")]
    [InlineData("Avisa a Ana que nunca envie isso", "Enviar")]
    [InlineData("Fala para a Ana que não quero que envie", "Enviar")]
    public void TheRestStaysAllowed(string said, string label) => Assert.Null(Forbidden(said, label));

    [Fact] public void ShortcutsCount()
    {
        Assert.NotNull(Said("não salva ainda").Forbids(new Step.Key("ctrl+s")));
        Assert.NotNull(Said("não envia").Forbids(new Step.Key("alt+s")));
        Assert.NotNull(Said("não envia").Forbids(new Step.Key("ctrl+return")));
        Assert.Null(Said("não envia").Forbids(new Step.Key("ctrl+s")));
        Assert.NotNull(Said("não envia").Forbids(new Step.Key("return"), enterSends: true));
        Assert.Null(Said("não envia").Forbids(new Step.Key("return")));
    }

    [Theory]
    [InlineData("delete", "explorer", true)]
    [InlineData("ctrl+d", "explorer", true)]
    [InlineData("shift+delete", "outlook", true)]
    [InlineData("delete", "notepad", false)]
    [InlineData("ctrl+d", "chrome", false)]
    public void TheKeysThatDeleteDependOnTheApp(string keys, string app, bool isForbidden) =>
        Assert.Equal(isForbidden, Said("arruma a pasta e não apaga nada").Forbids(new Step.Key(keys), app) is not null);

    [Fact] public void ALineBreakThatSendsCounts()
    {
        Assert.NotNull(Said("não envia").Forbids(new Step.Type("oi\n"), enterSends: true));
        Assert.Null(Said("não envia").Forbids(new Step.Type("oi\n")));
        Assert.Null(Said("não envia").Forbids(new Step.Type("oi"), enterSends: true));
    }

    [Theory]
    [InlineData("pode enviar")]
    [InlineData("agora envia")]
    [InlineData("Tá bom, pode mandar")]
    [InlineData("tá bom pode mandar")]
    [InlineData("então envia")]
    [InlineData("ok, manda")]
    [InlineData("já pode enviar")]
    [InlineData("sim, envia")]
    public void ALaterOrderLiftsIt(string later) => Assert.Null(Said("escreve para a Ana e não envia", later).Forbids(new Step.Click("Enviar")));

    [Fact] public void ALaterOrderAboutSomethingElseDoesNotLiftIt() =>
        Assert.NotNull(Said("escreve para a Ana e não envia", "agora salva").Forbids(new Step.Click("Enviar")));

    [Theory]
    [InlineData("a loja envia amanhã")]
    [InlineData("diz que a Ana manda depois")]
    [InlineData("não, não envia")]
    [InlineData("nem envia")]
    public void TalkingAboutItDoesNotLiftItEither(string later) => Assert.NotNull(Said("escreve para a Ana e não envia", later).Forbids(new Step.Click("Enviar")));

    [Fact] public void ALabelIsFreedByALaterOrder()
    {
        Assert.Null(Said("abre o cadastro e não clica em Continuar", "agora clica em Continuar").Forbids(new Step.Click("Continuar")));
        Assert.Null(Forbidden("não clica em Continuar ainda, preenche o nome e clica em Continuar", "Continuar"));
        Assert.NotNull(Said("abre o cadastro e não clica em Continuar", "clica em Salvar").Forbids(new Step.Click("Continuar")));
        Assert.Null(Said("não clica em Continuar", "agora clica em Continuar e abre o Bruno").Forbids(new Step.Click("Continuar")));
    }

    [Fact] public void ACorrectionLiftsItToo()
    {
        Assert.Null(Said("não clica em Voltar", "não, clica em Voltar").Forbids(new Step.Click("Voltar")));
        var changed = Said("não clica em Continuar", "clica em Continuar e não clica em Voltar");
        Assert.Null(changed.Forbids(new Step.Click("Continuar")));
        Assert.NotNull(changed.Forbids(new Step.Click("Voltar")));
    }

    [Theory]
    [InlineData("Não, clica em Voltar.", "Não clica em Voltar")]
    [InlineData("Não, clica em Voltar.", "Não clique em Voltar")]
    [InlineData("Não clique em Voltar", "Não, clique em Voltar.")]
    public void ACommaInEitherReadingIsACorrection(string sentence, string dictation) =>
        Assert.Null(new Restrictions(TwoReadings(sentence, 0.9, dictation, 0.8)).Forbids(new Step.Click("Voltar")));

    [Theory]
    [InlineData("Não clica em Voltar.", "Não que quem voltar")]
    [InlineData("Clica em Voltar.", "Não clica em Voltar")]
    [InlineData("Tá, clica em Voltar.", "Não clica em Voltar")]
    public void WithoutTheCommaEitherReadingForbids(string sentence, string dictation) =>
        Assert.NotNull(new Restrictions(TwoReadings(sentence, 0.9, dictation, 0.8)).Forbids(new Step.Click("Voltar")));

    [Fact] public void TheReadingThatHeardTheWholeStoryWins()
    {
        Assert.Null(new Restrictions(TwoReadings("não salva ainda, muda o título e salva", 0.9, "não salva ainda muda o título em salva", 0.6)).Forbids(new Step.Click("Salvar")));
        Assert.NotNull(new Restrictions(TwoReadings("não salva e envia", 1, "não salva e não envia", 1)).Forbids(new Step.Click("Enviar")));
    }

    [Fact] public void WhatWasForbiddenAndThenAskedStillGoesToTheModel()
    {
        ReflexParser parser = new([]);
        Assert.Empty(parser.Commands(new("não clica em Salvar, clica em Salvar")));
        Assert.Empty(parser.Sequence(new Heard("vai em rascunhos e salva")));
    }

    [Theory]
    [InlineData("fecha sem salvar", "Não Salvar")]
    [InlineData("sai sem salvar", "Sair sem salvar")]
    [InlineData("pode fechar sem salvar", "Don’t Save")]
    [InlineData("não apaga nada", "Não apagar")]
    [InlineData("não manda para a Ana, manda para o Bruno", "Enviar")]
    [InlineData("não salva ainda, muda o título e salva", "Salvar")]
    [InlineData("vai em rascunhos e envia o primeiro", "Enviar")]
    [InlineData("não compra esse, compra o outro", "Comprar")]
    public void WhatWasAskedForIsNotForbidden(string said, string label) => Assert.Null(Forbidden(said, label));

    [Theory]
    [InlineData("monta o carrinho, não finaliza, a compra fica para depois", "Finalizar compra")]
    [InlineData("não paga, a conta já está paga", "Pagar")]
    [InlineData("não compra nada, já comprei, tá paga", "Comprar")]
    [InlineData("não salva nem envia", "Enviar")]
    [InlineData("não envia, não envia", "Enviar")]
    [InlineData("não salva não compra o outro", "Comprar")]
    [InlineData("salva e não envia", "Enviar")]
    [InlineData("não apaga, só envia", "Excluir")]
    public void AWordThatIsNotAnOrderDoesNotLiftIt(string said, string label) => Assert.NotNull(Forbidden(said, label));

    [Fact] public async Task TheNoThatOnlyOneReadingHeardCounts()
    {
        FakeHands hands = new([Shop.Screen]);
        FakeBrain brain = new([[Do(new Step.Fill(3, "Ana")), Shop.Click(1), Done("Salvei.")], [Done("Deixei sem salvar.")]]);
        await Shop.Engine(hands, brain).Run(TwoReadings("Coloca Ana no nome e não salva", 0.9, "coloca Ana no nome e salva", 0.6));
        Assert.Equal([new HandAction.Fill(3, "Ana")], hands.Performed);
    }

    [Fact] public async Task TheNoOfOneReadingSaidMeanwhileReachesTheModel()
    {
        FakeHands hands = new([Shop.Screen]);
        FollowUps followUps = new();
        FakeBrain brain = new([[Shop.Click(1), Done("Salvei.")], [Done("Deixei sem salvar.")]]);
        followUps.Add(TwoReadings("Não salva", 0.7, "salva", 0.8));
        await Shop.Engine(hands, brain).Run(new("arruma o cadastro da loja"), followUps: followUps);
        Assert.Equal(["Não salva"], brain.Requests[0].Later);
        Assert.Empty(hands.Performed);
    }

    private static string? AfterAnswering(string answer, string question = "Está pronto. Quer que eu compartilhe agora?") =>
        new Restrictions(new Heard(answer) { Pending = new("arruma o texto da mensagem e não compartilha", question) }).Forbids(new Step.Click("Compartilhar"));

    [Theory]
    [InlineData("sim")]
    [InlineData("pode")]
    [InlineData("Pode compartilhar.")]
    [InlineData("sim, pode")]
    public void SayingYesToTheQuestionLiftsIt(string answer) => Assert.Null(AfterAnswering(answer));

    [Theory]
    [InlineData("não")]
    [InlineData("agora não")]
    [InlineData("o segundo")]
    [InlineData("a Ana")]
    [InlineData("ainda não")]
    public void AnyOtherAnswerKeepsIt(string answer) => Assert.NotNull(AfterAnswering(answer));

    [Fact] public void AYesThatTheOtherReadingHeardAsNoKeepsIt() =>
        Assert.NotNull(new Restrictions(new Heard(new Reading("sim"), new Reading("não")) { Pending = new("arruma o texto da mensagem e não compartilha", "Quer que eu compartilhe agora?") }).Forbids(new Step.Click("Compartilhar")));

    [Fact] public void AReadingWithoutWordsIsNotAYes() =>
        Assert.NotNull(new Restrictions(new Heard(new Reading("amanhã eu vejo"), new Reading("")) { Pending = new("arruma o texto da mensagem e não compartilha", "Quer que eu compartilhe agora?") }).Forbids(new Step.Click("Compartilhar")));

    [Fact] public void AnyBanMakesTheRequestOneForTheModel()
    {
        Assert.False(new Restrictions(["não clica em Continuar"]).IsEmpty);
        Assert.False(new Restrictions(["não envia", "pode enviar"]).IsEmpty);
        Assert.True(new Restrictions(["pode enviar"]).IsEmpty);
        Assert.True(new Restrictions(["não clica"]).IsEmpty);
        Assert.True(new Restrictions(["não esquece a Ana"]).IsEmpty);
        Assert.Empty(new ReflexParser([]).Commands(TwoReadings("clica em Salvar sem enviar", 1, "clica em Salvar e enviar", 1)));
    }

    [Fact] public void YesToAnotherQuestionKeepsIt() => Assert.NotNull(AfterAnswering("sim", "É a mensagem da Ana?"));

    [Fact] public async Task TheEngineRefusesWithoutAskingAndTellsTheModel()
    {
        FakeHands hands = new([Shop.Screen]);
        var companion = new PausableAnswers();
        var brain = new FakeBrain([[Shop.Click(4), Shop.Click(2), Done("Enviei.")], [Done("Deixei como rascunho.")]]);
        Assert.Equal(new Outcome.Done("Deixei como rascunho."), await Shop.Engine(hands, brain, companion).Run(new("prepara a cobrança e não envie nada")));
        Assert.Equal([new HandAction.Press(4)], hands.Performed);
        Assert.Empty(companion.Questions);
        Assert.Equal("falhou: clicar em “Enviar”. A pessoa pediu para não enviar. Siga sem isso", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task AQuestionInTheMiddleDoesNotLiftIt()
    {
        FakeHands hands = new([new("outlook", "Outlook", elements: [new(1, "button", "Enviar"), new(2, "button", "Salvar rascunho")])]);
        var brain = new FakeBrain([[Shop.Click(1), Done("Enviei.")], [Shop.Click(2), Done("Deixei no rascunho.")]]);
        var answer = new Heard("a Ana Lima") { Pending = new("responde a Ana mas não envia\nPergunta: Que tom?\nResposta: formal", "Qual Ana?") };
        Assert.Equal(new Outcome.Done("Deixei no rascunho."), await Shop.Engine(hands, brain).Run(answer));
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    }

    [Fact] public async Task AnAnswerCanLiftIt()
    {
        FakeHands hands = new([Shop.Screen]);
        var answer = new Heard("a Ana Lima, e pode enviar") { Pending = new("responde a Ana mas não envia", "Qual Ana?") };
        await Shop.Engine(hands, new FakeBrain([[Shop.Click(2), Done("Enviei.")]])).Run(answer);
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    }

    [Fact] public async Task ARestrictionSaidDuringTheTaskCounts()
    {
        FakeHands hands = new([Shop.Screen]);
        var followUps = new FollowUps();
        followUps.Add(new("não salva ainda"));
        await Shop.Engine(hands, new FakeBrain([[Shop.Click(1)], [Done()]])).Run(new("arruma o cadastro da loja"), followUps: followUps);
        Assert.Empty(hands.Performed);
    }

    [Fact] public void NothingIsDoneEarlyOrWithoutTheModel()
    {
        ReflexParser parser = new(["Notas"]);
        var heard = new Heard("rola para baixo e clica em Filtrar sem salvar");
        Assert.Empty(parser.Commands(heard));
        Assert.Empty(parser.Sequence(heard));
        Assert.NotEmpty(parser.Commands(new("clica em Filtrar")));
        Assert.Empty(parser.Commands(new("clica em Filtrar sem salvar")));
        Assert.Equal([new Step.Stop()], parser.Commands(new(new Reading("para"), new Reading("não envia"))));
        Assert.Null(Shop.Engine(new FakeHands([Shop.Screen]), new FakeBrain([[Done()]])).HeadStartOn(heard));
    }
}

public class PauseTests
{
    private sealed class InterruptedHands(FollowUps followUps) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }

        public Task<string> FrontmostAppId() => Task.FromResult(Shop.Screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Shop.Screen);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard) performed.Add(action);
            followUps.Pause();
            return Task.CompletedTask;
        }
    }

    [Fact] public async Task NothingHappensWhilePausedAndTheScreenIsReadAgain()
    {
        var followUps = new FollowUps();
        var hands = new InterruptedHands(followUps);
        var companion = new PausableAnswers();
        var brain = new FakeBrain([[Shop.Click(4), Shop.Click(1)], [Done("pronto")]]);
        var run = Shop.Engine(hands, brain, companion).Run(new("arruma o cadastro da loja"), followUps: followUps);
        await WaitUntil(() => companion.Pauses > 0);
        await Task.Delay(40);
        Assert.Equal([new HandAction.Press(4)], hands.Performed);
        Assert.Single(brain.Requests);
        followUps.Resume();
        Assert.Equal(new Outcome.Done("pronto"), await run);
        Assert.Equal([new HandAction.Press(4)], hands.Performed);
        Assert.Equal(2, brain.Requests.Length);
    }

    [Fact] public async Task StoppingWhilePausedEndsIt()
    {
        var followUps = new FollowUps();
        var companion = new PausableAnswers();
        using var stop = new CancellationTokenSource();
        followUps.Pause();
        var run = Shop.Engine(new FakeHands([Shop.Screen]), new FakeBrain([[Shop.Click(4)]]), companion).Run(new("arruma o cadastro da loja"), followUps: followUps, cancel: stop.Token);
        await WaitUntil(() => companion.Pauses > 0);
        stop.Cancel();
        Assert.Equal(new Outcome.Cancelled(), await run);
    }

    [Theory]
    [InlineData("Espera")]
    [InlineData("espera aí")]
    [InlineData("Peraí")]
    [InlineData("pera")]
    [InlineData("Calma")]
    [InlineData("Um momento")]
    [InlineData("pausa")]
    [InlineData("Espera um pouco.")]
    public void WaitingWords(string said) => Assert.Equal(SpokenControl.Pause, SpokenControls.In(new(said)));

    [Theory]
    [InlineData("Pode continuar")]
    [InlineData("continua")]
    [InlineData("Segue")]
    [InlineData("retoma")]
    [InlineData("Pode seguir.")]
    [InlineData("vai, continua")]
    public void GoingOnWords(string said) => Assert.Equal(SpokenControl.Resume, SpokenControls.In(new(said)));

    [Theory]
    [InlineData("Espera, não salva ainda")]
    [InlineData("continua no botão Salvar")]
    [InlineData("clica em Continuar")]
    [InlineData("espera carregar e clica em Salvar")]
    public void OrdersAreNotControls(string said) => Assert.Null(SpokenControls.In(new(said)));

    [Theory]
    [InlineData("Para tudo")]
    [InlineData("pare tudo")]
    [InlineData("Cancela tudo")]
    [InlineData("para com isso")]
    public void EverythingStops(string said) => Assert.Equal(new Step.Stop(), new ReflexParser([]).Parse(said));

    [Fact] public void AControlIsHeardAtOnceAtAnyPace()
    {
        ReflexParser parser = new([]);
        Assert.Equal(Milliseconds(300), parser.NeededPause(new("Espera"), Pace.Calm));
        Assert.Equal(Milliseconds(300), parser.NeededPause(new("Pode continuar"), Pace.Calm));
    }
}
