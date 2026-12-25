using System.Globalization;
using System.Text.RegularExpressions;

namespace Rasante.Core;

public abstract record ChaseTarget
{
    public sealed record Named(string Name) : ChaseTarget;
    public sealed record Shape(string Name) : ChaseTarget;
}

public sealed record Chase(ChaseTarget Target, int? Times, TimeSpan Limit);

public enum ChaseSignal { Go, Hold, Stop }

public sealed class ChaseStoppedException(string name) : Exception(Tr($"Parei: ali está “{name}”, e isso eu só faço com a sua confirmação.", $"I stopped: that's “{name}”, and I only do that with your confirmation."));

public enum ShapeForm { Circle, Square }

public enum ShapeColor { Red, Green, Blue }

public sealed record ShapeName(ShapeForm Form, ShapeColor Color, int Side)
{
    private static readonly HashSet<string> Circles = ["circulo", "circulos", "bola", "bolas", "bolinha", "bolinhas", "circle", "circles", "ball", "balls", "dot", "dots"];
    private static readonly HashSet<string> Squares = ["quadrado", "quadrados", "quadradinho", "quadradinhos", "square", "squares"];
    private static readonly (ShapeColor Color, HashSet<string> Names)[] Colors =
    [
        (ShapeColor.Red, ["vermelho", "vermelha", "vermelhos", "vermelhas", "red"]), (ShapeColor.Green, ["verde", "verdes", "green"]), (ShapeColor.Blue, ["azul", "azuis", "blue"]),
    ];

    public static ShapeName? Of(string text)
    {
        var said = Words(text);
        bool isCircle = Circles.Overlaps(said), isSquare = Squares.Overlaps(said);
        if (isCircle == isSquare || Colors.Where(color => color.Names.Overlaps(said)).ToArray() is not [var named]) return null;
        return new(isCircle ? ShapeForm.Circle : ShapeForm.Square, named.Color, said.Contains(ByLanguage("esquerda", "left")) ? -1 : said.Contains(ByLanguage("direita", "right")) ? 1 : 0);
    }
}

public sealed partial class ReflexParser
{
    private const int MostChaseSeconds = 300;
    private const int UsualChaseSeconds = 60;
    private const int LongestChasedName = 5;
    private static readonly Dictionary<string, long> ChaseAmounts = new()
    {
        ["um"] = 1, ["uma"] = 1, ["dois"] = 2, ["duas"] = 2, ["tres"] = 3, ["quatro"] = 4, ["cinco"] = 5, ["dez"] = 10, ["quinze"] = 15, ["vinte"] = 20,
        ["trinta"] = 30, ["quarenta"] = 40, ["cinquenta"] = 50, ["sessenta"] = 60,
    };
    private static readonly Regex Coming = new(
        @"\A(?:assim que|logo que|quando) (?:aparecer|surgir) (?:um |uma |o |a )?(?:botao |link |opcao )?(.+?) (?:clica|clique|aperta|aperte)(?: nele| nela| em cima)?\z",
        RegexOptions.CultureInvariant);
    private static readonly Regex Clicking = new(
        @"\A(?<going>fica |fique |vai |va |continua |continue )?(?:clica|clique|clicar|clicando|aperta|aperte|apertar|apertando) (?<all>todos |todas |cada )?(?:em |no |na |nos |nas |o |a |os |as )*(?<every>todos |todas |cada )?(?:os |as )?(?<name>.+?)(?: (?<marker>assim que|logo que|quando|sempre que|toda vez que|cada vez que|conforme|que) (?:ele |ela |eles |elas )?(?:aparecer|aparecerem|surgir|surgirem|for aparecendo|forem aparecendo))?(?: (?:por|durante) (?<amount>\w+) (?<unit>segundos?|minutos?))?\z",
        RegexOptions.CultureInvariant);

    public Chase? Chase(Heard heard) =>
        heard.Pending is not null || heard.DisagreesOnNo || heard.HasRestrictions ? null
            : heard.WholeReadings.Select(reading => Chase(reading.Text)).FirstOrDefault(chase => chase is not null);

    internal bool EndsInAChase(Heard heard) => heard.WholeReadings.Any(reading => Pieces(reading.Text) is [.., var last] && Chase(last) is not null);

    private Chase? Chase(string text)
    {
        if (IsEnglish) return EnglishChase(text);
        var said = string.Join(' ', Words(text));
        if (Coming.Match(said) is { Success: true } coming) return Once(coming.Groups[1].Value);
        if (Clicking.Match(said) is not { Success: true } match) return null;
        string? Part(string name) => match.Groups[name] is { Success: true } part ? part.Value : null;
        bool isGoing = Part("going") is not null, isSteady = isGoing || Part("all") is not null || Part("every") is not null;
        var marker = Part("marker");
        if (marker is null && !isGoing) return null;
        var isOnce = !isSteady && marker is "assim que" or "logo que" or "quando";
        var name = match.Groups["name"].Value;
        if (!IsOneOrder($"clica em {name}")) return null;
        if (ShapeName.Of(name) is null) return isOnce ? Once(name) : null;
        var seconds = Part("amount") is { } amount && AmountIn(amount) is { } count
            ? Math.Min(count, MostChaseSeconds) * (Part("unit")!.StartsWith("minuto", StringComparison.Ordinal) ? 60 : 1) : UsualChaseSeconds;
        return new(new ChaseTarget.Shape(name), isOnce ? 1 : null, TimeSpan.FromSeconds(Math.Min(seconds, MostChaseSeconds)));
    }

