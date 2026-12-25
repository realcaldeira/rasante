namespace Rasante.Core.Tests;

/// <summary>Os pares vêm de gravações: o que cada reconhecedor devolveu para a mesma fala, com a certeza que declarou.</summary>
public class HeardTests
{
    private readonly ReflexParser parser = new(["Safari", "Finder", "Notas"]);

    public static readonly TheoryData<Heard, Step> Caught = new()
    {
        { TwoReadings("Castela", 0.73, "Cancela", 0.98), new Step.Stop() },
        { TwoReadings("Mas.", 0.37, "Para", 0.97), new Step.Stop() },
        { TwoReadings("Abre o saforinho.", 0.71, "Abre o Safari", 0.70), new Step.OpenApp("Safari") },
        { TwoReadings("Abriu um safári.", 0.68, "Abre", 0.04), new Step.OpenApp("Safari") },
        { TwoReadings("Rola para abjur.", 0.75, "Rola pra baixo", 0.67), ScrollDown },
        { TwoReadings("Clica em salvar.", 0.95, "Clica em salvar", 0.77), new Step.Click("salvar") },
    };

    [Theory, MemberData(nameof(Caught))]
    public void EitherRecognizerCanCatchTheCommand(Heard said, Step command) => Assert.Equal([command], parser.Commands(said));

    [Fact] public void KeepsBothCommandsWhenTheReadingsDisagree() =>
        Assert.Equal([new Step.Click("celular"), new Step.Click("salvar")], parser.Commands(TwoReadings("Clica em celular.", 0.93, "Clica em salvar", 0.54)));

    /// <summary>Só um dos dois ouviu o "não". Obedecer ao outro faria o contrário do pedido.</summary>
    public static readonly TheoryData<Heard> LostNo =
        [TwoReadings("Salva.", 0.8, "Não salva", 0.6), TwoReadings("Clica em não salvar.", 0.7, "Clica em salvar", 0.8)];

    [Theory, MemberData(nameof(LostNo))]
    public void NeverObeysTheReadingThatLostTheNo(Heard said) => Assert.Empty(parser.Commands(said));

    [Fact] public void ANoInBothReadingsIsPartOfTheCommand() => Assert.Equal([new Step.Click("não salvar")], parser.Commands(new("clica em não salvar")));

    /// <summary>Parar, na dúvida, nunca faz mal.</summary>
    [Fact] public void StopsEvenWhenOneReadingHeardANo() => Assert.Equal([new Step.Stop()], parser.Commands(TwoReadings("Não para.", 0.5, "Para", 0.9)));

    /// <summary>O ditado às vezes perde o fim da frase. Obedecer ao pedaço faria metade do pedido.</summary>
    [Fact] public void NeverObeysHalfOfWhatWasSaid()
    {
        var said = TwoReadings("Abre as notas e escreve comprar leite.", 0.9, "Abre as notas", 0.33);
        Assert.Empty(parser.Commands(said));
        Assert.Equal("Abre as notas e escreve comprar leite.", said.Readings[0].Text);
    }

    [Fact] public void TrustsTheSentenceRecognizerOnlyWhenItIsSure()
    {
        var clear = TwoReadings("Escreve um e-mail para Ana dizendo que eu chego às nove.", 0.95, "Escreve um e-mail para Ana dizendo que chego às nove", 0.61);
        var blurred = TwoReadings("Muda o homem da pasta para a conta de dezembro.", 0.65, "Muda o nome da pasta para contas de dezembro", 0.61);
        Assert.Equal([0.95, 0.61], clear.Readings.Select(reading => reading.Confidence));
        Assert.Equal([0.61, 0.65], blurred.Readings.Select(reading => reading.Confidence));
    }

    [Fact] public void ReadingsThatAgreeAreOne()
    {
        Assert.Equal([new Reading("Rola para baixo.", 0.93)], TwoReadings("Rola para baixo.", 0.58, "rola para baixo", 0.93).Readings);
        Assert.Empty(TwoReadings("", 0, "", 0).Readings);
    }

