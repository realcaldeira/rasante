namespace Rasante.Core.Tests;

/// <summary>Frases como um reconhecedor de fala de verdade as devolveu, não como foram ditas.</summary>
public class MisheardCommandTests
{
    private readonly ReflexParser parser = new(["Mail", "Finder", "Safari", "Mapas", "Notas", "Notion", "TV"]);

    [Fact] public void VocabularyIsLocalAndRequiresAnUnambiguousVisibleControl()
    {
        Snapshot screen = new("shop", "Shop", elements: [new(1, "button", "Continuar"), new(2, "button", "Excluir")]);
        LabelCorrection[] saved = [new("shop", "avançar", "Continuar")];
        Assert.Equal("Continuar", parser.CorrectedLabel(new("clica em avançar"), screen, saved));
        Assert.Equal("Continuar", parser.CorrectedLabel(new("clica em continua"), screen, []));
        Assert.Null(parser.CorrectedLabel(new("clica em avançar"), screen, []));
        Assert.Null(parser.CorrectedLabel(new("clica em exclui"), screen, []));
        Assert.Null(parser.CorrectedLabel(new("não clica em avançar"), screen, saved));
        Assert.Null(parser.CorrectedLabel(new("clica em avançar"), new("other", "", elements: screen.Elements), saved));
    }