    private static long? AmountIn(string word) =>
        long.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : ChaseAmounts.TryGetValue(word, out var named) ? named : null;

    private bool IsOneOrder(string text) => Pieces(text).Count == 1;

    private Chase? Once(string name)
    {
        var order = ByLanguage("clica em ", "click ") + name;
        if (Parse(order) is not Step.Click(var label) || Words(label).Length is 0 or > LongestChasedName || !IsOneOrder(order)) return null;
        return ShapeName.Of(label) is null
            ? new(new ChaseTarget.Named(label), 1, TimeSpan.FromSeconds(MostChaseSeconds))
            : new(new ChaseTarget.Shape(label), 1, TimeSpan.FromSeconds(UsualChaseSeconds));
    }
}

public sealed partial class Engine
{
    private static readonly TimeSpan QuickLook = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan CalmLook = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan QuickTime = TimeSpan.FromSeconds(10);

    private Task<Outcome?> Pursue(Chase chase, List<string> history, FollowUps followUps, CancellationToken cancel) =>
        chase.Target is ChaseTarget.Named(var name)
            ? PursueName(name, chase.Limit, followUps, cancel)
            : PursueShape(((ChaseTarget.Shape)chase.Target).Name, chase, history, followUps, cancel);

    private async Task<Outcome?> PursueShape(string name, Chase chase, List<string> history, FollowUps followUps, CancellationToken cancel)
    {
        if (!await hands.CanSee()) return null;
        var app = await hands.FrontmostAppId();
        if (policy.Blocks(app)) return new Outcome.Blocked();
        await companion.Tell(Tr($"Clicando em “{name}” quando aparece", $"Clicking “{name}” when it appears"));
        bool MayClick(string label) => policy.VerdictFor(new Step.Click(label == "" ? name : label), app) == Verdict.Allow;
        ChaseSignal Signal() => !followUps.IsEmpty ? ChaseSignal.Stop : followUps.IsPaused ? ChaseSignal.Hold : ChaseSignal.Go;
        int? count;
        try { count = await hands.Chase(chase, Signal, MayClick, cancel); }
        catch (SecureFieldRefusedException) { return new Outcome.Blocked(); }
        if (count is not { } clicks) return null;
        if (!followUps.IsEmpty)
        {
            if (clicks > 0) history.Add($"cliquei {clicks} vezes em “{name}”");
            return null;
        }
        return clicks switch
        {
            0 => new Outcome.Done(Tr($"Não vi nenhum “{name}” aparecer.", $"I didn't see any “{name}” appear.")),
            1 => new Outcome.Done(Tr("Cliquei uma vez.", "I clicked once.")),
            _ => new Outcome.Done(Tr($"Cliquei {clicks} vezes.", $"I clicked {clicks} times.")),
        };
    }

    private async Task<Outcome?> PursueName(string name, TimeSpan limit, FollowUps followUps, CancellationToken cancel)
    {
        var app = await hands.FrontmostAppId();
        if (policy.Blocks(app)) return new Outcome.Blocked();
        await companion.Tell(Tr($"Esperando “{name}” aparecer", $"Waiting for “{name}” to appear"));
        var start = Clock.Now;
        var isLate = false;
        var appName = "";
        while (Clock.Now - start < limit)
        {
            cancel.ThrowIfCancellationRequested();
            var screen = await hands.FrontmostAppId() == app ? await hands.Snapshot(cancel) : null;
            var hasWaited = await WaitOut(followUps, cancel);
            if (!followUps.IsEmpty) return null;
            if (hasWaited) continue;
            if (screen?.AppId == app)
            {
                appName = screen.AppName;
                if (TargetMatcher.MatchTarget(name, [.. screen.Elements.Where(element => element.Role != "text")]) is TargetMatch.Found(var item))
                    switch (await Attempt(new Step.ClickRef(item.Ref), screen, new(screen.AppId, screen.AppName), cancel))
                    {
                        case Attempted.Performed or Attempted.Different:
                            return new Outcome.Done(Tr($"Cliquei em “{Snapshot.ShortName(item.Label)}”{(isLate ? " assim que apareceu" : "")}.", $"I clicked “{Snapshot.ShortName(item.Label)}”{(isLate ? " as soon as it appeared" : "")}."));
                        case Attempted.Ended(var outcome): return outcome;
                    }
            }
            isLate = true;
            await Task.Delay(Clock.Now - start < QuickTime ? QuickLook : CalmLook, cancel);
        }
        var minutes = (int)limit.TotalMinutes;
        return new Outcome.Failed(Tr($"“{name}” não apareceu em {minutes} minutos{(appName == "" ? "" : $" no app {appName}")}.", $"“{name}” didn't appear in {minutes} minutes{(appName == "" ? "" : $" in {appName}")}."));
    }
}
