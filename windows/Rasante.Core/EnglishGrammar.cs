using System.Globalization;
using System.Text.RegularExpressions;

namespace Rasante.Core;

public sealed partial class ReflexParser
{
    private static readonly Dictionary<string, ScrollDirection> EnglishDirections = new()
    {
        ["down"] = ScrollDirection.Down, ["up"] = ScrollDirection.Up, ["right"] = ScrollDirection.Right, ["left"] = ScrollDirection.Left,
    };
    private static readonly Dictionary<string, string> EnglishKeys = new()
    {
        ["enter"] = "return", ["return"] = "return", ["esc"] = "esc", ["escape"] = "esc", ["tab"] = "tab", ["space"] = "space", ["spacebar"] = "space", ["space bar"] = "space",
    };
    private static readonly string[] ExactOpeners = ["go to", "start"], FieldNames = ["the field called", "the field named", "field called", "field named", "the field", "field"];
    private static readonly string[][] AppNounsAtTheEnd = [["app"], ["application"], ["program"]], FieldNounsAtTheEnd = [["field"], ["box"]];
    private static readonly string[][] EnglishNouns = [["button"], ["checkbox"], ["icon"], ["item"], ["link"], ["menu"], ["option"], ["tab"]];
    private static readonly HashSet<string> NeverNouns = ["click", "scroll"], MovingVerbs = ["go", "move", "page"], KeyNouns = ["key"];
    private static readonly HashSet<string> Particles = ["in", "on"], ParticleVerbs = ["check", "clock", "log", "opt", "sign", "zoom"];
    private static readonly HashSet<string> LabelVerbs =
    [
        "accept", "add", "apply", "close", "confirm", "continue", "copy", "delete", "edit", "exit", "finish", "install", "next", "open", "paste", "print", "publish", "quit", "remove", "replace", "reply",
        "restart", "return", "save", "search", "send", "share", "start", "submit", "update", "view",
    ];
    private const int LongestFieldName = 3;

    private static readonly Dictionary<string, Step> EnglishCommands = CommandsInEnglish();

    private static readonly Regex EnglishComing = new(
        @"\A(?:when|once|whenever|as soon as) (?:the |a |an )?(.+?) (?:appears|appear|shows up|comes up|pops up|is there) (?:please )?(?:click|press|tap)(?: on)?(?: it| that)?\z",
        RegexOptions.CultureInvariant);
    private static readonly Regex EnglishClicking = new(
        @"\A(?<going>keep )?(?:click|clicking|press|pressing|tap|tapping)(?: on)? (?<all>all |every |each )?(?:of )?(?:the |a |an )?(?<name>.+?)(?: (?<marker>as soon as|when|whenever|every time|each time|as|that) (?:it |they )?(?:appears?|shows? up|comes? up|pops? up))?(?: for (?<amount>\w+) (?<unit>seconds?|minutes?))?\z",
        RegexOptions.CultureInvariant);

    private static Dictionary<string, Step> CommandsInEnglish()
    {
        Dictionary<string, Step> commands = [];
        void Add(Step step, params IEnumerable<string> phrases)
        {
            foreach (var phrase in phrases) commands.TryAdd(phrase, step);
        }
        foreach (var (verb, key) in new[] { ("save", "ctrl+s"), ("undo", "ctrl+z"), ("copy", "ctrl+c"), ("cut", "ctrl+x"), ("paste", "ctrl+v") })
            Add(new Step.Key(key), new[] { "", " it", " this", " that" }.Select(what => verb + what));
        Add(new Step.Key("ctrl+t"), "new tab", "open a new tab", "open new tab");
        Add(new Step.Key("ctrl+w"), "close tab", "close the tab", "close this tab");
        Add(new Step.Key("ctrl+tab"), "next tab", "go to the next tab", "switch to the next tab");
        Add(new Step.Key("ctrl+shift+tab"), "previous tab", "go to the previous tab", "go back to the previous tab", "switch to the previous tab");
        string[] drawings = ["the drawings", "the drawing", "the marks", "the mark", "the arrows", "the arrow", "the annotations", "the scribbles"];
        Add(new Step.Clear(), new[] { "clear", "clean", "erase", "remove", "wipe" }.SelectMany(verb => drawings.Select(drawing => $"{verb} {drawing}")));
        Add(new Step.Clear(), "clear the screen", "clean the screen");
        Add(new Step.StopWatching(), "stop looking", "stop watching", "stop looking at the screen", "stop watching the screen");
        Add(new Step.Key("ctrl+a"), "select all", "select everything");
        Add(new Step.Stop(), "stop", "cancel", "never mind", "nevermind");
        return commands;
    }

