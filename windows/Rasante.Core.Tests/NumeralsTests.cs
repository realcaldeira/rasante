namespace Rasante.Core.Tests;

public class NumeralsTests
{
    private readonly ReflexParser parser = new([]);

    private static string[] Values(string said)
    {
        Numerals numerals = new(said);
        return [.. numerals.Runs.Select(numerals.Value)];
    }

    [Theory]
    [InlineData("nove sete cinco", "975")]
    [InlineData("nove, sete, cinco.", "975.")]
    [InlineData("novecentos e setenta e cinco", "975")]
    [InlineData("novecentos e15", "915")]
    [InlineData("mil duzentos e quatro", "1204")]
    [InlineData("dois mil e sessenta e seis", "2066")]
    [InlineData("dois mil e setenta e um.", "2071.")]
    [InlineData("mil e trezentos", "1300")]
    [InlineData("três mil e três", "3003")]
    [InlineData("dois mil e quinhentos", "2.500")]
    [InlineData("noventa e nove mil e setecentos", "99.700.")]
    [InlineData("20 mil", "20000")]
    [InlineData("Cento e doze.", "112.")]
    [InlineData("cento e dezasseis", "116")]
    [InlineData("um zero dois", "102")]
    [InlineData("três meia sete", "367")]
    [InlineData("vinte dez cinco", "20 10 5")]
    [InlineData("vinte zero um", "20 01")]
    [InlineData("mil mil", "1000 1000")]
    [InlineData("vinte e dez", "20 10")]
    [InlineData("vinte e zero", "20 0")]
    [InlineData("dez e cinco", "10 5")]
    [InlineData("zero mil, zero, zero, zero.", "01000-000.")]
    [InlineData("zero um três um zero um zero zero", "01310 100")]
    [InlineData("zero um três, um zero, um zero, zero.", "01310100.")]
    [InlineData("um dois três, quatro cinco meia, sete oito nove, zero nove", "123.456.789-09")]
    [InlineData("sessenta cento e sessenta e cinco cento e vinte e um", "60 165 121")]
    [InlineData("20 e três", "23")]
    [InlineData("vinte e três do cinco de dois mil e vinte e sete", "23/5/2027")]
    [InlineData("sete, barra, três, barra, dois mil e vinte e sete.", "7 barra 3 barra 2027.")]
    [InlineData("quatorze e trinta", "14h30")]
    [InlineData("mil duzentos e cinquenta reais", "R$ 1.250,00")]
    [InlineData("mil e cinquenta reais", "R$1.050")]
    [InlineData("quarenta e oito reais e noventa centavos", "R$48,90")]
    [InlineData("quarenta e oito e noventa.", "48,90.")]
    [InlineData("doze vírgula cinco", "12,5")]
    [InlineData("doze vírgulas cinco.", "12,5.")]
    [InlineData("vinte, cinco", "20,5")]
    [InlineData("dezoito por cento", "18%")]
    [InlineData("18 por cento", "18%")]
    [InlineData("cem por cento", "100%")]
    [InlineData("oitenta e cinco, três dois dois dois, sete zero sete zero", "(85) 3222 7070")]
    [InlineData("onze, nove, oito, quatro, três, dois, um zero, nove e oito.", "11-98432-1098.")]
    [InlineData("nove, nove, sete, zeros, zero, três, três, zero, zero.", "99700 3300.")]
    public void TheSameNumberIsKnownHoweverItWasWritten(string spelled, string written)
    {
        Assert.Equal(Values(written), Values(spelled));
        Assert.Single(Values(spelled));
    }

