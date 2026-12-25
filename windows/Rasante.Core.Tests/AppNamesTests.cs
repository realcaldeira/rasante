namespace Rasante.Core.Tests;

public class AppNamesTests
{
    private readonly ReflexParser parser = new([
        "Google Chrome", "Visual Studio Code", "Code Signing Helper", "Xcode", "Microsoft Word", "Microsoft Excel", "Notas", "Safari",
    ]);

    [Theory]
    [InlineData("abre o Chrome", "Google Chrome")]
    [InlineData("abre o Code", "Visual Studio Code")]
    [InlineData("abre o Visual Studio", "Visual Studio Code")]
    [InlineData("abre o Excel", "Microsoft Excel")]
    [InlineData("abre o Xcode", "Xcode")]
    public void APartOfTheNameIsEnoughWhenOnlyOneAppHasIt(string said, string app) => Assert.Equal(new Step.OpenApp(app), parser.Parse(said));

    [Theory]
    [InlineData("abre a Microsoft")]
    [InlineData("abre o Spotify")]
    public void NeverGuessesBetweenAppsNorInventsOne(string said) => Assert.Null(parser.Parse(said));

    /// <summary>"imagem" ali é palavra comum: a pessoa quer abrir a imagem que está na tela.</summary>
    [Theory]
    [InlineData("abre a imagem")]
    [InlineData("abre o texto")]
    public void AnOrdinaryWordInsideANameIsNotTheApp(string said) =>
        Assert.Null(new ReflexParser(["Captura de Imagem", "Editor de Texto"]).Parse(said));

    [Theory]
    [InlineData("Abre as notas e escreve comprar leite.", "Notas")]
    [InlineData("abre o Chrome e procura gatos", "Google Chrome")]
    [InlineData("Abriu um safári e", "Safari")]
    [InlineData("vai para o Safari depois volta a página", "Safari")]
    [InlineData("Abre o Chrome procura o telefone da farmácia", "Google Chrome")]
    [InlineData("abre as notas, escreve comprar leite", "Notas")]
    public void FindsTheAppToOpenBeforeTheRestOfTheSentence(string said, string app) => Assert.Equal(app, parser.AppToOpenFirst(said));

    [Theory]
    [InlineData("abre o Safari")]
    [InlineData("abre as notas da reunião")]
    [InlineData("fecha o Safari e abre as Notas")]
    [InlineData("abre a porta e entra")]
    [InlineData("abre")]
    [InlineData("abre a busca do Safari")]
    [InlineData("abre o Safari depois de salvar")]
    public void LeavesTheOthersForTheEndOfTheSentence(string said) => Assert.Null(parser.AppToOpenFirst(said));
}