    private static string WithoutEnglishNoun(string name) => WithoutEnd(EnglishNouns, name);

    private string? EnglishApp(string command)
    {
        static string Bare(string name) => WithoutEnd(AppNounsAtTheEnd, Dropping(Articles, name));
        if (Remainder(command, ExactOpeners) is { } said) return Apps.Exact(Bare(said));
        if (Remainder(command, OpenVerbs) is not { } name) return null;
        var isLoose = Dropping(Articles, name) == name || WithoutEnd(AppNounsAtTheEnd, name) != name.Trim(EdgePunctuation);
        return isLoose ? Apps.Closest(Bare(name)) : Apps.Exact(Bare(name));
    }

    private (string App, string After)? EnglishOpening(string text)
    {
        if (Remainder(text, OpenVerbs) is not { } rest) return null;
        var spoken = SplitAtSpaces(rest);
        string[] plain = [.. spoken.Select(PlainWord)];
        var end = Array.FindIndex(plain, NextRequestWords.Contains);
        if (end <= 0 || WaitsForSomething(plain)) return null;
        return EnglishApp(text[..^rest.Length] + string.Join(' ', spoken[..end]).Trim(EdgePunctuation)) is { } app ? (app, string.Join(' ', spoken[end..])) : null;
    }

    private static ScrollDirection? EnglishScroll(string command)
    {
        if (Words(command) is not [var verb, .. var rest]) return null;
        string[] sides = [.. rest.Where(EnglishDirections.ContainsKey)];
        if (sides.Length > 1 || !rest.All(word => ScrollFillers.Contains(word) || EnglishDirections.ContainsKey(word))) return null;
        if (MovingVerbs.Contains(verb)) return rest is ["down", ..] ? ScrollDirection.Down : rest is ["up", ..] ? ScrollDirection.Up : null;
        if (!RollVerbs.Contains(verb)) return null;
        return sides is [var side] ? EnglishDirections[side] : rest.Contains("more") ? null : ScrollDirection.Down;
    }

    private static Step? EnglishKeyIn(string command)
    {
        if (Words(command) is not [var verb, .. var rest] || !KeyVerbs.Contains(verb)) return null;
        string[] name = [.. rest.SkipWhile(KeyFillers.Contains)];
        if (name.Length > 1 && KeyNouns.Contains(name[^1])) name = name[..^1];
        return EnglishKeys.TryGetValue(string.Join(' ', name), out var key) ? new Step.Key(key) : null;
    }

    private static string? EnglishField(string field)
    {
        if (Remainder(field, FieldNames) is { } called) return called;
        string whole = WithoutTail(field), name = WithoutEnd(FieldNounsAtTheEnd, whole);
        return name == whole ? null : Dropping(Articles, name);
    }