    [Theory]
    [InlineData("sessenta", "70")]
    [InlineData("sessenta dois", "62")]
    [InlineData("treze", "3")]
    [InlineData("dois mil e quinhentos", "20500")]
    [InlineData("cento e dois", "120")]
    [InlineData("oito um nove nove oito sete meia cinco quatro três dois", "(89) 9876 5432")]
    [InlineData("oito, um nove, nove, oito, sete, meia, cinco, quatro, três, dois.", "8-998-76-5432.")]
    [InlineData("três e meia", "36")]
    [InlineData("quarenta e oito e noventa", "138")]
    [InlineData("vinte e três", "203")]
    [InlineData("cinquenta, e três, zero, vinte, traço, cento e quarenta.", "50 e 3020-140.")]
    [InlineData("um milhão", "1")]
    [InlineData("2000 500", "2500")]
    [InlineData("34191790010104351004", "34191790010104351005")]
    [InlineData("dois reais e cinco centavos", "R$2,05")]
    public void AnotherNumberIsAnotherNumber(string spelled, string written) => Assert.NotEqual(Values(written), Values(spelled));

    [Theory]
    [InlineData("Escreve no valor 48,90.", "Escreve no valor quarenta e oito e noventa.")]
    [InlineData("Coloca no telefone 8-998-76-5432.", "Coloca no telefone oito, um nove, nove, oito, sete, meia, cinco, quatro, três, dois.")]
    [InlineData("Coloca na data 20 e 3 de 5 de 2027.", "Coloca na data vinte e três do cinco de dois mil e vinte e sete.")]
    [InlineData("Marca a reunião para as 14h30.", "Marca a reunião para as quatorze e trinta.")]
    [InlineData("O telefone novo é 21 99700 3300.", "O telefone novo é vinte um, nove, nove, sete, zeros, zero, três, três, zero, zero.")]
    public void TheModelSeesWhatEachOneHeardAndTheWrittenDigitsFirst(string sentence, string dictation)
    {
        var heard = TwoReadings(sentence, 0.95, dictation, 0.9);
        Assert.Equal([sentence, dictation], heard.Readings.Select(reading => reading.Text));
        Assert.Equal(dictation, heard.OtherReading);
    }

    [Theory]
    [InlineData("Abre o pedido 975.", "Abre o pedido novecentos e setenta e cinco")]
    [InlineData("Abre o pedido 975.", "Abre o pedido nove, sete, cinco.")]
    [InlineData("Abre o pedido 1204.", "Abre o pedido mil duzentos e quatro")]
    [InlineData("Vai para a página 112.", "Vai para a página cento e doze.")]
    [InlineData("Coloca 18% no desconto.", "Coloca dezoito por cento no desconto.")]
    [InlineData("Coloca 25 na quantidade e 3 no desconto.", "Coloca vinte e cinco na quantidade e três no desconto")]
    [InlineData("Coloca na data 7 de março de 2027.", "Coloca na data sete de março de dois mil e vinte e sete.")]
    [InlineData("Número da Casa 1407, apartamento 302.", "Número da casa mil quatrocentos e sete, apartamento trezentos e dois.")]
    public void WithoutTheModelTheSameNumberIsReadAsItWasWrittenInDigits(string sentence, string dictation)
    {
        foreach (var heard in new[] { TwoReadings(sentence, 0.95, dictation, 0.9), TwoReadings(dictation, 0.95, sentence, 0.9) })
            Assert.Equal([Folding.Words(sentence), Folding.Words(sentence)], heard.WholeReadings.Select(reading => Folding.Words(reading.Text)));
    }

    [Theory]
    [InlineData("Abre o pedido 975.", "Abre o pedido novecentos e setenta e cinco e marca", "Abre o pedido 975 e marca")]
    [InlineData("Procura a sala 302 do bloco 4.", "Procure a sala trezentos e dois, do bloco quatro!", "Procure a sala 302, do bloco 4!")]
    [InlineData("Coloca 12.5 no peso", "Coloca 12,5 no peso", "Coloca 12,5 no peso")]
    [InlineData("Abre o pedido 975.", "Abre o pedido nove sete cinco, e marca", "Abre o pedido 975, e marca")]
    [InlineData("Coloca 25 no lote e Três no box.", "Coloca vinte e cinco no lote e três na caixa.", "Coloca 25 no lote e três na caixa.")]
    public void OnlyTheNumberChangesPlaces(string sentence, string dictation, string joined) =>
        Assert.Equal(joined, new Reading(dictation).WithDigitsFrom(new(sentence)).Text);

