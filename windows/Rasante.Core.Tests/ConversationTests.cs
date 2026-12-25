namespace Rasante.Core.Tests;

public class ConversationTests
{
    /// <summary>A janelinha de mentira. Reclama de quem a chama fora da thread da interface.</summary>
    private sealed class FakeDisplay : IDisplay
    {
        private readonly List<string> shown = [];
        private TaskCompletionSource<bool>? answer;
        /// <summary>Quanto tempo a última frase fica na tela.</summary>
        public TimeSpan? Staying { get; private set; }
        public int Flashes { get; private set; }

        public string[] Shown => [.. shown];
        public string? Last => shown.LastOrDefault();
        public List<string> Questions { get; } = [];
        public List<string> Repeated { get; } = [];
        public bool IsTyping { get; set; }
        public Action<string>? WhenShown { get; set; }
        public bool IsAsking => answer is not null;

        public void Show(string text, TimeSpan? hidingAfter)
        {
            Assert.IsType<OneThread>(SynchronizationContext.Current);
            Staying = hidingAfter;
            shown.Add(text);
            WhenShown?.Invoke(text);
        }

        public void Flash()
        {
            Assert.IsType<OneThread>(SynchronizationContext.Current);
            Flashes++;
        }

        public void Caption(string text, CaptionKind kind, TimeSpan? hidingAfter) => Show(text, hidingAfter);

        public Task<bool> Ask(string question)
        {
            Assert.IsType<OneThread>(SynchronizationContext.Current);
            Questions.Add(question);
            answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return answer.Task;
        }

        public void RepeatQuestion(string question)
        {
            Assert.IsType<OneThread>(SynchronizationContext.Current);
            Repeated.Add(question);
        }

        public void AnswerQuestion(bool isAccepted)
        {
            Assert.IsType<OneThread>(SynchronizationContext.Current);
            answer?.SetResult(isAccepted);
            answer = null;
        }
    }

    private static readonly Snapshot Mail = new("outlook", "Mail", elements: [new(1, "button", "Salvar"), new(2, "button", "Enviar")]);
    private static readonly Snapshot Notes = new("notepad", "Notas");
    private readonly FakeDisplay display = new();

    private Conversation NewConversation(FakeHands hands, FakeBrain? brain = null, TimeSpan? answerLimit = null, TimeSpan? attention = null, TimeSpan? breath = null) =>
        new(new(["Mail", "Notas"]), hands, brain ?? new([[Done()]]), display, TimeSpan.Zero, answerLimit, attention, breath ?? Seconds(60));

    /// <summary>Uma frase inteira, da primeira voz à pausa.</summary>
    private static void Say(Heard heard, Conversation conversation)
    {
        conversation.VoiceBegan();
        conversation.Ended(heard);
    }

    private static void Say(string text, Conversation conversation) => Say(new Heard(text), conversation);

    private async Task<bool> IsQuiet()
    {
        var before = display.Shown.Length;
        await Task.Delay(60);
        return display.Shown.Length == before;
    }

    /// <summary>Um plano de dois passos que demora entre um e outro.</summary>
    private static FakeBrain SlowBrain(params PlanLine[][] next) => new([[Do(ScrollDown), Do(ScrollUp), Done()], .. next], stop => Task.Delay(500, stop));

    private static readonly HandAction Down = new HandAction.Scroll(ScrollDirection.Down), Up = new HandAction.Scroll(ScrollDirection.Up);