    private Chase? EnglishChase(string text)
    {
        var said = string.Join(' ', Words(text));
        if (EnglishComing.Match(said) is { Success: true } coming) return Once(coming.Groups[1].Value);
        if (EnglishClicking.Match(said) is not { Success: true } match) return null;
        string? Part(string name) => match.Groups[name] is { Success: true } part ? part.Value : null;
        bool isGoing = Part("going") is not null, isSteady = isGoing || Part("all") is not null;
        var marker = Part("marker");
        if (marker is null && !isGoing) return null;
        var isOnce = !isSteady && marker is "as soon as" or "when";
        var name = match.Groups["name"].Value;
        if (!IsOneOrder($"click {name}")) return null;
        if (ShapeName.Of(name) is null) return isOnce ? Once(name) : null;
        var seconds = Part("amount") is { } amount && EnglishAmountIn(amount) is { } count
            ? Math.Min(count, MostChaseSeconds) * (Part("unit")!.StartsWith("minute", StringComparison.Ordinal) ? 60 : 1) : UsualChaseSeconds;
        return new(new ChaseTarget.Shape(name), isOnce ? 1 : null, TimeSpan.FromSeconds(Math.Min(seconds, MostChaseSeconds)));
    }

    private static long? EnglishAmountIn(string word) =>
        long.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : Numerals.SpelledInEnglish.TryGetValue(word, out var named) ? named : null;

    private static bool BeginsInEnglish(int index, string[] plain, int start, bool hasStop, bool isClosed)
    {
        string word = plain[index], previous = plain[index - 1];
        if (!RequestVerbs.Contains(word) && !NounLikeVerbs.Contains(word) || JoinsTwoNames(index, plain, start) || JoinsALabel(index, plain, start, isClosed)) return false;
        if (Links.Contains(previous) || hasStop) return true;
        return NeverNouns.Contains(word) && !NeverBeforeRequest.Contains(previous) && index - start > 1;
    }

    private static bool JoinsALabel(int index, string[] plain, int start, bool isClosed)
    {
        if (plain[index - 1] != "and" || index - start <= 2 || !ClickVerbs.Contains(plain[start]) && !ChooseVerbs.Contains(plain[start]) || !LabelVerbs.Contains(plain[index])) return false;
        return isClosed || index == plain.Length - 1 || Links.Contains(plain[index + 1]);
    }

    private static bool NamesAnEnglishPlace(string[] said, int place, bool isNamed)
    {
        string[] name = [.. said[(place + 1)..].SkipWhile(FieldArticles.Contains)];
        if (name is not [var noun, .. var after]) return false;
        if (name.Take(LongestFieldName).Any(Containers.Contains)) return true;
        var mayBeAField = FormFields.Contains(noun) && place <= (isNamed ? LongValue : ShortValue) && !Talking.Overlaps(said[..place]);
        if (!TextFields.Contains(noun) && !mayBeAField) return false;
        if (place == 0 || after is not [var next, ..] || Links.Contains(next)) return true;
        return Complements.Contains(next) && after.Length <= ShortValue + 1;
    }

    private static bool EndsInAParticle(string[] said) => said is [.., var verb, var last] && Particles.Contains(last) && ParticleVerbs.Contains(verb);
}

public sealed partial record Reading
{
    private static readonly HashSet<string> Refusing = ["cannot", "cant", "didnt", "doesnt", "dont", "neither", "never", "no", "nor", "not", "without", "wont"];
    private static readonly HashSet<string> Contracted = ["aren", "can", "couldn", "didn", "doesn", "don", "hasn", "haven", "isn", "mustn", "shouldn", "wasn", "weren", "won", "wouldn"];

    private bool HasEnglishNo => Words(Text) is var said && (Refusing.Overlaps(said) || said.Zip(said.Skip(1)).Any(pair => pair.Second == "t" && Contracted.Contains(pair.First)));
}

