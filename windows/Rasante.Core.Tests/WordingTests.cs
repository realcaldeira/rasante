using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Rasante.Core.Tests;

public partial class WordingTests
{
    private static string Sources([CallerFilePath] string path = "") => Path.GetDirectoryName(Path.GetDirectoryName(path))!;

    private static readonly string[] Shown = ["Chase", "ChatGPTSignIn", "Hands", "LocalDoor", "ModelBrain", "PlanParser", "Provider", "Sight"];
    private static readonly string[] Unseen = ["AppAliases", "Preferences"];

    [GeneratedRegex("\"[^\"]*[áàâãéêíóôõúçÁÀÂÃÉÊÍÓÔÕÚÇ][^\"]*\"")]
    private static partial Regex Accented { get; }

    [GeneratedRegex("\"(?:[^\"]* )?(?:abrir?|ajustes|clique|com|conta|da|de|desenhos?|diga|editar|em|escolha|escuta|fechar|interromper|ligar|limpar|modelo|na|nenhum|os|ouvindo|para|pelo|preparando|pronto|que|rotinas?|sem|tentar|uma?|voz)(?:[ .,:…][^\"]*)?\"", RegexOptions.IgnoreCase)]
    private static partial Regex Plain { get; }

    [GeneratedRegex(@"\b(?:Tr|ByLanguage)\(|\bLog\.(?:Sink|Write)|\bEnglish\b|HwndSourceParameters|LocalApplicationData|InvalidOperationException|Weekdays")]
    private static partial Regex Settled { get; }

    public static readonly TheoryData<string> Screens =
    [
        .. new[] { "App", "App/Logic", "Hands", "Ears" }.SelectMany(folder => Directory.GetFiles(Path.Combine(Sources(), $"Rasante.{folder}"), "*.cs").Select(file => $"Rasante.{folder}/{Path.GetFileName(file)}"))
            .Where(path => !Unseen.Contains(Path.GetFileNameWithoutExtension(path))).Order(),
        .. Shown.Select(name => $"Rasante.Core/{name}.cs"),
    ];

    private static IEnumerable<string> Untranslated(string code, bool isScreen = true) => string.Join('\n', code.Split("\"\"\"").Where((_, index) => index % 2 == 0)).Split('\n').Select(line => line.Trim())
        .Where(line => (Accented.IsMatch(line) || isScreen && Plain.IsMatch(line)) && !line.StartsWith("//", StringComparison.Ordinal) && !line.StartsWith("(\"", StringComparison.Ordinal) && !Settled.IsMatch(line));

    [Theory, MemberData(nameof(Screens))]
    public void EverythingShownExistsInBothLanguages(string path) => Assert.Empty(Untranslated(File.ReadAllText(Path.Combine(Sources(), path)), !path.StartsWith("Rasante.Core/", StringComparison.Ordinal)));

    [Theory]
    [InlineData("bubble.Show(\"Não consegui.\");", 1)]
    [InlineData("bubble.Show(\"Escuta desligada.\");", 1)]
    [InlineData("bubble.Show(Tr(\"Não consegui.\", \"I couldn't.\"));", 0)]
    [InlineData("Log.Sink?.Invoke(\"mãos\", \"clique com o mouse\");", 0)]
    [InlineData("bubble.Show(\"Listening is off.\");", 0)]
    public void ATextInOnlyOneLanguageIsFound(string line, int count) => Assert.Equal(count, Untranslated(line).Count());
}
