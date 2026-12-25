namespace Rasante.Core.Tests;

public class TargetMatcherTests
{
    private static ScreenElement Button(int number, string label, bool enabled = true) => new(number, "button", label, IsEnabled: enabled);

    [Fact] public void ExactLabelBeatsLongerLabel()
    {
        var save = Button(2, "Salvar");
        Assert.Equal(new TargetMatch.Found(save), TargetMatcher.MatchTarget("salvar", [Button(1, "Salvar como…"), save]));
    }

    [Fact] public void IgnoresAccentsAndCase()
    {
        var settings = Button(1, "Configurações");
        Assert.Equal(new TargetMatch.Found(settings), TargetMatcher.MatchTarget("CONFIGURACOES", [settings]));
    }

    [Fact] public void FindsWholeWordsInsideLabel()
    {
        var invite = Button(1, "Enviar convite agora");
        Assert.Equal(new TargetMatch.Found(invite), TargetMatcher.MatchTarget("enviar convite", [invite]));
    }

    [Fact] public void NeverMatchesPartOfAWord() => Assert.Equal(new TargetMatch.Missing(), TargetMatcher.MatchTarget("Pedido 1", [Button(1, "Pedido 10")]));

    [Fact] public void ReportsEqualCandidatesInsteadOfGuessing()
    {
        ScreenElement first = Button(1, "Editar"), second = Button(2, "Editar");
        Assert.Equal([first, second], Assert.IsType<TargetMatch.Ambiguous>(TargetMatcher.MatchTarget("editar", [first, second])).Elements);
    }

    [Fact] public void PrefersTheEnabledCandidate()
    {
        var enabled = Button(2, "Salvar");
        Assert.Equal(new TargetMatch.Found(enabled), TargetMatcher.MatchTarget("salvar", [Button(1, "Salvar", enabled: false), enabled]));
    }

    [Fact] public void SaysWhenTheOnlyCandidateIsDisabled()
    {
        var disabled = Button(1, "Salvar", enabled: false);
        Assert.Equal(new TargetMatch.Disabled(disabled), TargetMatcher.MatchTarget("salvar", [disabled]));
    }

    [Fact] public void EmptyQueryMatchesNothing() => Assert.Equal(new TargetMatch.Missing(), TargetMatcher.MatchTarget("  ", [Button(1, "")]));
}