internal static partial class Reach
{
    private static readonly Regex Polite = new(
        @"\A(?:(?:can|could|would|will) you|you can|i (?:want|need)(?: you)? to|i (?:d|would) like(?: you)? to|let s|let us|go ahead and)(?: just)?(?: go ahead and)? (\w+)", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> EnglishWriters = ["jot", "note", "type", "write"];
    private static readonly HashSet<string> EnglishTellers = ["answer", "ask", "email", "message", "notify", "reply", "respond", "say", "tell", "text", "warn"];
    private static readonly HashSet<string> Quantities = ["a", "an", "some"], Leading = ["about", "that", "to"];

    private static (string Verb, string[] What)? EnglishOrderIn(IEnumerable<string> clause)
    {
        string[] start = [.. clause.SkipWhile(Courtesies.Contains)];
        if (Polite.Match(string.Join(' ', start)) is not { Success: true } wish || !Orders.Contains(wish.Groups[1].Value)) return null;
        return (wish.Groups[1].Value, start[SplitAtSpaces(wish.Value).Length..]);
    }

    private static bool AsksForEnglishWords(string[] clause) => clause.Where((verb, place) =>
    {
        if (place > 0 && !Openings.Contains(clause[place - 1]) || clause[(place + 1)..] is not [var next, ..] rest) return false;
        var isDictated = Dictated.Overlaps(rest);
        if (EnglishWriters.Contains(verb)) return isDictated || !Quantities.Contains(next);
        return EnglishTellers.Contains(verb) && next != "me" && (isDictated || Leading.Overlaps(rest));
    }).Any();
}

internal static partial class Topics
{
    private static readonly Regex EnglishEndings = new(
        @"\A(?:(?:sav|clos|creat|complet|continu|stor|finaliz|publish|registr|updat)(?:e|es|ed|ing)?|(?:submit|send|confirm|finish|register|publish|add|post|apply|proceed|record|end)(?:s|es|ed|ting|ing)?|sent|applied|submitted|next|forward|ahead|draft|done)\z",
        RegexOptions.CultureInvariant);
    private static readonly Regex EnglishPresses = new(@"\A(?:click|press|tapp?|hitt?|push)(?:s|es|ed|ing)?\z", RegexOptions.CultureInvariant);

    private static bool FinishesInEnglish(string[] said) =>
        said.Any(word => EnglishEndings.IsMatch(word) || EnglishPresses.IsMatch(word)) || said.Zip(said.Skip(1)).Any(pair => pair is ("go", "to"));
}

internal static partial class Claimed
{
    private static readonly string[][] Subjects = [["i", "ll"], ["i", "will"], ["i", "m", "going", "to"], ["i", "am", "going", "to"], ["let", "me"]];
    private static readonly string[][] Missing =
    [
        ["is", "missing"], ["are", "missing"], ["is", "still", "missing"], ["are", "still", "missing"], ["is", "left"], ["are", "left"], ["still", "missing"], ["is", "not", "done"], ["isn", "t", "done"],
    ];
    private static readonly HashSet<string> Settled = ["save", "saved", "saving", "apply", "applied", "continue", "proceed"];
    private static readonly Regex Owing = new(
        @"(?:still|only) (?:needs?|has|have)(?: you)? to (?:be )?(\w+)|(?:remains|left|missing) (?:is )?to (?:be )?(\w+)", RegexOptions.CultureInvariant);
    private static readonly Regex Blind = new(@"(?:t|not|cannot|unable|never) (?:to )?(?:be )?(?:able to )?(\w+)(?: (\w+))?", RegexOptions.CultureInvariant);
    private static readonly Regex Absent = new(
        @"(?:there (?:is|s|are|was|were)|has|have|see|found|find) no (?:\w+ )?(?:button|field|option|place|way|link|menu)\b", RegexOptions.CultureInvariant);

    private static bool StartsWith(string[] said, string[] start) => said.AsSpan().StartsWith(start);

    private static bool PromisesMoreInEnglish(string summary) => summary.Sentences().Any(said => Enumerable.Range(0, said.Length).Any(place =>
        (place == 0 || Connectors.Contains(said[place - 1])) && !said[..place].Contains("that") && Subjects.Any(subject => StartsWith(said[place..], subject) && said.Length > place + subject.Length)));