    [Theory]
    [InlineData("Coloca 15 na quantidade.", "Coloca quinze na quantidade", "quantidade", "15")]
    [InlineData("Coloca 16 na quantidade.", "Coloca dezasseis na quantidade", "quantidade", "16")]
    [InlineData("Coloca 18% no desconto.", "Coloca dezoito por cento no desconto.", "desconto", "18%")]
    [InlineData("Coloca 2500 no orçamento.", "Coloca dois mil e quinhentos no orçamento", "orcamento", "2500")]
    [InlineData("Coloca 12,5 no peso.", "Coloca doze vírgula cinco no peso.", "peso", "12,5")]
    public void ANumberThatBothHeardIsTypedRightAway(string sentence, string dictation, string field, string value) =>
        Assert.Equal([new Step.FillField(field, value, false)], parser.Commands(TwoReadings(sentence, 0.95, dictation, 0.9)));

    [Theory]
    [InlineData("Coloca 70 na quantidade.", "Coloca sessenta na quantidade.")]
    [InlineData("Coloca 1 na quantidade.", "Coloca três na quantidade.")]
    [InlineData("Coloca 3 no desconto", "Coloca treze no desconto")]
    [InlineData("Coloca 3 no desconto", "Coloca 13 no desconto")]
    [InlineData("Coloca 10 de dezembro na data.", "Coloca dez de dezembro na data.")]
    [InlineData("Coloca 14h30 no horário.", "Coloca quatorze e trinta no horário.")]
    [InlineData("Coloca R$1250 no valor.", "Coloca mil duzentos e cinquenta reais no valor.")]
    [InlineData("Coloca doze na quantidade.", "Coloca doze na quantidade.")]
    [InlineData("Coloca trezentos na quantidade.", "Coloca trezentos na quantidade.")]
    [InlineData("Coloca cinquenta na quantidade.", "Coloque cinquenta na quantidade.")]
    public void ANumberThatOnlyOneHeardOrThatHasManyFormsIsForTheModel(string sentence, string dictation) =>
        Assert.Empty(parser.Commands(TwoReadings(sentence, 0.95, dictation, 0.95)));

    [Fact] public void AValueInTheMiddleOfASequenceAlsoNeedsBoth()
    {
        Assert.Empty(parser.Sequence(TwoReadings("Coloca 3 na quantidade e clica em Salvar", 0.95, "Coloca 13 na quantidade e clica em Salvar", 0.9)));
        Assert.Equal([new Step.FillField("quantidade", "13", false), new Step.Click("Salvar")],
            parser.Sequence(TwoReadings("Coloca 13 na quantidade e clica em Salvar", 0.95, "Coloca treze na quantidade e clica em Salvar", 0.9)));
        Assert.Equal(2, parser.Sequence(TwoReadings("Clica em Clientes e clica em Ana", 0.95, "Clica em Cliente e clica em Ana", 0.9)).Count);
    }

    [Theory]
    [InlineData("Coloca 13 na quantidade e clica em Salvar", "Coloca treze na quantidade e quica em Salvar")]
    [InlineData("Coloca 13 na quantidade e clica em Salvar", "Coloca 13 na qualidade e clica em Salvar")]
    [InlineData("Coloca Ana na cidade e clica em Salvar", "Clica em Ana e clica em Salvar")]
    public void ASequenceWithAValueIsForTheModelWhenOnlyOneHeardIt(string sentence, string dictation) =>
        Assert.Empty(parser.Sequence(TwoReadings(sentence, 0.95, dictation, 0.9)));

    [Fact] public void ASequenceOfClicksNeedsOnlyOne() =>
        Assert.Equal(2, parser.Sequence(TwoReadings("Clica em Clientes e clica em Ana", 0.95, "Clica em Clientes e quica em Ana", 0.9)).Count);

