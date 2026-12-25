namespace Rasante.Core.Tests;

public class LostCommaTests
{
    private static readonly Snapshot Screen = new("local.loja", "Loja", elements:
    [
        .. new[] { "Mensagens", "Relatório", "Ana Lima", "Bruno Reis", "Elisa Prado", "Nota fiscal", "OK" }.Select((label, index) => new ScreenElement(index + 1, "button", label)), new(9, "text", "Recife"),
    ]);

    private static BrainRequest Asked(string said) => new(said, Screen, [], otherReading: said, later: [said]);

    [Theory]
    [InlineData("Esse primeiro não marca o segundo e o terceiro como lidos.", "Esse primeiro não, marca o segundo e o terceiro como lidos.")]
    [InlineData("Esse não abre o segundo", "Esse não, abre o segundo")]
    [InlineData("Espera, o último não pega o penúltimo", "Espera, o último não, pega o penúltimo")]
    [InlineData("O de cima não clica no de baixo", "O de cima não, clica no de baixo")]
    [InlineData("o da direita nao seleciona o da esquerda", "o da direita nao, seleciona o da esquerda")]
    [InlineData("Essa não abre a outra", "Essa não, abre a outra")]
    [InlineData("Esse aqui não usa aquele", "Esse aqui não, usa aquele")]
    [InlineData("A Ana não marca a Elisa como urgente", "A Ana não, marca a Elisa como urgente")]
    [InlineData("Mensagens não abre o relatório", "Mensagens não, abre o relatório")]
    [InlineData("Ana Lima não. Abre o Bruno", "Ana Lima não. Abre o Bruno")]
    [InlineData("Abre a Ana. Esse não marca o segundo", "Abre a Ana. Esse não, marca o segundo")]
    [InlineData("mas esse não abre o segundo", "mas esse não, abre o segundo")]
    [InlineData("agora o Bruno não abre a Ana", "agora o Bruno não, abre a Ana")]
    public void TheCommaComesBack(string said, string meant)
    {
        var request = Asked(said);
        Assert.Equal(meant, request.Utterance);
        Assert.Equal(meant, request.OtherReading);
        Assert.Equal([meant], request.Later);
    }

    [Theory]
    [InlineData("Esse não marca como urgente")]
    [InlineData("Esse não salva")]
    [InlineData("Esse não, abre o segundo")]
    [InlineData("Ela não marca a consulta há meses")]
    [InlineData("O João não abre a loja no domingo")]
    [InlineData("Esse menino não abre o segundo armário")]
    [InlineData("A Ana não envia a nota fiscal")]
    [InlineData("Esse não apaga o outro")]
    [InlineData("Não marca o segundo")]
    [InlineData("A Ana não marca a caixa")]
    [InlineData("A Ana não marca a Ana Lima")]
    [InlineData("O primeiro não")]
    [InlineData("O primeiro não marca")]
    [InlineData("A cidade não abre o relatório")]
    [InlineData("Escreve que esse não abre o segundo")]
    [InlineData("Recife não abre o relatório")]
    [InlineData("Espera, não marca o segundo")]
    [InlineData("agora não abre o último")]
    [InlineData("Esse segundo pedido não marca o terceiro")]
    [InlineData("Esse não marca o relatório")]
    [InlineData("Gente de baixo não marca o segundo")]
    [InlineData("Ok não abre o relatório")]
    [InlineData("A Ana não clica em OK")]
    [InlineData("A Ana Souza não marca a Elisa")]
    [InlineData("A Ana não procura a fiscal")]
    [InlineData("")]
    [InlineData("não")]
    public void WhatMayBeAWarningStaysAsItWasSaid(string said) => Assert.Equal(said, Asked(said).Utterance);

    [Theory]
    [InlineData("Esse não coloca na outra lista")]
    [InlineData("Esse não escreve no primeiro campo")]
    [InlineData("Esse não tira da outra lista")]
    [InlineData("Esse não abre em outra aba")]
    [InlineData("A Ana não coloca no relatório")]
    [InlineData("Na outra não coloca isso")]
    [InlineData("No primeiro não escreve isso")]
    [InlineData("Do segundo não copia o último")]
    public void ABanIsNotTurnedIntoAnOrder(string said) => Assert.Equal(said, Asked(said).Utterance);

    [Theory]
    [InlineData("O segundo não clica no terceiro", "O segundo não, clica no terceiro")]
    [InlineData("No segundo não clica no terceiro", "No segundo não, clica no terceiro")]
    [InlineData("Esse não vai no primeiro", "Esse não, vai no primeiro")]
    [InlineData("O Bruno não aperta na Ana", "O Bruno não, aperta na Ana")]
    public void AClickIsAlwaysSomewhere(string said, string meant) => Assert.Equal(meant, Asked(said).Utterance);

    [Fact] public void AnOrderAfterTheRefusalIsAChange() => Assert.True(Asked("Esse primeiro não marca o segundo como lido").AsksForAChange());
}