    private static bool AdmitsNotSeeingInEnglish(string summary) => summary.Replace(',', ';').Sentences().Any(said =>
    {
        var told = string.Join(' ', said.TakeWhile(word => word != "that"));
        return Absent.IsMatch(told) || Blind.Matches(told).Any(match => Findings.Contains(match.Groups[1].Value) && !(match.Groups[2].Success && NobodyElse.Contains(match.Groups[2].Value)));
    });

    private static bool LeavesAnOrder(string[] said, Restrictions restrictions) => Owing.Matches(string.Join(' ', said)).Any(match =>
        (match.Groups[1].Success ? match.Groups[1] : match.Groups[2]).Value is var verb && restrictions.Forbids(new Step.Click(verb)) is null && !Settled.Contains(verb));

    private static bool SaysItIsMissing(string[] after) => Missing.Any(words => StartsWith(after, words));
}

internal sealed partial class Restrictions
{
    private static readonly HashSet<string> Auxiliaries = ["can", "could", "do", "may", "must", "should", "will", "would"], Facts = ["are", "did", "does", "had", "has", "have", "is", "was", "were"];
    private static readonly Dictionary<string, bool> Shortened = new()
    {
        ["aren"] = false, ["can"] = true, ["couldn"] = true, ["didn"] = false, ["doesn"] = false, ["don"] = true, ["hadn"] = false, ["hasn"] = false, ["haven"] = false, ["isn"] = false,
        ["mustn"] = true, ["shouldn"] = true, ["wasn"] = false, ["weren"] = false, ["won"] = true, ["wouldn"] = true,
    };
    private static readonly Dictionary<string, bool> Whole = new()
    {
        ["cannot"] = true, ["cant"] = true, ["couldnt"] = true, ["didnt"] = false, ["doesnt"] = false, ["dont"] = true, ["hasnt"] = false, ["havent"] = false, ["isnt"] = false, ["mustnt"] = true,
        ["shouldnt"] = true, ["wasnt"] = false, ["wont"] = true, ["wouldnt"] = true,
    };
    private static readonly HashSet<string> Tellers = ["he", "i", "it", "she", "they", "we", "why"], Drafts = ["draft", "drafts"];
    private static readonly string[][] DraftOpenings = [["as"], ["as", "a"], ["as", "the"], ["in"], ["in", "a"], ["in", "the"], ["in", "my"], ["of"]], DraftsOpenings = [["to"], ["to", "the"], ["to", "my"]];
    private const string Negative = "not", Factual = "wasnt";

    private static Spoken[] WithEnglishNegations(Spoken[] spoken)
    {
        List<Spoken> result = [];
        for (var place = 0; place < spoken.Length; place++)
        {
            var (word, endsClause) = spoken[place];
            var joined = endsClause || place + 1 == spoken.Length ? null : spoken[place + 1].Word switch
            {
                "t" when Shortened.TryGetValue(word, out var forbids) => forbids ? Negative : Factual,
                "not" when Auxiliaries.Contains(word) => Negative,
                "not" when Facts.Contains(word) => Factual,
                "out" when word is "check" or "checking" => "checkout",
                _ => null,
            };
            if (joined is not null) result.Add(new(joined, spoken[++place].EndsClause));
            else result.Add(new(Whole.TryGetValue(word, out var isBan) ? isBan ? Negative : Factual : word, endsClause));
        }
        return [.. result];
    }

    private static bool ForbidsAnywhere(string word, Spoken? previous) =>
        IsEnglish && word == Negative && !(previous is { EndsClause: false } before && Tellers.Contains(before.Word));

    private static bool KeepsAsDraft(int place, Spoken[] spoken)
    {
        if (!Drafts.Contains(spoken[place].Word)) return false;
        string[] before = [.. spoken[..place].Select(item => item.Word)];
        return DraftOpenings.Concat(spoken[place].Word == "drafts" ? DraftsOpenings : []).Any(opening => before.AsSpan().EndsWith(opening));
    }
}
