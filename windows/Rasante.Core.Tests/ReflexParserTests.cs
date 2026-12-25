namespace Rasante.Core.Tests;

public class ReflexParserTests
{
    private readonly ReflexParser parser = new(["Mail", "Notas", "Google Chrome", "Ajustes do Sistema"]);

    public static readonly TheoryData<string, Step> Direct = new()
    {
        { "abre o Mail", new Step.OpenApp("Mail") },
        { "Abra o Google Chrome, por favor.", new Step.OpenApp("Google Chrome") },
        { "abrir notas", new Step.OpenApp("Notas") },
        { "vai para os ajustes do sistema", new Step.OpenApp("Ajustes do Sistema") },
        { "clica em Salvar", new Step.Click("Salvar") },
        { "Clique no botão Enviar convite.", new Step.Click("Enviar convite") },
        { "clique em Salvar e fechar", new Step.Click("Salvar e fechar") },
        { "desce a página", ScrollDown },
        { "sobe", ScrollUp },
        { "Desce um pouco a página.", ScrollDown },
        { "desce mais um pouquinho", ScrollDown },
        { "sobe um pouco para cima, por favor", ScrollUp },
        { "salva", new Step.Key("ctrl+s") },
        { "Desfaz.", new Step.Key("ctrl+z") },
        { "para", new Step.Stop() },
        { "Pare!", new Step.Stop() },
        { "cancela", new Step.Stop() },
    };

    /// <summary>No Mac estes são com Command.</summary>
    [Theory]
    [InlineData("copia", "ctrl+c")]
    [InlineData("recorta", "ctrl+x")]
    [InlineData("Cola.", "ctrl+v")]
    [InlineData("seleciona tudo", "ctrl+a")]
    [InlineData("abre uma nova aba", "ctrl+t")]
    [InlineData("fecha essa aba", "ctrl+w")]
    [InlineData("aperta enter", "return")]
    public void UsesTheShortcutsOfWindows(string utterance, string keys)
    {
        Assert.Equal(new Step.Key(keys), parser.Parse(utterance));
        Assert.NotNull(KeyCombo.Parse(keys));
    }

    [Theory, MemberData(nameof(Direct))]
    public void ResolvesDirectCommand(string utterance, Step expected) => Assert.Equal(expected, parser.Parse(utterance));

    [Fact] public void TypesTheTextExactlyAsSpoken() => Assert.Equal(new Step.Type("Pão, leite e café"), parser.Parse("Digita Pão, leite e café"));

    [Theory]
    [InlineData("abre o relatório de vendas")]
    [InlineData("desce até o fim da página")]
    [InlineData("sobe o arquivo para a nuvem")]
    [InlineData("desce para cima")]
    [InlineData("abre o Mail e responde o João")]
    [InlineData("não clica em Salvar")]
    [InlineData("para o João, escreve que chego às 9")]
    [InlineData("salva o arquivo como relatório")]
    [InlineData("qual é a previsão do tempo")]
    [InlineData("clica")]
    [InlineData("")]
    public void LeavesEverythingElseToTheModel(string utterance) => Assert.Null(parser.Parse(utterance));

    public static readonly TheoryData<string, Step[]> Several = new()
    {
        { "abre o Mail e rola para baixo", [new Step.OpenApp("Mail"), ScrollDown] },
        { "Clica em Salvar, depois abre o Mail e digita bom dia e boa sorte", [new Step.Click("Salvar"), new Step.OpenApp("Mail"), new Step.Type("bom dia e boa sorte")] },
        { "desce, desce e salva", [ScrollDown, ScrollDown, new Step.Key("ctrl+s")] },
    };

    [Theory, MemberData(nameof(Several))]
    public void SeveralCommandsInOneSentence(string said, Step[] steps) => Assert.Equal(steps, new ReflexParser(["Mail"]).Sequence(new Heard(said)));

    [Theory]
    [InlineData("clica em Termos e condições")]
    [InlineData("clica e enviar")]
    [InlineData("abre o Mail e responde a Ana")]
    [InlineData("rola para baixo")]
    [InlineData("salva e para")]
    [InlineData("digita sal e desce")]
    public void ASentenceWithAnythingElseIsNotASequence(string said) => Assert.Empty(new ReflexParser(["Mail"]).Sequence(new Heard(said)));
}
