using static Rasante.Core.Folding;

namespace Rasante.Core.Tests;

public class FoldingTests
{
    [Theory]
    [InlineData("  Configurações\tdo\u00a0Sistema ", "configuracoes do sistema")]
    [InlineData("ÀÉÎÕÜ Ç Ñ", "aeiou c n")]
    [InlineData("ﬁm do ﬂuxo, Straße", "fim do fluxo, strasse")]
    [InlineData("tecla 1\ufe0f\u20e3", "tecla 1")]
    public void FoldsWhatScreenAndSpeechMayWriteDifferently(string text, string expected) => Assert.Equal(expected, Fold(text));

    /// <summary>O Windows às vezes corta um nome comprido no meio de um emoji.</summary>
    [Fact] public void AnEmojiCutInHalfDoesNotLoseTheRest() => Assert.Equal(["cortado", "no", "meio"], Words("Cortado \ud83d no meio"));

    [Fact] public void WordsHaveNoPunctuation() => Assert.Equal(["don", "t", "save", "3", "itens"], Words("Don’t save: 3 itens…"));

    [Fact] public void HyphenAndYDoNotChangeTheSound() => Assert.Equal("emaili", Letters("E-mail y"));

    [Theory]
    [InlineData("rasante", "razante", 1)]
    [InlineData("rasante", "restante", 2)]
    [InlineData("", "abc", 3)]
    public void CountsTheLettersThatChange(string first, string second, int distance) => Assert.Equal(distance, EditDistance(first, second));
}