    [Theory]
    [InlineData("Clica em salvar e no recado escreve e entregue", "C em salvar no recado escreve entregue", "Clica em salvar e no recado escreve entregue", "C em salvar no recado escreve entregue")]
    [InlineData("No recado bota enviado hoje", "No recado escreve e enviado hoje", "No recado bota enviado hoje", "No recado escreve enviado hoje")]
    [InlineData("Digite e estou chegando", "Digita estou chegando", "Digite estou chegando", "Digita estou chegando")]
    [InlineData("Escreve e estou chegando.", "escreve estou chegando", "Escreve estou chegando.", "escreve estou chegando")]
    [InlineData("No recado escreve e aí tudo bem", "No recado escreve aí tudo bem", "No recado escreve e aí tudo bem", "No recado escreve aí tudo bem")]
    [InlineData("No recado escreve e entregue", "No recado escreve entregues", "No recado escreve e entregue", "No recado escreve entregues")]
    [InlineData("Coloca Ana e Elisa no nome", "Coloca Ana Elisa no nome", "Coloca Ana e Elisa no nome", "Coloca Ana Elisa no nome")]
    [InlineData("Escreve e entrega a carta", "Abre a entrega a carta", "Escreve e entrega a carta", "Abre a entrega a carta")]
    [InlineData("Escreve e", "Escreve", "Escreve e", "Escreve")]
    [InlineData("Digita e estamos combinados", "Digita estamos combinados", "Digita e estamos combinados", "Digita estamos combinados")]
    [InlineData("No recado escreve é ela", "No recado escreve ela", "No recado escreve é ela", "No recado escreve ela")]
    [InlineData("No recado escreve e isso é tudo", "No recado escreve isso é tudo", "No recado escreve e isso é tudo", "No recado escreve isso é tudo")]
    [InlineData("Abre e entrega a carta", "Abre entrega a carta", "Abre e entrega a carta", "Abre entrega a carta")]
    [InlineData("No recado escreve e entregue", "o recado entregue", "No recado escreve e entregue", "o recado entregue")]
    [InlineData("Coloca nome e endereço no recado", "Coloca endereço no recado", "Coloca nome e endereço no recado", "Coloca endereço no recado")]
    public void TheOtherReadingTellsAnEchoFromAWord(string sentence, string dictation, string cleanSentence, string cleanDictation)
    {
        var said = TwoReadings(sentence, 0.9, dictation, 0.8);
        Assert.Equal((cleanSentence, cleanDictation), (said.Sentence.Text, said.Dictation.Text));
        Assert.Equal((0.9, 0.8), (said.Sentence.Confidence, said.Dictation.Confidence));
    }

    [Fact] public void WhatWasWrittenHasNoEcho() => Assert.Equal("No recado escreve e entregue", Assert.Single(new Heard("No recado escreve e entregue").Readings).Text);

    /// <summary>"Quantos clientes" chega muitas vezes como "quando os clientes", e a pergunta parecia um pedaço de conversa.</summary>
    [Fact] public void ACountHeardAsAWhenIsOfferedToo()
    {
        Assert.Equal("Contos aparecem na tela\nQuantos círculos aparecem na tela", TwoReadings("Quando os círculos aparecem na tela", 0.9, "Contos aparecem na tela", 0.6).OtherReading);
        Assert.Equal("quantas contas somam", new Heard("quanto as contas somam").OtherReading);
        Assert.Equal("Quantos círculos aparecem na tela", TwoReadings("Quando os círculos aparecem na tela", 0.9, "Quantos círculos aparecem na tela", 0.6).OtherReading);
        Assert.Null(new Heard("quando a foto chegar me avisa").OtherReading);
        Assert.Null(new Heard("clica em Salvar quando os dados aparecerem").OtherReading);
    }

