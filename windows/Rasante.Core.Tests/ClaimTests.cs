namespace Rasante.Core.Tests;

public class ClaimTests
{
    private sealed class Card(string row = "Davi Rocha", string title = "text") : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private bool isOpen;

        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }

        private Snapshot Screen
        {
            get
            {
                lock (guard)
                {
                    ScreenElement[] page = isOpen
                        ? [new(11, title, "Davi Rocha"), new(12, "radio", "Urgente", "0"), new(13, "button", "Salvar cliente"), new(14, "text", "Telefone"), new(15, "button", "Apagar", IsEnabled: false), new(16, "button", "×")]
                        : [new(2, "button", "Bruno Reis"), new(3, "button", row)];
                    return new("local.loja", "Loja", elements: [new(1, "button", "Clientes"), .. page]);
                }
            }
        }

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Screen);
        public Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult<Snapshot?>(Screen);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
            {
                performed.Add(action);
                isOpen |= action == new HandAction.Press(3);
            }
            return Task.CompletedTask;
        }
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(true);
    }

    private static readonly string[] Before = ["“Marca o Bruno Reis como urgente” → Marquei o Bruno Reis como urgente."];
    private static readonly PlanLine[] Rest = [Do(new Step.ClickRef(12)), Do(new Step.ClickRef(13)), Done("Marquei.")];
    private static readonly HandAction[] Whole = [new HandAction.Press(3), new HandAction.Press(12), new HandAction.Press(13)];

    private static Task<Outcome> Run(string said, IHands hands, IBrain brain, IReadOnlyList<string>? recent = null) =>
        new Engine(new([]), hands, brain, new Silent(), Milliseconds(20)).Run(new(said), recent: recent);

    [Fact] public async Task AnOfferIsNotTheEndOfAChange()
    {
        const string offer = "Sim, o Davi está na lista. Abro a ficha dele?";
        Card hands = new();
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Look], [Done(offer)], [Do(new Step.ClickRef(3)), Look], Rest, [Done("Marquei.")]]);
        Assert.Equal(new Outcome.Done("Marquei."), await Run("vê se o Davi está na lista e deixa ele como urgente para mim", hands, brain));
        Assert.Contains(offer, brain.Requests.Select(request => request.Claim));
        Assert.Contains(new HandAction.Press(13), hands.Performed);
    }

    [Fact] public async Task AnOfferIsCheckedOnlyOnce()
    {
        const string offer = "Abro a ficha dele?";
        FakeBrain brain = new([[Done(offer)], [Done(offer)], [Done(offer)], [Done(offer)]]);
        Assert.Equal(new Outcome.Done(offer), await Run("deixa o Davi como urgente para mim", new Card(), brain));
        Assert.Equal(offer, Assert.Single(brain.Requests, request => request.Claim is not null).Claim);
    }

    [Theory]
    [InlineData("o Davi está na lista?", "Está. Quer que eu abra a ficha dele?")]
    [InlineData("me diz se o Davi está na lista", "Está sim. Abro?")]
    public async Task AnOfferAfterAnAnswerIsNotCheckedAgain(string said, string answer)
    {
        FakeBrain brain = new([[Done(answer)]]);
        Assert.Equal(new Outcome.Done(answer), await Run(said, new Card(), brain));
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task AnOfferAfterTheChangeWasSavedIsNotCheckedAgain()
    {
        const string offer = "Marquei o Davi. Quer que eu marque mais alguém?";
        FakeBrain brain = new([[Do(new Step.ClickRef(3)), Look], [Do(new Step.ClickRef(12)), Do(new Step.ClickRef(13)), Look], [Done(offer)]]);
        Assert.Equal(new Outcome.Done(offer), await Run("deixa o Davi como urgente para mim", new Card(), brain));
        Assert.Equal(3, brain.Requests.Length);
    }

    [Fact] public async Task AClaimAboutAButtonJustRevealedIsChecked()
    {
        Card hands = new();
        FakeBrain brain = new([[Do(new Step.ClickRef(3)), Done("Marquei o Davi Rocha como urgente.")], Rest, [Done("Marquei.")]]);
        Assert.Equal(new Outcome.Done("Marquei."), await Run("deixa o Davi como urgente para mim", hands, brain));
        Assert.Equal(Whole, hands.Performed);
        Assert.Equal("Marquei o Davi Rocha como urgente.", brain.Requests[1].Claim);
    }

    [Theory]
    [InlineData("Abri a ficha do Davi Rocha.")]
    [InlineData("Abri a ficha, com o telefone do Davi.")]
    [InlineData("Abri a ficha do Davi. O apagar está desligado.")]
    [InlineData("Abri em Clientes a ficha do Davi.")]
    [InlineData("Abri a ficha do Davi. Falta salvar.")]
    public async Task OpeningSomethingIsNotCheckedAgain(string summary)
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(3)), Done(summary)]]);
        Assert.Equal(new Outcome.Done(summary), await Run("mostra a ficha do Davi para mim", new Card(), brain));
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task TheTitleOfWhatWasOpenedIsNotNews()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(3)), Done("Abri a conversa com o Davi Rocha.")]]);
        Assert.Equal(new Outcome.Done("Abri a conversa com o Davi Rocha."), await Run("mostra a conversa do Davi para mim", new Card("Davi Rocha: oi, tudo bem?", "button"), brain));
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task WhatTheRowOnlyMentionedIsStillNews()
    {
        Card hands = new("Davi Rocha: é urgente");
        FakeBrain brain = new([[Do(new Step.ClickRef(3)), Done("Marquei o Davi Rocha como urgente.")], Rest, [Done("Marquei.")]]);
        Assert.Equal(new Outcome.Done("Marquei."), await Run("deixa o Davi como urgente para mim", hands, brain));
        Assert.Equal(Whole, hands.Performed);
    }

    [Theory]
    [InlineData("Agora faz a mesma coisa com o Davi")]
    [InlineData("Não, eu quis dizer o Davi")]
    [InlineData("O Davi também")]
    public async Task WhatLeansOnTheLastRequestIsNotDoneByWordsAlone(string said)
    {
        Card hands = new();
        FakeBrain brain = new([[Done("Certo, marquei o Davi.")], [Do(new Step.ClickRef(3)), Look], Rest, [Done("Marquei.")]]);
        Assert.Equal(new Outcome.Done("Marquei."), await Run(said, hands, brain, Before));
        Assert.Equal(Whole, hands.Performed);
        Assert.Equal(1, brain.Requests[1].Failures);
    }

    [Fact] public async Task WhatLeansOnTheLastRequestIsCheckedAfterOneClick()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(3)), Done("Pronto.")], [Done("Pronto.")]]);
        await Run("Agora faz a mesma coisa com o Davi", new Card(), brain, Before);
        Assert.Equal(2, brain.Requests.Length);
    }

    [Fact] public async Task AQuestionIsAnsweredAtOnce()
    {
        FakeBrain brain = new([[Done("O Davi não deve nada.")]]);
        Assert.Equal(new Outcome.Done("O Davi não deve nada."), await Run("quanto o Davi deve?", new Card(), brain, Before));
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task ANoThatIsAnAnswerToNothingEndsWithTheStrongModel()
    {
        FakeBrain brain = new([[Done("Tudo bem.")], [Done("Tudo bem.")]]);
        Assert.Equal(new Outcome.Done("Tudo bem."), await Run("Não, deixa pra lá", new Card(), brain, Before));
        Assert.Equal(2, brain.Requests.Length);
    }
}
