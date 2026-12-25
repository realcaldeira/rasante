namespace Rasante.Core;

public enum SpokenControl { Pause, Resume }

public static class SpokenControls
{
    public static SpokenControl? In(Heard heard)
    {
        var said = Orders(heard);
        if (said.Any(Pauses.Contains)) return SpokenControl.Pause;
        if (!said.Any(GoingOn.Contains)) return null;
        return heard.Readings.Any(reading => reading.HasNo) ? SpokenControl.Pause : SpokenControl.Resume;
    }

    internal static bool IsForThePlayer(Heard heard) => Orders(heard).Any(Playing.Contains);

    private static string[] Orders(Heard heard) => [.. heard.Readings.Select(reading => string.Join(' ', Spoken(reading)))];

    public static bool MayBePausing(Heard heard) => In(heard) == SpokenControl.Pause || heard.Readings.Any(reading => Spoken(reading).FirstOrDefault() is { } first && FirstWords.Contains(first));

    private static IEnumerable<string> Spoken(Reading reading) => Words(reading.Text).SkipWhile(Openings.Contains);

    private static readonly HashSet<string> Openings = ["ta", "bom", "ok", "vai", "isso", "entao", "nao"];
    private static readonly HashSet<string> FirstWords = ["espera", "espere", "pera", "perai", "pausa", "pause", "calma", "aguarda", "aguarde"];
    private static readonly HashSet<string> Playing = ["pausa", "pause", "pausar"];
    private static readonly HashSet<string> Pauses =
    [
        "espera", "espere", "esperar", "espera ai", "espera um pouco", "espera um pouquinho", "espera um momento", "espera um minuto",
        "pera", "pera ai", "perai", "calma", "calma ai", "um momento", "um minuto", "so um momento", "so um minuto", "um instante",
        "pausa", "pause", "pausar", "aguarda", "aguarde", "aguarda ai", "segura", "segura ai",
    ];
    private static readonly HashSet<string> GoingOn =
    [
        "continua", "continue", "continuar", "pode continuar", "continua ai", "segue", "siga", "pode seguir", "segue ai", "retoma", "retome",
        "retomar", "pode retomar", "pode prosseguir", "prossiga", "prossegue", "pode ir",
    ];
}