    [Theory]
    [InlineData("Bota quatro na quantidade não bota dois", "Bota quatro na quantidade", "não, bota dois")]
    [InlineData("Coloca Pedro no nome, não, coloca Paulo.", "Coloca Pedro no nome,", "não, coloca Paulo.")]
    [InlineData("Bota quatro na quantidade. Não Vota dois.", "Bota quatro na quantidade.", "não, bota dois.")]
    [InlineData("Bota quatro não volta dois", "Bota quatro", "não, bota dois")]
    [InlineData("Bota quatro na quantidade não volta 12", "Bota quatro na quantidade", "não, bota 12")]
    public void TheSameVerbAfterANoIsACorrection(string said, string first, string then) => Assert.Equal((first, then), new Heard(said).Correction);

    [Theory]
    [InlineData("Clica em Salvar não clica em Cancelar")]
    [InlineData("Não bota dois")]
    [InlineData("Escreve que não escreve")]
    [InlineData("Bota quatro na quantidade")]
    [InlineData("Escreve não sei")]
    [InlineData("Bota no recado que ele não volta hoje")]
    [InlineData("Bota no recado que ele não volta")]
    [InlineData("Escreve que o João não volta duas vezes")]
    public void AnyOtherNoStaysAsItWasSaid(string said) => Assert.Null(new Heard(said).Correction);

    /// <summary>Como um reconhecedor de verdade escreveu o nome.</summary>
    [Theory]
    [InlineData("Rasante, abre o Safari", "abre o Safari")]
    [InlineData("Razante. Abre um safári", "Abre um safári")]
    [InlineData("Rrazante, clica em continuar.", "clica em continuar.")]
    [InlineData("Razate, clica em continuar.", "clica em continuar.")]
    [InlineData("O rasante. Desce a página.", "Desce a página.")]
    [InlineData("Ei Rasante abre o Mail", "abre o Mail")]
    [InlineData("Rasante", "")]
    public void TheNameIsACallAndNotPartOfTheRequest(string text, string rest)
    {
        var heard = new Heard(text);
        Assert.True(heard.IsCalled);
        Assert.Equal(rest, heard.Sentence.Text);
    }

    [Theory]
    [InlineData("abre o Safari")]
    [InlineData("o restante fica para depois")]
    [InlineData("passa um voo rasante")]
    [InlineData("e o Rasante ouviu")]
    public void OtherWordsAreNotTheName(string text)
    {
        var heard = new Heard(text);
        Assert.False(heard.IsCalled);
        Assert.Equal(text, heard.Sentence.Text);
    }

    /// <summary>Um dos dois reconhecedores às vezes perde o nome.</summary>
    [Fact] public void OneReadingWithTheNameIsEnough()
    {
        var heard = TwoReadings("Coloca Ana Lima no campo nome", 0.7, "Razante. Coloca Ana Lima no campo nome", 0.74);
        Assert.True(heard.IsCalled);
        Assert.Single(heard.Readings);
    }

    [Fact] public void ACommandWithTheNameIsStillDirect() => Assert.Equal([new Step.OpenApp("Safari")], parser.Commands(new("Rasante, abre o Safari")));

    /// <summary>"Rasante, clica em Continuar": um dos dois só pegou o "Clica". Faltou pedaço nele, não na frase.</summary>
    [Fact] public void AReadingThatLostWordsDoesNotMakeAWholeCommandWait() =>
        Assert.Equal(Milliseconds(200), parser.NeededPause(TwoReadings("Clica aí continuar", 0.79, "Clica", 0.29), ["Salvar", "Continuar"]));

    [Theory]
    [InlineData("pode parar com isso")]
    [InlineData("pare com isso")]
    [InlineData("para com isso")]
    [InlineData("agora para com isso")]
    [InlineData("pode parar com isso, por favor")]
    public void AskingToStopNeverNeedsTheModel(string said) => Assert.Equal([new Step.Stop()], new ReflexParser([]).Commands(new(said)));
}