    [Fact] public Task RoutinesStopAtTheFirstRefusalWithoutCallingTheModel() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        FakeBrain brain = new([[Done()]]);
        var conversation = NewConversation(hands, brain);
        conversation.Routines = () => [new("trabalho", ["Abre Mail", "Clica em Enviar", "Abre Notas"])];
        conversation.Wrote("rotina trabalho");
        await WaitUntil(() => display.IsAsking || display.Shown.Length > 0);
        Assert.True(display.IsAsking);
        display.AnswerQuestion(true);
        await WaitUntil(() => display.Questions.Count == 2 || display.Shown.Contains("Rotina concluída."));
        Assert.Equal(2, display.Questions.Count);
        display.AnswerQuestion(false);
        await WaitUntil(() => display.Last == "Certo, não fiz.");
        Assert.Equal([new HandAction.OpenApp("Mail")], hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Fact] public Task AnUnknownRoutineDoesNotGoToTheModel() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        FakeBrain brain = new([[Done()]]);
        Say("rotina desconhecida", NewConversation(hands, brain));
        await WaitUntil(() => display.Shown.Length > 0);
        Assert.Equal("Não reconheci a rotina. Confira o nome nos ajustes.", display.Last);
        Assert.Empty(hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Theory]
    [InlineData("rotina")]
    [InlineData("rotina manhã")]
    public Task ARoutineWithoutANameOfItsOwnIsNotGuessed(string said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.Routines = () => [new("Manhã", ["Rola para baixo"]), new("manha", ["Rola para cima"])];
        Say(said, conversation);
        await WaitUntil(() => display.Shown.Length > 0);
        Assert.Equal("Não reconheci a rotina. Confira o nome nos ajustes.", display.Last);
        Assert.Empty(display.Questions);
        Assert.Empty(hands.Performed);
    });

    [Theory]
    [InlineData("rotina rola para baixo e depois me mostra a página")]
    [InlineData("rotina rola para baixo e clica em Salvar")]
    public Task ARoutineIsNeverStartedInTheMiddleOfTheSentence(string said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        FakeBrain brain = new([[Done()]]);
        var conversation = NewConversation(hands, brain);
        Heard heard = new(said);
        conversation.VoiceBegan();
        conversation.Preview(heard);
        conversation.MayHaveEnded(heard);
        Assert.True(await IsQuiet());
        Assert.Empty(hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Fact] public Task AfterARoutineTheNextRequestIsHeard() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.Routines = () => [new("descer", ["Rola para baixo", "Janela à esquerda"])];
        Say("executar rotina descer", conversation);
        Say("rola para cima", conversation);
        await WaitUntil(() => display.IsAsking);
        display.AnswerQuestion(true);
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal([Down, Up], hands.Performed);
        Assert.Equal([WindowPlacement.Left], hands.Placed);
        Assert.Contains("Rotina concluída.", display.Shown);
    });

    [Fact] public Task ARoutineCountsAsAnyOtherRequest() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Done("Ok.")]]);
        var conversation = NewConversation(new([Mail]), brain, attention: Milliseconds(400));
        var measures = new List<Measure>();
        conversation.OnMeasure = measures.Add;
        conversation.NeedsName = () => true;
        conversation.Routines = () => [new("descer", ["Rola para baixo"])];
        Say(Called("rotina descer"), conversation);
        await WaitUntil(() => display.IsAsking);
        display.AnswerQuestion(true);
        await WaitUntil(() => display.Last == "Rotina concluída.");
        Say("faz de novo", conversation);
        await WaitUntil(() => display.Last == "Ok.");
        Assert.Equal(["“rotina descer” → Rotina concluída."], brain.Requests[^1].Recent);
        Assert.Equal(2, measures.Count);
        Assert.Equal("done", measures[0].Outcome);
        Assert.Equal(1, measures[0].Actions);
    });

    [Theory]
    [InlineData("rotina descer")]
    [InlineData("clica em avançar")]
    public Task EscWithAQuestionOnTheScreenIsNotARefusal(string said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Shop]);
        var conversation = AtTheShop(hands, new([[Done()]]), Forward);
        conversation.Routines = () => [new("descer", ["Rola para baixo"])];
        Say(said, conversation);
        await WaitUntil(() => display.IsAsking);
        conversation.Interrupt();
        await WaitUntil(() => display.Last is "Parei." or "Certo, não fiz.");
        Assert.Equal("Parei.", display.Last);
        Assert.Empty(hands.Performed);
    });

    [Fact] public Task LookingForAMisheardNameKeepsTheEarlyPlanValid() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]) { Renumbers = true };
        FakeBrain brain = new([[Do(new Step.ClickRef(101)), Done("Salvei.")]]);
        var conversation = NewConversation(hands, brain);
        Heard heard = new("Clica aí salvar e depois vem continuar");
        conversation.Labels = () => ["Salvar", "Enviar"];
        conversation.VoiceBegan();
        conversation.MayHaveEnded(heard);
        await WaitUntil(() => brain.Requests.Length > 0);
        conversation.Ended(heard);
        await WaitUntil(() => display.Shown.Contains("Salvei."));
        Assert.Equal([new HandAction.Press(101)], hands.Performed);
        Assert.Single(brain.Requests);
    });

    private static readonly Snapshot Shop = new("loja", "Loja", "Carrinho", [new(1, "button", "Continuar"), new(2, "button", "Enviar")]);

    private Conversation AtTheShop(FakeHands hands, FakeBrain brain, params LabelCorrection[] saved)
    {
        var conversation = NewConversation(hands, brain);
        conversation.Labels = () => ["Continuar", "Enviar"];
        conversation.Corrections = () => saved;
        return conversation;
    }

    private static readonly LabelCorrection Forward = new("loja", "avançar", "Continuar");

    [Fact] public Task ASavedNameIsClickedAfterAYes() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Shop]) { Renumbers = true };
        FakeBrain brain = new([[Done()]]);
        var conversation = AtTheShop(hands, brain, Forward);
        Heard heard = new("clica em avançar");
        conversation.VoiceBegan();
        conversation.MayHaveEnded(heard);
        Assert.True(await IsQuiet());
        conversation.Ended(heard);
        await WaitUntil(() => display.IsAsking);
        Assert.Equal(["Você quis dizer clicar em “Continuar” no Loja?"], display.Questions);
        Assert.Empty(hands.Performed);
        display.AnswerQuestion(true);
        await WaitUntil(() => display.Last == "Feito.");
        Assert.Equal([new HandAction.Press(201)], hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Fact] public Task ANameHeardByOnlyOneOfThemIsNotAskedInThePause() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Shop]);
        FakeBrain brain = new([[Done()]]);
        var conversation = AtTheShop(hands, brain);
        var heard = TwoReadings("E em continuar o Vasco.", 0.9, "Continuar", 0.9);
        conversation.VoiceBegan();
        conversation.MayHaveEnded(heard);
        Assert.True(await IsQuiet());
        conversation.Ended(heard);
        await WaitUntil(() => display.IsAsking);
        Assert.Equal(["Você quis dizer clicar em “Continuar” no Loja?"], display.Questions);
        display.AnswerQuestion(true);
        await WaitUntil(() => display.Last == "Feito.");
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Fact] public Task ACircleIsForTheEyesAndNotForACorrection() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Ignore]]);
        var conversation = AtTheShop(new([new("loja", "Loja", "Carrinho", [new(1, "button", "Círculo azur")])]), brain);
        conversation.Labels = () => ["Círculo azur"];
        Say("clica no círculo azul", conversation);
        await WaitUntil(() => display.IsAsking || brain.Requests.Length > 1);
        Assert.Empty(display.Questions);
        Assert.Equal([0, 1], brain.Requests.Select(request => request.Failures));
    });

    [Fact] public Task ARefusedCorrectionClicksNothing() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Shop]);
        FakeBrain brain = new([[Done()]]);
        Say("clica em avançar", AtTheShop(hands, brain, Forward));
        await WaitUntil(() => display.IsAsking);
        display.AnswerQuestion(false);
        await WaitUntil(() => display.Last == "Certo, não fiz.");
        Assert.Empty(hands.Performed);
        Assert.Empty(brain.Requests);
    });

    public static readonly TheoryData<Snapshot> OtherShops =
    [
        new Snapshot("notepad", "Notas", "Carrinho", [new(1, "button", "Continuar")]), new Snapshot("loja", "Loja", "Pagamento", [new(1, "button", "Continuar")]),
        new Snapshot("loja", "Loja", "Carrinho", [new(1, "button", "Continuar", IsEnabled: false)]), new Snapshot("loja", "Loja", "Carrinho", [new(1, "button", "Continuar"), new(2, "link", "Continuar")]),
        new Snapshot("loja", "Loja", "Carrinho", [new(1, "button", "Avançar"), new(2, "button", "Continuar")]),
    ];

    [Theory, MemberData(nameof(OtherShops))]
    public Task AScreenThatChangedWhileItAskedIsNotTouched(Snapshot now) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Shop]);
        FakeBrain brain = new([[Done()]]);
        Say("clica em avançar", AtTheShop(hands, brain, Forward));
        await WaitUntil(() => display.IsAsking);
        hands.BringToFront(now);
        display.AnswerQuestion(true);
        await WaitUntil(() => display.Last == "Parei.");
        Assert.Empty(hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Fact] public Task WhatWasWrittenWasNotMisheard() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Shop]);
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Done("Ok.")]]);
        AtTheShop(hands, brain, Forward).Wrote("clica em avançar");
        await WaitUntil(() => display.Last == "Ok.");
        Assert.Empty(display.Questions);
        Assert.Single(brain.Requests);
    });

    [Fact] public Task TheEarlyPlanIsDroppedWhenTheCorrectionTakesItsPlace() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Shop]);
        FakeBrain brain = new([[Done()]], stop => Task.Delay(5000, stop));
        var conversation = AtTheShop(hands, brain);
        Heard heard = new("clica em continua");
        conversation.VoiceBegan();
        conversation.MayHaveEnded(heard);
        await WaitUntil(() => brain.Requests.Length == 1);
        conversation.Ended(heard);
        await WaitUntil(() => display.IsAsking);
        display.AnswerQuestion(true);
        await WaitUntil(() => display.Last == "Feito.");
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.True(Assert.Single(brain.Stops).IsCancellationRequested);
    });

    [Fact] public Task ACircleHeardAsACircusIsReadAsACircle() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Done("Ok.")]]);
        var conversation = AtTheShop(new([Shop]), brain);
        Heard heard = new("Clica no circo azul");
        conversation.VoiceBegan();
        conversation.MayHaveEnded(heard);
        await WaitUntil(() => brain.Requests.Length == 1);
        conversation.Ended(heard);
        await WaitUntil(() => display.Last == "Ok.");
        Assert.Equal("Clica no círculo azul", Assert.Single(brain.Requests).Utterance);
        Assert.Empty(display.Questions);
        Assert.Contains("Clica no circo azul", display.Shown);
    });

    [Fact] public Task OpeningsAndScrollsAreKeptForANewRoutine() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        List<string> steps = [];
        var conversation = NewConversation(hands);
        conversation.OnLocalStep = steps.Add;
        foreach (var said in new[] { "abre o e-mail", "Rola para baixo", "clica em Salvar", "abre o Mail e rola para baixo", "desfaz" }) Say(said, conversation);
        await WaitUntil(() => hands.Performed.Length == 6);
        await IsQuiet();
        Assert.Equal(["Abre Mail", "Rola para baixo"], steps);
    });

    [Fact] public Task WhatWasNotDoneIsNotKept() => OneThread.Run(async () =>
    {
        FakeHands hands = new([new("1password", "1Password", elements: Mail.Elements)]);
        List<string> steps = [];
        var conversation = NewConversation(hands);
        conversation.OnLocalStep = steps.Add;
        Say("Rola para baixo", conversation);
        await WaitUntil(() => display.Shown.Length > 1);
        await IsQuiet();
        Assert.Empty(hands.Performed);
        Assert.Empty(steps);
    });

    [Fact] public Task DoesOneRequestAtATimeInTheOrderTheyWereSaid() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("rola para baixo", conversation);
        Say("clica em Salvar", conversation);
        Say("rola para cima", conversation);
        await WaitUntil(() => hands.Performed.Length == 3);
        Assert.Equal([Down, new HandAction.Press(1), Up], hands.Performed);
    });

    /// <summary>Antes, um pedido longo ficava meio minuto com a mesma frase na tela, como se nada acontecesse.</summary>
    [Fact] public Task TellsWhatItIsDoingAtEachStep() => OneThread.Run(async () =>
    {
        var conversation = NewConversation(new([Mail]), new([[Do(new Step.ClickRef(1)), Do(ScrollDown), Done("Pronto.")]]));
        Say("grava e desce", conversation);
        await WaitUntil(() => display.Last == "Pronto.");
        Assert.Equal(["grava e desce", "grava e desce\nPensando…", "grava e desce\nClicar em “Salvar”…", "grava e desce\nRolar para baixo…", "Pronto."], display.Shown);
    });

    private sealed class SlowHands(Snapshot? screen = null, TimeSpan? pace = null, bool isHeld = false) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }
        public void LetGo() => released.TrySetResult();

        public Task<string> FrontmostAppId() => Task.FromResult((screen ?? Mail).AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(screen ?? Mail);

        public async Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard) performed.Add(action);
            await Task.Delay(pace ?? Milliseconds(150), cancel);
            if (isHeld) await released.Task.WaitAsync(cancel);
        }
    }

    private static readonly PlanLine[] Walk = [Do(ScrollDown), Do(ScrollUp), Do(ScrollDown), Done("Arrumei.")];

    private async Task<Conversation> LongTask(SlowHands hands, FakeBrain brain)
    {
        Conversation conversation = new(new(["Mail", "Notas"]), hands, brain, display, TimeSpan.Zero);
        Say("arruma as mensagens de ontem", conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        return conversation;
    }

    private Task UntilPaused() => WaitUntil(() => display.Last?.Contains("Pausado") == true);
    private Task UntilTidy() => WaitUntil(() => display.Shown.Contains("Arrumei."));

    [Fact] public Task WaitHoldsTheTaskUntilToldToGoOn() => OneThread.Run(async () =>
    {
        SlowHands hands = new(isHeld: true);
        FakeBrain brain = new([Walk, [Done("Arrumei.")]]);
        var conversation = await LongTask(hands, brain);
        Say("Espera", conversation);
        hands.LetGo();
        await UntilPaused();
        Assert.True(await IsQuiet());
        Assert.Single(hands.Performed);
        Say("Pode continuar", conversation);
        await UntilTidy();
        Assert.Equal("Arrumei.", display.Last);
        Assert.Equal(2, brain.Requests.Length);
        Assert.Empty(brain.Requests[^1].Later);
    });

    private static readonly Snapshot Preparing = new("loja", "Loja", elements: [new(1, "text", "Preparando")]);
    private static readonly Snapshot Ready = new("loja", "Loja", elements: [new(1, "button", "Baixar")]);

    private async Task<Conversation> Waiting(FakeHands hands, FakeBrain? brain = null, params string[] labels)
    {
        var conversation = NewConversation(hands, brain);
        conversation.Labels = () => labels;
        Say("Clica em Baixar assim que aparecer", conversation);
        await WaitUntil(() => display.Last?.Contains("Esperando “baixar” aparecer") == true);
        return conversation;
    }

    public static readonly TheoryData<string[]> NamesRead = new() { Array.Empty<string>(), new[] { "Preparando" } };

    [Theory, MemberData(nameof(NamesRead))]
    public Task WaitHoldsTheClickOnAButtonThatIsStillToCome(string[] labels) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Preparing]);
        var conversation = await Waiting(hands, labels: labels);
        Say("Espera", conversation);
        await UntilPaused();
        hands.BringToFront(Ready);
        Assert.True(await IsQuiet());
        Assert.Empty(hands.Performed);
        Say("Pode continuar", conversation);
        await WaitUntil(() => display.Last == "Cliquei em “Baixar” assim que apareceu.");
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
    });

    [Theory, MemberData(nameof(NamesRead))]
    public Task ANoSaidBeforeTheButtonComesGoesToTheModel(string[] labels) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Preparing]);
        FakeBrain brain = new([[Done("Tudo bem, não clico.")]]);
        var conversation = await Waiting(hands, brain, labels);
        Say("não clica mais", conversation);
        hands.BringToFront(Ready);
        await WaitUntil(() => display.Last == "Tudo bem, não clico.");
        Assert.Equal("Tudo bem, não clico.", display.Last);
        Assert.True(await IsQuiet());
        Assert.Empty(hands.Performed);
        Assert.Equal(["não clica mais"], brain.Requests[0].Later);
    });

    [Theory, MemberData(nameof(NamesRead))]
    public Task ANoSaidBeforeTheSecondButtonComesAlsoGoes(string[] labels) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Ready]);
        FakeBrain brain = new([[Done("Tudo bem, não abro.")]]);
        var conversation = NewConversation(hands, brain);
        conversation.Labels = () => labels;
        Say("Clica em Baixar e clica em Abrir assim que aparecer", conversation);
        await WaitUntil(() => display.Last?.Contains("Esperando “abrir” aparecer") == true);
        Say("não abre mais", conversation);
        await WaitUntil(() => display.Last == "Tudo bem, não abro.");
        Assert.Equal("Tudo bem, não abro.", display.Last);
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Equal(["não abre mais"], brain.Requests[0].Later);
    });

    [Fact] public Task WaitHoldsAsSoonAsItIsHeardAndTheRestOfThePhraseGoesOn() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([Walk, [Done("Arrumei.")]]);
        var conversation = await LongTask(new(), brain);
        conversation.VoiceBegan();
        conversation.Preview(new("Espera"));
        await UntilPaused();
        conversation.Ended(new("Espera, não salva ainda"));
        await UntilTidy();
        Assert.Equal(["Espera, não salva ainda"], brain.Requests[^1].Later);
    });

    [Fact] public Task ANoiseThatSoundedLikeWaitDoesNotHoldForever() => OneThread.Run(async () =>
    {
        var conversation = await LongTask(new(), new([Walk, [Done("Arrumei.")]]));
        conversation.Preview(new("Espera"));
        conversation.Forget();
        await UntilTidy();
        Assert.Equal("Arrumei.", display.Last);
    });

    [Fact] public Task ANoiseThatSoundedLikeWaitWhileItThoughtCostsNothing() => OneThread.Run(async () =>
    {
        async Task<int> Asked(Action<Conversation> whileThinking)
        {
            var before = display.Shown.Length;
            FakeBrain brain = new([Walk, [Done("Arrumei.")]]);
            Conversation conversation = null!;
            conversation = new(new(["Mail"]), new SlowHands(), new Pondering(brain, () => whileThinking(conversation)), display, TimeSpan.Zero);
            Say("arruma as mensagens de ontem", conversation);
            await WaitUntil(() => display.Shown[before..].Contains("Arrumei."));
            return brain.Requests.Length;
        }

        var calm = await Asked(_ => { });
        Assert.Equal(calm, await Asked(conversation =>
        {
            conversation.Preview(new("Espera"));
            conversation.Forget();
        }));
    });

    [Fact] public Task WhatIsSaidDuringThePauseWaitsForGoOn() => OneThread.Run(async () =>
    {
        SlowHands hands = new(isHeld: true);
        FakeBrain brain = new([Walk, [Done("Arrumei.")]]);
        var conversation = await LongTask(hands, brain);
        Say("Espera", conversation);
        hands.LetGo();
        await UntilPaused();
        Say("só as da Ana", conversation);
        Assert.True(await IsQuiet());
        Assert.Single(hands.Performed);
        Say("continua", conversation);
        await UntilTidy();
        Assert.Equal(["só as da Ana"], brain.Requests[^1].Later);
    });

    [Fact] public Task StopEndsAPausedTask() => OneThread.Run(async () =>
    {
        SlowHands hands = new(isHeld: true);
        var conversation = await LongTask(hands, new([Walk]));
        Say("Espera", conversation);
        hands.LetGo();
        await UntilPaused();
        Say("Para tudo", conversation);
        await WaitUntil(() => display.Last == "Parei.");
        Assert.Single(hands.Performed);
    });

    [Fact] public Task WaitWithNothingRunningIsJustTalk() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Done()]]);
        Say("Espera aí", NewConversation(new([Mail]), brain));
        Assert.True(await IsQuiet());
        Assert.Empty(brain.Requests);
    });

    [Fact] public Task EachRequestIsMeasuredFromTheEndOfTheVoice() => OneThread.Run(async () =>
    {
        var measures = new List<Measure>();
        var conversation = NewConversation(new([Mail]), new([[Do(new Step.ClickRef(1)), Done("Pronto.")]]));
        conversation.OnMeasure = measures.Add;
        conversation.VoiceBegan();
        conversation.Preview(new("grava e desce"));
        conversation.Ended(new("grava e desce"), Milliseconds(400));
        await WaitUntil(() => measures.Count == 1);
        conversation.Wrote("rola para baixo");
        await WaitUntil(() => measures.Count == 2);
        Assert.Equal([MeasureMode.Voice, MeasureMode.Text], measures.Select(measure => measure.Mode));
        Assert.Equal([MeasureKind.Model, MeasureKind.Local], measures.Select(measure => measure.Kind));
        Assert.True(measures[0].Total >= 400);
        Assert.NotNull(measures[0].FirstPartial);
        Assert.Null(measures[1].FirstPartial);
        Assert.All(measures, measure => Assert.Equal(1, measure.Actions));
    });

    [Fact] public Task ASpokenYesAnswersTheQuestion() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        await Task.Delay(350);
        Say("sim", conversation);
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    });

    /// <summary>Você diz "sim" a alguém, e a pergunta aparece antes de a frase terminar de chegar.</summary>
    [Fact] public Task AYesThatBeganBeforeTheQuestionIsNotAnAnswer() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        conversation.VoiceBegan();
        await WaitUntil(() => display.IsAsking);
        await Task.Delay(350);
        conversation.Ended(new("sim"));
        Assert.True(display.IsAsking);
        Assert.Empty(hands.Performed);
        display.AnswerQuestion(false);
    });

    /// <summary>O reconhecedor perde o "não" de "não pode fazer".</summary>
    public static readonly TheoryData<Heard> AlmostYes = [TwoReadings("Eu podia fazer.", 0.49, "Pode fazer", 0.51), TwoReadings("confirma.", 0.75, "Confirma", 0.03), new Heard("pode")];

    [Theory, MemberData(nameof(AlmostYes))]
    public Task OnlyTheWordYesAuthorizes(Heard said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        await Task.Delay(350);
        Say(said, conversation);
        Assert.True(display.IsAsking);
        Assert.Empty(hands.Performed);
        display.AnswerQuestion(false);
    });

    [Theory]
    [InlineData("talvez depois")]
    [InlineData("pode")]
    public Task AnAnswerThatWasNotUnderstoodRepeatsTheQuestion(string said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.IsListening = true;
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        await Task.Delay(350);
        Say(said, conversation);
        Assert.Equal(["Não entendi. Posso clicar em “Enviar”? Diga “sim, pode” ou “não”."], display.Repeated);
        Assert.True(display.IsAsking);
        Assert.Empty(hands.Performed);
        Say("sim", conversation);
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
        Assert.Single(display.Repeated);
    });

    [Fact] public Task AnAnswerInWholeWordsIsTaken() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        await Task.Delay(350);
        Say("Sim, pode enviar.", conversation);
        Assert.False(display.IsAsking);
        await WaitUntil(() => !conversation.IsWorking);
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    });

    public static readonly TheoryData<Heard> Blurred = [TwoReadings("Menu.", 0.45, "Melo", 0.3), TwoReadings("Xinga.", 0.6, "", 0), TwoReadings("Olha", 0.5, "Ar", 0.2)];

    [Theory, MemberData(nameof(Blurred))]
    public Task WhatWasNotUnderstoodBringsTheQuestionBack(Heard said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        await Task.Delay(350);
        Say(said, conversation);
        Assert.True(display.IsAsking);
        Assert.Equal(["Não entendi. Posso clicar em “Enviar”? Diga “sim, pode” ou “não”."], display.Repeated);
        Assert.Empty(hands.Performed);
        display.AnswerQuestion(false);
    });

    [Theory]
    [InlineData("Parei")]
    [InlineData("Parece")]
    [InlineData("Pra")]
    [InlineData("Chega")]
    public Task AStopHeardWrongAlsoDeclines(string said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        Say(said, conversation);
        Assert.False(display.IsAsking);
        await WaitUntil(() => !conversation.IsWorking);
        Assert.Empty(hands.Performed);
    });

    [Fact] public Task TheEarsKnowWhatIsGoingOn() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        List<Moment> moments = [];
        conversation.OnMoment = moments.Add;
        Say("clica em Enviar", conversation);
        Assert.Equal(Moment.Working, moments[^1]);
        await WaitUntil(() => display.IsAsking);
        Assert.Equal(Moment.Asking, moments[^1]);
        display.AnswerQuestion(true);
        await WaitUntil(() => !conversation.IsWorking);
        Assert.Equal(Moment.Idle, moments[^1]);
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    });

    public static readonly TheoryData<Heard> Refusals =
        [TwoReadings("confirmar.", 0.7, "Não confirma", 0.37), new Heard("não, manda amanhã"), new Heard("cancela"), new Heard("para, por favor"), new Heard("parar")];

    [Theory, MemberData(nameof(Refusals))]
    public Task AnyNoDeclines(Heard said) => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        Say(said, conversation);
        Assert.False(display.IsAsking);
        Assert.Empty(display.Repeated);
        await WaitUntil(() => display.Last == "Certo, não fiz.");
        Assert.Equal("Certo, não fiz.", display.Last);
        Assert.Empty(hands.Performed);
    });

    [Fact] public Task SilenceIsNotAYes() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        Say("clica em Enviar", NewConversation(hands, answerLimit: Milliseconds(40)));
        await WaitUntil(() => display.Last == "Certo, não fiz.");
        Assert.Equal("Certo, não fiz.", display.Last);
        Assert.Single(display.Questions);
        Assert.Empty(hands.Performed);
    });

    /// <summary>O prazo de uma pergunta já respondida não responde à seguinte.</summary>
    [Fact] public Task AnAnsweredQuestionDoesNotAnswerTheNextOne() => OneThread.Run(async () =>
    {
        var conversation = NewConversation(new([Mail]));
        var first = conversation.Confirm("Posso?");
        display.AnswerQuestion(true);
        Assert.True(await first);
        var second = conversation.Confirm("E agora?");
        await Task.Delay(60);
        Assert.True(display.IsAsking);
        display.AnswerQuestion(true);
        Assert.True(await second);
    });

    /// <summary>Dito tarde demais para mudar o pedido que acabou, vira o próximo.</summary>
    [Fact] public Task WhatIsSaidAtTheLastInstantIsNotLost() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail], new SecureFieldRefusedException());
        var conversation = NewConversation(hands, new([[Do(new Step.Type("123")), Done()]]));
        display.WhenShown = text =>
        {
            if (!text.Contains("Digitar")) return;
            display.WhenShown = null;
            Say("rola para cima", conversation);
        };
        Say("põe a senha 123", conversation);
        await WaitUntil(() => display.Last == "Feito.");
        Assert.Contains("Nisso eu não mexo: envolve senha.", display.Shown);
        Assert.Equal([Up], hands.Performed);
    });

    [Fact] public Task WhatIsSaidWhileYouWriteIsNotARequest() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        display.IsTyping = true;
        Say("rola para baixo", conversation);
        Assert.True(await IsQuiet());
        display.IsTyping = false;
        conversation.Wrote("rola para cima");
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([Up], hands.Performed);
    });

    [Fact] public Task StopWorksEvenWhileYouWrite() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands, SlowBrain());
        Say("me mostra a página", conversation);
        await WaitUntil(() => hands.Performed.Length > 0);
        display.IsTyping = true;
        Say("para", conversation);
        await WaitUntil(() => display.Last == "Parei.");
        Assert.Equal("Parei.", display.Last);
        Assert.Equal([Down], hands.Performed);
    });

    /// <summary>Esc no meio da frase: o app que ela já tinha aberto não entra na história da próxima.</summary>
    [Fact] public Task InterruptingForgetsWhatWasAnticipated() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail, Notes]);
        FakeBrain brain = new([[Ignore]]);
        var conversation = NewConversation(hands, brain);
        conversation.VoiceBegan();
        conversation.Preview(new("abre as Notas e escreve"));
        await WaitUntil(() => hands.Performed.Length > 0);
        conversation.Interrupt();
        Say("me ajuda com isso", conversation);
        await WaitUntil(() => brain.Requests.Length > 0);
        Assert.Empty(Assert.Single(brain.Requests).History);
    });

    [Fact] public Task StoppingAlsoDropsTheRequestsInLine() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands, SlowBrain());
        Say("me mostra a página", conversation);
        Say("clica em Salvar", conversation);
        await WaitUntil(() => hands.Performed.Length > 0);
        Say("para", conversation);
        await WaitUntil(() => display.Last == "Parei.");
        Assert.True(await IsQuiet());
        Assert.Equal([Down], hands.Performed);
    });

    [Fact] public Task WhatIsSaidRightAfterStoppingIsANewRequest() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands, SlowBrain());
        Say("me mostra a página", conversation);
        await WaitUntil(() => hands.Performed.Length > 0);
        Say("para", conversation);
        Say("clica em Salvar", conversation);
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal([Down, new HandAction.Press(1)], hands.Performed);
    });

    [Fact] public Task AnInterruptedRequestAsksNothing() => OneThread.Run(async () =>
    {
        Assert.False(await NewConversation(new([Mail]), answerLimit: Milliseconds(40)).Confirm("Posso?", new CancellationToken(canceled: true)));
        Assert.Empty(display.Questions);
    });

    /// <summary>Uma resposta sobre o que está na tela pode ter duas frases, e em quatro segundos não dá para ler.</summary>
    [Theory]
    [InlineData("Pronto.", 4)]
    [InlineData("São três: o azul em cima, o verde no meio e o vermelho embaixo. O azul é o maior.", 5.67)]
    public Task ALongAnswerStaysLongEnoughToBeRead(string answer, double seconds) => OneThread.Run(async () =>
    {
        var conversation = NewConversation(new([Mail]), new([[Done(answer)]]));
        Say("quantos círculos tem ali", conversation);
        await WaitUntil(() => display.Last == answer);
        Assert.Equal(Seconds(seconds), display.Staying);
    });

    /// <summary>Quem está na frente da tela sempre vê quando ela foi fotografada.</summary>
    [Fact] public Task ShowsASignWhenAPhotoIsTaken() => OneThread.Run(async () =>
    {
        ICompanion conversation = NewConversation(new([Mail]));
        await conversation.Saw();
        Assert.Equal(1, display.Flashes);
    });

    /// <summary>Esc não é um "não": a pessoa largou o pedido inteiro.</summary>
    [Fact] public Task EscOnAQuestionStopsTheRequest() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        Say("clica em Enviar", conversation);
        await WaitUntil(() => display.IsAsking);
        conversation.Interrupt();
        await WaitUntil(() => display.Last == "Parei.");
        Assert.Equal("Parei.", display.Last);
        Assert.Empty(hands.Performed);
    });

    [Fact] public Task TheAnswerToAnOpenQuestionGoesWithItsRequest() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Ask("Qual Ana?")], [Ask("Qual Ana?")], [Done("Ok.")]]);
        var conversation = NewConversation(new([Mail]), brain);
        Say("abre a conversa com a Ana", conversation);
        await WaitUntil(() => display.Last == "Qual Ana?");
        Say("a Lima", conversation);
        await WaitUntil(() => brain.Requests.Length >= 3);
        Assert.Equal("a Lima", brain.Requests[^1].Utterance);
        Assert.Equal(new PendingQuestion("abre a conversa com a Ana", "Qual Ana?"), brain.Requests[^1].Pending);
    });

    /// <summary>Com a caixa de escrever aberta, a pergunta não aparece: o que você escreve ali não é resposta a ela.</summary>
    [Fact] public Task AQuestionYouNeverSawIsNotAnswered() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Ask("Qual Ana?")], [Ask("Qual Ana?")], [Done("Ok.")]]);
        var conversation = NewConversation(new([Mail]), brain);
        Say("abre a conversa com a Ana", conversation);
        display.IsTyping = true;
        await WaitUntil(() => brain.Requests.Length == 2);
        await Task.Delay(60);
        display.IsTyping = false;
        conversation.Wrote("me mostra o relatório");
        await WaitUntil(() => brain.Requests.Length >= 3);
        Assert.Equal("me mostra o relatório", brain.Requests[^1].Utterance);
        Assert.Null(brain.Requests[^1].Pending);
    });

    [Fact] public Task SpeakingDuringARequestJoinsItInsteadOfWaitingInLine() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var brain = SlowBrain([Done("Ok.")]);
        var conversation = NewConversation(hands, brain);
        Say("me mostra a página", conversation);
        await WaitUntil(() => hands.Performed.Length > 0);
        Say("na verdade só o começo", conversation);
        await WaitUntil(() => display.Last == "Ok.");
        Assert.Equal(["me mostra a página", "me mostra a página"], brain.Requests.Select(request => request.Utterance));
        Assert.Equal(["na verdade só o começo"], brain.Requests[^1].Later);
        Assert.Equal([Down], hands.Performed);
    });

    [Fact] public Task RemembersTheLastRequests() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Ignore], [Do(new Step.ClickRef(1)), Done("Gravei.")], [Done("Ok.")]]);
        var conversation = NewConversation(new([Mail]), brain);
        foreach (var (said, ending) in new[] { ("então, amanhã eu passo aí", "Não era comigo."), ("rola para baixo", "Feito."), ("grava isso aí", "Gravei."), ("faz de novo", "Ok.") })
        {
            Say(said, conversation);
            await WaitUntil(() => display.Last == ending);
        }
        Assert.Equal(["“rola para baixo” → feito", "“grava isso aí” → Gravei."], brain.Requests[^1].Recent);
    });

    private static Heard Called(string text) => new("Rasante, " + text);

    [Fact] public Task WithTheNameRequiredTalkInTheRoomNeverReachesTheModel() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        FakeBrain brain = new([[Done()]]);
        var conversation = NewConversation(hands, brain);
        conversation.NeedsName = () => true;
        Heard talk = new("então amanhã a gente vê isso com o João");
        conversation.VoiceBegan();
        conversation.Preview(talk);
        conversation.MayHaveEnded(talk);
        conversation.Ended(talk);
        Say("rola para baixo", conversation);
        Assert.True(await IsQuiet());
        Assert.Empty(display.Shown);
        Assert.Empty(brain.Requests);
        Assert.Empty(hands.Performed);
    });

    /// <summary>Dito o nome uma vez, a conversa segue sem repetir.</summary>
    [Fact] public Task TheNameCallsAndTheNextRequestNeedsNoName() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.NeedsName = () => true;
        Say(Called("rola para baixo"), conversation);
        await WaitUntil(() => display.Shown.Contains("Feito."));
        Say("rola para cima", conversation);
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal([Down, Up], hands.Performed);
    });

    [Fact] public Task OnlyTheNameOpensTheConversation() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.NeedsName = () => true;
        conversation.Called();
        Assert.Equal(["Pode falar."], display.Shown);
        Say("rola para baixo", conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        Assert.Equal([Down], hands.Performed);
    });

    /// <summary>O que era conversa não mantém a porta aberta.</summary>
    [Fact] public Task TalkRightAfterARequestClosesTheConversation() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands, new([[Ignore]]), attention: Milliseconds(150));
        conversation.NeedsName = () => true;
        Say(Called("então o João falou aquilo"), conversation);
        await WaitUntil(() => display.Shown.Contains("Não era comigo."));
        Say("rola para baixo", conversation);
        Assert.True(await IsQuiet());
        Assert.Empty(hands.Performed);
    });

    // Enquanto você fala

    [Fact] public Task WhatIsBeingDoneShowsUnderWhatIsBeingSaid() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.VoiceBegan();
        conversation.Preview(new("rola para baixo"));
        conversation.Preview(new("rola para baixo e clica"));
        await WaitUntil(() => hands.Performed.Length > 0);
        conversation.Preview(new("rola para baixo e clica em"));
        Assert.Equal(["rola para baixo", "rola para baixo e clica", "rola para baixo e clica\nRolar para baixo…", "rola para baixo e clica em\nRolar para baixo…"], display.Shown);
        conversation.Ended(new("rola para baixo e clica em salvar"));
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal([Down, new HandAction.Press(1)], hands.Performed);
    });

    /// <summary>Mãos que respondem na hora, sem passar por outra thread.</summary>
    private sealed class QuickHands : IHands
    {
        public Task<string> FrontmostAppId() => Task.FromResult(Mail.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Mail);
        public Task Perform(HandAction action, CancellationToken cancel = default) => Task.CompletedTask;
    }

    /// <summary>A legenda do que está sendo feito só aparece se a largada já estiver guardada quando ela começar.</summary>
    [Fact] public Task ShowsWhatIsBeingDoneEvenWhenItIsInstantAndOnlyInThatSentence() => OneThread.Run(async () =>
    {
        Conversation conversation = new(new([]), new QuickHands(), new FakeBrain([[Done()]]), display, TimeSpan.Zero);
        conversation.Preview(new("rola para baixo e clica"));
        await WaitUntil(() => display.Shown.Length == 2);
        Assert.Equal("rola para baixo e clica\nRolar para baixo…", display.Last);
        conversation.Ended(new("rola para baixo e clica em salvar"));
        await WaitUntil(() => display.Last == "Feito.");
        conversation.Preview(new("agora me mostra"));
        Assert.Equal("agora me mostra", display.Last);
    });

    [Fact] public Task EscStopsWhatWasStartedInTheMiddleOfTheSentence() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        TaskCompletionSource mayGoOn = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var conversation = NewConversation(hands, new([[Do(ScrollDown), Do(ScrollDown), Done()]], stop => Task.WhenAny(mayGoOn.Task, Task.Delay(Timeout.Infinite, stop))));
        conversation.VoiceBegan();
        conversation.Preview(new("vai até o fim da página e clica"));
        await WaitUntil(() => hands.Performed.Length > 0);
        conversation.Interrupt();
        mayGoOn.SetResult();
        await Task.Delay(150);
        Assert.Equal([Down], hands.Performed);
    });

    [Fact] public Task TheHandsRestAfterDoingAPieceOfTheSentence() => OneThread.Run(async () =>
    {
        var conversation = NewConversation(new([Mail]));
        var rests = 0;
        conversation.OnRest = () => rests++;
        conversation.Preview(new("rola para baixo e clica"));
        await WaitUntil(() => rests > 0);
        Assert.Equal(1, rests);
    });

    [Fact] public Task TypesAtThePauseWithoutWaitingForTheEnd() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.VoiceBegan();
        conversation.Preview(new("digita bom dia"));
        conversation.MayHaveEnded(new("Digita bom dia."));
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([new HandAction.Type("bom dia")], hands.Performed);
        conversation.Ended(new("Digita bom dia tudo bem"));
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal([new HandAction.Type("bom dia"), new HandAction.Type(" tudo bem")], hands.Performed);
    });

    [Fact] public Task AnOrderFromTheRoomIsNotStartedEarly() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var conversation = NewConversation(hands);
        conversation.NeedsName = () => true;
        conversation.Preview(new("rola para baixo e clica"));
        Assert.True(await IsQuiet());
        Assert.Empty(hands.Performed);
    });

    /// <summary>O que está escrito na tela diz se o comando dá para fazer direto ou se já convém chamar o modelo na pausa.</summary>
    [Fact] public Task TheLabelsOnTheScreenDecideWhatIsAskedEarly() => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Done()]]);
        var conversation = NewConversation(new([Mail]), brain);
        conversation.Labels = () => ["Salvar"];
        conversation.MayHaveEnded(new("clica em salvar"));
        Assert.True(await IsQuiet());
        Assert.Empty(brain.Requests);
        conversation.MayHaveEnded(new("clica no círculo azul"));
        await WaitUntil(() => brain.Requests.Length == 1);
        Assert.Equal("Clica no círculo azul", Assert.Single(brain.Requests).Utterance);
    });

    // O pedido adiantado: no Swift, soltá-lo já o desfaz. Aqui a conversa precisa lembrar de fazer isso em cada caminho.

    private static async Task<FakeBrain> Anticipated(Func<FakeBrain, Conversation> start, Action<Conversation> then)
    {
        FakeBrain brain = new([[Do(ScrollDown), Done("Ok.")]]);
        var conversation = start(brain);
        conversation.MayHaveEnded(new("me mostra a página"));
        await WaitUntil(() => brain.Requests.Length == 1);
        Assert.False(brain.Stops[0].IsCancellationRequested);
        then(conversation);
        return brain;
    }

    [Fact] public Task TheSameSentenceUsesTheRequestMadeEarly() => OneThread.Run(async () =>
    {
        FakeHands hands = new([Mail]);
        var brain = await Anticipated(brain => NewConversation(hands, brain), conversation => conversation.Ended(new("Me mostra a página.")));
        await WaitUntil(() => display.Last == "Ok.");
        Assert.Equal([Down], hands.Performed);
        Assert.Single(brain.Requests);
    });

    public static readonly TheoryData<string> WaysToDrop = ["forget", "interrupt", "went on", "yes", "stop", "typing", "asked again", "another order"];

    [Theory, MemberData(nameof(WaysToDrop))]
    public Task ARequestMadeEarlyDiesWhenItIsDropped(string way) => OneThread.Run(async () =>
    {
        var brain = await Anticipated(brain => NewConversation(new([Mail]), brain), conversation =>
        {
            switch (way)
            {
                case "forget": conversation.Forget(); break;
                case "interrupt": conversation.Interrupt(); break;
                case "went on": conversation.Ended(new("me mostra a página de ontem")); break;
                case "yes": conversation.Ended(new("sim")); break;
                case "stop": conversation.Ended(new("para")); break;
                case "typing":
                    display.IsTyping = true;
                    conversation.Ended(new("me mostra a página"));
                    break;
                case "another order": conversation.Preview(new("rola para baixo e clica")); break;
                case "asked again": conversation.MayHaveEnded(new("me mostra a página de ontem")); break;
            }
        });
        await WaitUntil(() => brain.Stops[0].IsCancellationRequested);
        Assert.True(brain.Stops[0].IsCancellationRequested);
    });

    /// <summary>Quem interrompe com pedidos na fila também desfaz o que um deles tinha adiantado.</summary>
    [Fact] public Task InterruptingAlsoDropsWhatARequestInLineHadAskedEarly() => OneThread.Run(async () =>
    {
        var brain = await Anticipated(brain => NewConversation(new([Mail]), brain), conversation =>
        {
            conversation.Ended(new("me mostra a página"));
            conversation.Interrupt();
        });
        Assert.True(brain.Stops[0].IsCancellationRequested);
        Assert.True(await IsQuiet());
    });

    private static readonly Snapshot Form = new("loja", "Loja", elements: [new(1, "field", "Recado"), new(2, "button", "Consulta"), new(3, "button", "Salvar"), new(4, "field", "Nome")]);

    [Theory]
    [InlineData("No recado escreve cliente vai ligar", "e marca a consulta")]
    [InlineData("No recado escreve entra no site", "e clica na consulta")]
    [InlineData("No recado escreve entra no site", "e clica na consulta e volta")]
    [InlineData("No recado coloca pediu desconto", "e me avisa")]
    [InlineData("clica em Salvar e no recado coloca oi", "e volta")]
    public Task ATextThatGoesOnAfterTheSilenceIsTheSameText(string said, string rest) => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain);
        Say(said, conversation);
        await WaitUntil(() => display.Shown.Length > 0 && !conversation.IsWorking);
        var done = hands.Performed.Length;
        conversation.VoiceBegan();
        conversation.Preview(new(rest));
        conversation.MayHaveEnded(new(rest));
        conversation.Ended(new(rest));
        await WaitUntil(() => brain.Requests.Length > 0 && !conversation.IsWorking);
        Assert.Equal(done, hands.Performed.Length);
        var whole = said.Replace("clica em Salvar e ", "") + " " + rest;
        Assert.Equal(whole, brain.Requests[^1].Utterance);
        Assert.All(brain.Requests.Where(request => request.Utterance == whole), request => Assert.Empty(request.Recent));
    });

    [Theory]
    [InlineData("coloca no recado pediu desconto", "coloca no recado pediu desconto e manda amanhã")]
    [InlineData("acrescenta no recado pediu desconto", "e manda amanhã")]
    [InlineData("deixa o recado em negrito", "e manda amanhã")]
    public Task OnlyATextThatReplacesTheFieldIsSentAgain(string said, string last) => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain);
        Say(said, conversation);
        await WaitUntil(() => display.Shown.Length > 0 && !conversation.IsWorking);
        Say("e manda amanhã", conversation);
        await WaitUntil(() => brain.Requests is [.., var request] && request.Utterance != said && !conversation.IsWorking);
        Assert.Equal(last, brain.Requests[^1].Utterance);
    });

    public static readonly TheoryData<Heard> MoreText = new(TwoReadings("volta amanhã", 0.9, "e volta amanhã", 0.9), TwoReadings("e marca a consulta", 0.9, "e clica na consulta", 0.9));

    [Theory, MemberData(nameof(MoreText))]
    public Task OneReadingThatGoesOnIsEnough(Heard rest) => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain);
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        Say(rest, conversation);
        await WaitUntil(() => brain.Requests.Length > 0 && !conversation.IsWorking);
        Assert.StartsWith("No recado escreve cliente vai ligar", brain.Requests[0].Utterance);
        Assert.Single(hands.Performed);
    });

    [Fact] public Task AnOrderInTheOnlyReadingIsAnotherRequestToo() => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain);
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        Say(TwoReadings("", 0, "e clica em Salvar", 0.9), conversation);
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal(new HandAction.Press(3), hands.Performed[^1]);
        Assert.Empty(brain.Requests);
    });

    [Fact] public Task TheRestOfTheTextIsWrittenWithIt() => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain);
        Say("No recado coloca pediu desconto", conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        Say("Depois me avisa.", conversation);
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal([new HandAction.Fill(1, "pediu desconto"), new HandAction.Fill(1, "pediu desconto depois me avisa")], hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Theory]
    [InlineData("No recado escreve cliente vai ligar", "e clica em Salvar")]
    [InlineData("No nome coloca Ana", "e clica em Salvar")]
    [InlineData("No recado escreve cliente vai ligar", "clica em Salvar")]
    public Task AnOrderAfterTheSilenceIsAnotherRequest(string said, string rest) => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain);
        Say(said, conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        var first = hands.Performed;
        Say(rest, conversation);
        await WaitUntil(() => hands.Performed.Contains(new HandAction.Press(3)));
        Assert.Equal([.. first, new HandAction.Press(3)], hands.Performed);
        Assert.Empty(brain.Requests);
    });

    [Theory]
    [InlineData("Aí, para")]
    [InlineData("E para")]
    public Task AStopAfterATextIsStillAStop(string said) => OneThread.Run(async () =>
    {
        var (hands, brain) = (new SlowHands(Form, Seconds(60)), new FakeBrain([[Done("Ok.")]]));
        Conversation conversation = new(new(["Notas"]), hands, brain, display, TimeSpan.Zero, breath: Seconds(60));
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        Say(said, conversation);
        await WaitUntil(() => !conversation.IsWorking);
        Assert.Empty(brain.Requests);
        Assert.Equal("Parei.", display.Last);
    });

    [Theory]
    [InlineData("E para", "E para")]
    [InlineData("Aí, para", "Aí, para")]
    [InlineData("Então espera", "Então espera")]
    [InlineData("E rotina da manhã", "Rotina da manhã")]
    [InlineData("E não", "Não")]
    [InlineData("Aí, cancela", "Aí, cancela")]
    [InlineData("Aí, chega", "Aí, chega")]
    [InlineData("Aí já chega", "Aí já chega")]
    [InlineData("Aí parar", "Aí parar")]
    [InlineData("Aí para tudo", "Aí para tudo")]
    [InlineData("Aí para com isso", "Aí para com isso")]
    public Task WhatIsForTheAppIsNotMoreText(string sentence, string dictation) => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain, breath: Seconds(60));
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        Say(TwoReadings(sentence, 0.9, dictation, 0.8), conversation);
        await IsQuiet();
        await WaitUntil(() => !conversation.IsWorking);
        Assert.Single(hands.Performed);
        Assert.DoesNotContain(brain.Requests, request => request.Utterance.Contains("recado"));
    });

    [Theory]
    [InlineData("me mostra a agenda")]
    [InlineData("É isso aí")]
    public Task WithoutTheLinkItIsAnotherRequestToo(string said) => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain, breath: Seconds(60));
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        Say(said, conversation);
        await WaitUntil(() => brain.Requests.Length > 0);
        Assert.Equal(said, brain.Requests[0].Utterance);
    });

    [Fact] public Task BothReadingsHaveToBeStillInTheText() => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain, breath: Seconds(60));
        Say(TwoReadings("No recado coloca pediu desconto", 0.9, "No recado, coloca pediu desconto e clica em Salvar", 0.9), conversation);
        await WaitUntil(() => brain.Requests.Length > 0 && !conversation.IsWorking);
        Say("e volta amanhã", conversation);
        await WaitUntil(() => brain.Requests[^1].Utterance == "e volta amanhã");
        Assert.Equal("e volta amanhã", brain.Requests[^1].Utterance);
    });

    [Fact] public Task WhatIsSaidWhileTheTextIsBeingWrittenIsAnotherRequest() => OneThread.Run(async () =>
    {
        var (hands, brain) = (new SlowHands(Form, isHeld: true), new FakeBrain([[Done("Ok.")]]));
        Conversation conversation = new(new(["Notas"]), hands, brain, display, TimeSpan.Zero, breath: Seconds(60));
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        Say("e volta amanhã", conversation);
        hands.LetGo();
        await WaitUntil(() => brain.Requests.Length > 0 && !conversation.IsWorking);
        Assert.Equal("e volta amanhã", brain.Requests[0].Utterance);
        Assert.Single(hands.Performed);
    });

    [Fact] public Task MuchLaterItIsAnotherRequest() => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain, breath: Milliseconds(5));
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        await Task.Delay(20);
        Say("e volta amanhã", conversation);
        await WaitUntil(() => brain.Requests.Length > 0);
        Assert.Equal("e volta amanhã", brain.Requests[0].Utterance);
    });

    [Fact] public Task AfterAnInterruptionItIsAnotherRequest() => OneThread.Run(async () =>
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var conversation = NewConversation(hands, brain);
        Say("No recado escreve cliente vai ligar", conversation);
        await WaitUntil(() => hands.Performed.Length == 1 && !conversation.IsWorking);
        conversation.Interrupt();
        Say("e volta amanhã", conversation);
        await WaitUntil(() => brain.Requests.Length > 0);
        Assert.Equal("e volta amanhã", brain.Requests[0].Utterance);
    });

    [Fact] public Task SaysThatYouCanAnswerByVoiceOnlyWhileListening() => OneThread.Run(async () =>
    {
        var conversation = NewConversation(new([Mail]), answerLimit: Milliseconds(20));
        await conversation.Confirm("Posso?");
        conversation.IsListening = true;
        await conversation.Confirm("Posso?");
        Assert.Equal(["Posso?", "Posso? Diga “sim, pode” ou “não”."], display.Questions);
    });
}