    [Fact] public void VisualConfusionsRespectDictationAndActualLabels()
    {
        Heard truncated = new(new Reading("E em salvar o Vasco."), new Reading("Salvar"));
        Assert.Equal("Salvar", parser.RecoveredLabel(truncated, ["Salvar"]));
        Assert.Null(parser.RecoveredLabel(truncated, ["Salvar como"]));
        Assert.Null(parser.RecoveredLabel(truncated, ["Salvar", "Salvar"]));
        Heard pair = new(new Reading("Clica no circo azul"), new Reading("Clica no ciclo azul"));
        Assert.Equal(new Heard("Clica no círculo azul"), parser.VisualReading(pair, []));
        Assert.Equal(pair, parser.VisualReading(pair, ["Circo azul"]));
        Heard dictation = new("digita circo azul");
        Assert.Equal(dictation, parser.VisualReading(dictation, []));
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    [Theory]
    [InlineData("me explica em português")]
    [InlineData("me explica em detalhes")]
    [InlineData("Me explica no detalhe")]
    [InlineData("me explique em detalhes")]
    [InlineData("Por favor, me explica em detalhes")]
    [InlineData("agora me explica em detalhes")]
    public async Task AskingForAnExplanationIsNotAClick(string said)
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "link", "Português"), new(2, "button", "Ver detalhes"), new(3, "button", "Detalhe"), new(4, "button", "Detalhes")])]);
        Assert.Null(parser.Parse(said));
        Assert.Equal(new Outcome.Done("Explico."), await new Engine(parser, hands, new FakeBrain([[Done("Explico.")]]), new Silent(), TimeSpan.Zero).Run(new(said)));
        Assert.Empty(hands.Performed);
    }

    private static ScreenElement Item(string label, string role = "button", bool isEnabled = true, bool isSecure = false) => new(1, role, label, IsEnabled: isEnabled, IsSecure: isSecure);

    public static readonly TheoryData<string, ScreenElement[], string?> CloseNames = new()
    {
        { "clica em continua", [Item("Continuar")], "Continuar" }, { "clica em continua", [Item("Continuar", "link")], "Continuar" }, { "clica em continua", [Item("Continuar", "menu")], "Continuar" },
        { "clica em continua", [Item("Continuar", "text")], null }, { "clica em continua", [Item("Continuar", "field")], null }, { "clica em continua", [Item("Continuar", isEnabled: false)], null },
        { "clica em continua", [Item("Continuar", isSecure: true)], null }, { "clica em continua", [Item("Continuar"), Item("Continuas")], null }, { "clica em continua", [Item("Continuar"), Item("Continua")], null },
        { "clica em continua", [Item("Continuarei")], null }, { "clica em salva", [Item("Salvar")], null }, { "clica em salvas", [Item("Salvar")], "Salvar" }, { "clica no botão continua", [Item("Continuar")], "Continuar" },
        { "clica em conti nua", [Item("Continuar")], null }, { "clica em continua já", [Item("Continuar já")], "Continuar já" }, { "digita continua", [Item("Continuar")], null },
        { "clica em contimuer", [Item("Continuar")], null }, { $"clica em {new string('a', 35)}b", [Item(new('a', 36))], new('a', 36) }, { $"clica em {new string('a', 36)}b", [Item(new('a', 37))], null },
        { "clica em enviarr", [Item("Enviar")], null }, { "clica em excluirr", [Item("Excluir")], null },
    };

    [Theory, MemberData(nameof(CloseNames))]
    public void OnlyOneLetterOffAndOnlyOneSuchControl(string said, ScreenElement[] items, string? label) =>
        Assert.Equal(label, parser.CorrectedLabel(new(said), new("shop", "Shop", elements: items), []));

    [Fact] public void TheTwoReadingsMustLeadToTheSameControl()
    {
        Snapshot screen = new("shop", "Shop", elements: [Item("Continuar"), Item("Detalhes")]);
        Assert.Equal("Continuar", parser.CorrectedLabel(TwoReadings("clica em continua", 0.9, "clica em continuer", 0.9), screen, []));
        Assert.Null(parser.CorrectedLabel(TwoReadings("clica em continua", 0.9, "clica em detalhe", 0.9), screen, []));
        Assert.Null(parser.CorrectedLabel(TwoReadings("clica em continua", 0.9, "clica em distante", 0.9), screen, []));
        Assert.Null(parser.CorrectedLabel(new Heard("clica em continua") with { Pending = new("Abre", "Qual?") }, screen, []));
        Assert.Null(parser.CorrectedLabel(new(""), screen, []));
    }

    [Fact] public void TwoCorrectionsForTheSameNameDecideNothing()
    {
        Snapshot screen = new("shop", "Shop", elements: [Item("Continuar"), Item("Detalhes")]);
        Assert.Null(parser.CorrectedLabel(new("clica em avançar"), screen, [new("shop", "avançar", "Continuar"), new("shop", "Avancar", "Detalhes")]));
        Assert.Equal("Detalhes", parser.CorrectedLabel(new("clica em avançar"), screen, [new("outro", "avançar", "Continuar"), new("shop", "Avancar", "detalhes")]));
    }

    [Fact] public void AControlThatNeedsAYesIsNeverRecovered()
    {
        Snapshot screen = new("shop", "Shop", elements: [Item("Enviar"), Item("Salvar")]);
        Assert.Null(parser.CorrectedLabel(new(new Reading("E em enviar agora"), new Reading("Enviar")), screen, []));
        Assert.Equal("Salvar", parser.CorrectedLabel(new(new Reading("E em salvar o Vasco"), new Reading("Salvar")), screen, []));
        Assert.Null(parser.CorrectedLabel(new(new Reading("E em salvar o Vasco"), new Reading("Salvar")), new("1password", "1Password", elements: screen.Elements), []));
        Assert.Null(parser.RecoveredLabel(new(new Reading("E em não salvar"), new Reading("Salvar")), ["Salvar"]));
        Assert.Null(parser.RecoveredLabel(new("Salvar"), ["Salvar"]));
    }

    [Theory]
    [InlineData("clica no ciclo verde", "Clica no círculo verde")]
    [InlineData("clica no círculo laranja", "Clica no círculo laranja")]
    [InlineData("clica no circo rosa", "clica no circo rosa")]
    [InlineData("clica no circo azul claro", "clica no circo azul claro")]
    [InlineData("clica no circuito azul", "clica no circuito azul")]
    [InlineData("não clica no circo azul", "não clica no circo azul")]
    public void OnlyACircleWithAColorIsRestored(string said, string meant) => Assert.Equal(new Heard(meant), parser.VisualReading(new(said), []));

    [Fact] public void DifferentColorsAreLeftToTheModel()
    {
        var pair = TwoReadings("clica no circo azul", 0.9, "clica no circo verde", 0.9);
        Assert.Equal(pair, parser.VisualReading(pair, []));
        var answer = new Heard("clica no circo azul") with { Pending = new("Clica no círculo", "Em qual?") };
        Assert.Equal(answer, parser.VisualReading(answer, []));
    }

    [Theory]
    [InlineData("Abre o Pinder.", "Finder")]
    [InlineData("Abre o Finner.", "Finder")]
    [InlineData("Abre um Fder.", "Finder")]
    [InlineData("Abre o Fider", "Finder")]
    [InlineData("Abre o e-mail.", "Mail")]
    [InlineData("Abre e-mail.", "Mail")]
    [InlineData("Abre um safári.", "Safari")]
    [InlineData("Abriu o safári.", "Safari")]
    [InlineData("Abriu um Finder.", "Finder")]
    [InlineData("Abriu o Fyder.", "Finder")]
    [InlineData("Abri um safári", "Safari")]
    public void OpensTheOnlyAppThatSoundsLikeIt(string heard, string app) => Assert.Equal(new Step.OpenApp(app), parser.Parse(heard));

    [Theory]
    [InlineData("Abre o banho.")]
    [InlineData("Abre o Messenger")]
    [InlineData("Abre o TB")]
    [InlineData("Abre o relatório")]
    public void LeavesADistantNameToTheModel(string heard) => Assert.Null(parser.Parse(heard));

    [Theory]
    [InlineData("abre o site")]
    [InlineData("abre a mesa")]
    public void AnOrdinaryWordIsNotAMisheardApp(string heard) => Assert.Null(new ReflexParser(["Siri", "Muse", "Finder"]).Parse(heard));

    [Fact] public void NeverChoosesBetweenTwoEquallyCloseApps() => Assert.Null(new ReflexParser(["Notas", "Notes"]).Parse("abre o Notis"));

    [Theory]
    [InlineData("Clica e enviar.")]
    [InlineData("Clica aí enviar.")]
    public void ReadsTheBlurredPrepositionOfAClick(string heard) => Assert.Equal(new Step.Click("enviar"), parser.Parse(heard));

    /// <summary>"Três, clica em" soa igual a "três explica em". Só com o lugar do clique logo depois: explicar também é um pedido.</summary>
    [Theory]
    [InlineData("Explica e salvar", "salvar")]
    [InlineData("Explica em Continuar.", "Continuar")]
    [InlineData("Explica aí salvar", "salvar")]
    [InlineData("explica no botão enviar", "enviar")]
    [InlineData("Explica esse gráfico", null)]
    [InlineData("Explica o que é isso", null)]
    [InlineData("Explica", null)]
    public void AClickAfterAnSSoundsLikeExplica(string heard, string? label) => Assert.Equal(label is null ? null : new Step.Click(label), parser.Parse(heard));

    [Theory]
    [InlineData("Rola para baixo.", ScrollDirection.Down)]
    [InlineData("rola pra baixo", ScrollDirection.Down)]
    [InlineData("Vola para baixo", ScrollDirection.Down)]
    [InlineData("role para cima", ScrollDirection.Up)]
    [InlineData("Olhe para baixo.", ScrollDirection.Down)]
    [InlineData("Olha pra cima", ScrollDirection.Up)]
    [InlineData("enrola para baixo", ScrollDirection.Down)]
    [InlineData("rola para a direita", ScrollDirection.Right)]
    [InlineData("rola para a esquerda", ScrollDirection.Left)]
    public void ScrollsInTheSpokenDirection(string heard, ScrollDirection direction) => Assert.Equal(new Step.Scroll(direction), parser.Parse(heard));
}