    [Theory]
    [InlineData("Escreve três porquinhos", "Escreve três porquinhos")]
    [InlineData("Abre a ficha da Ana e a do Davi", "Abre a ficha da Ana e a do Davi")]
    [InlineData("Clica em Vinte e Cinco de Março", "Clica em Vinte e Cinco de Março")]
    [InlineData("Aumenta para três", "Aumenta para 3")]
    [InlineData("Coloca o boné e 2 camisas", "Coloca um boné e duas camisas")]
    [InlineData("Abre o pedido 975.", "Abre o pedido novecentos e setenta e cinco")]
    public void WhatEachOneHeardIsNeverRewritten(string sentence, string dictation)
    {
        var heard = TwoReadings(sentence, 0.95, dictation, 0.9);
        Assert.Equal((sentence, dictation), (heard.Sentence.Text, heard.Dictation.Text));
    }

    [Theory]
    [InlineData("Abre o pedido e coloca 70", "Abre um pedido e coloca sessenta", "Abre o pedido e coloca 70")]
    [InlineData("Coloque 25 na quantidade", "Coloca 25 na quantidade", "Coloca 25 na quantidade")]
    [InlineData("Abre o pedido 975 e marca como conferido", "Abre o pedido mil novecentos e setenta e cinco", "Abre o pedido 975 e marca como conferido")]
    public void TheWrittenNumbersComeFirstWhenTheyDiffer(string sentence, string dictation, string first) =>
        Assert.Equal(first, TwoReadings(sentence, 0.6, dictation, 0.95).Readings[0].Text);

    [Theory]
    [InlineData("Coloca R$1250 no valor")]
    [InlineData("Coloca R$ 48,90 no valor")]
    [InlineData("Coloca 1250 reais no valor")]
    [InlineData("Coloca 23/5/2027 na data")]
    [InlineData("Coloca (85) 3222 7070 no telefone")]
    [InlineData("Coloca 53 020 140 no cep")]
    [InlineData("Coloca 10 de dezembro na data")]
    [InlineData("Coloca 14h30 no horário")]
    [InlineData("Coloca 14h no horário")]
    [InlineData("Coloca 2 horas na duração")]
    [InlineData("Coloca 2.500 no orçamento")]
    [InlineData("Coloca 60-165-121 no cep")]
    [InlineData("Coloca (85) 32227070 no telefone")]
    [InlineData("Coloca 14:30 no horário")]
    public void ANumberThatEachFieldWritesInItsOwnWayIsForTheModel(string said) => Assert.Null(ReflexParser.FieldOrder(said));

    [Theory]
    [InlineData("Coloca 15 na quantidade", "quantidade", "15")]
    [InlineData("Coloca 18% no desconto", "desconto", "18%")]
    [InlineData("Coloca 18 por cento no desconto", "desconto", "18%")]
    [InlineData("Coloca 12,5 no peso", "peso", "12,5")]
    [InlineData("Coloca Rua das Flores 120 no endereço", "endereco", "Rua das Flores 120")]
    public void APlainNumberIsTypedRightAway(string said, string field, string value) =>
        Assert.Equal(new Step.FillField(field, value, false), ReflexParser.FieldOrder(said));

    [Fact] public void WhatWasWrittenIsLeftAsItIs() => Assert.Equal(["Digita vinte e cinco"], new Heard("Digita vinte e cinco").Readings.Select(reading => reading.Text));

    [Theory]
    [InlineData("Abre o pedido 975.", "Abre o pedido novecentos e setenta e cinco e marca como conferido", "Abre o pedido 975 e marca como conferido")]
    [InlineData("Coloca na quantidade e no peso", "Coloca vinte e cinco na quantidade e três no peso", "Coloca vinte e cinco na quantidade e três no peso")]
    [InlineData("Coloca 25 na quantidade", "Coloca vinte e cinco na quantidade e três no peso", "Coloca vinte e cinco na quantidade e três no peso")]
    [InlineData("Abre o pedido 975 e marca como conferido", "Abre o pedido mil novecentos e setenta e cinco", "Abre o pedido 975 e marca como conferido")]
    public void AReadingThatLostWordsIsStillIncomplete(string sentence, string dictation, string whole) =>
        Assert.Equal([whole], TwoReadings(sentence, 0.95, dictation, 0.9).WholeReadings.Select(reading => reading.Text));
}
