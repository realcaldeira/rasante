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

    private static readonly Worded Openings = new(["ta", "bom", "ok", "vai", "isso", "entao", "nao"], ["ok", "okay", "now", "so", "yes", "yeah", "alright", "right", "no", "please", "well", "just", "oh"]);
    private static readonly Worded FirstWords = new(["espera", "espere", "pera", "perai", "pausa", "pause", "calma", "aguarda", "aguarde"], ["wait", "pause", "hold", "hang"]);
    private static readonly Worded Playing = new(["pausa", "pause", "pausar"], ["pause"]);
    private static readonly Worded Pauses = new(
    [
        "espera", "espere", "esperar", "espera ai", "espera um pouco", "espera um pouquinho", "espera um momento", "espera um minuto",
        "pera", "pera ai", "perai", "calma", "calma ai", "um momento", "um minuto", "so um momento", "so um minuto", "um instante",
        "pausa", "pause", "pausar", "aguarda", "aguarde", "aguarda ai", "segura", "segura ai",
    ],
    [
        "wait", "wait a second", "wait a sec", "wait a minute", "wait a moment", "wait a bit", "wait up", "hold on", "hold on a second", "hold on a minute", "hold on a moment", "hold it",
        "hang on", "hang on a second", "hang on a minute", "pause", "pause it", "a second", "a minute", "a moment", "one second", "one sec", "one minute", "one moment", "give me a second",
        "give me a minute", "don t continue", "do not continue",
    ]);
    private static readonly Worded GoingOn = new(
    [
        "continua", "continue", "continuar", "pode continuar", "continua ai", "segue", "siga", "pode seguir", "segue ai", "retoma", "retome",
        "retomar", "pode retomar", "pode prosseguir", "prossiga", "prossegue", "pode ir",
    ],
    [
        "continue", "you can continue", "go on", "you can go on", "keep going", "resume", "you can resume", "carry on", "proceed", "you can proceed", "go ahead", "you can go ahead",
    ]);
}
