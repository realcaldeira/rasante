using System.Text.Json;

namespace Rasante.Core;

/// <summary>Uma linha do plano que o modelo escreve.</summary>
public abstract record PlanLine
{
    public sealed record Step(Core.Step Value) : PlanLine;
    public sealed record Look : PlanLine;
    public sealed record Tour(IReadOnlyList<string> Names) : PlanLine
    {
        public bool Equals(Tour? other) => other is not null && Names.SequenceEqual(other.Names);
        public override int GetHashCode() => Names.Aggregate(0, HashCode.Combine);
    }
    public sealed record Seek(ScrollDirection Direction, IReadOnlyList<string> Until) : PlanLine
    {
        public bool Equals(Seek? other) => other is not null && Direction == other.Direction && Until.SequenceEqual(other.Until);
        public override int GetHashCode() => Until.Aggregate((int)Direction, HashCode.Combine);
    }
    /// <summary>O que está escrito não basta: o modelo quer a foto da tela.</summary>
    public sealed record See : PlanLine;
    /// <summary>Quer um pedaço da foto mais de perto.</summary>
    public sealed record Zoom(Area Area) : PlanLine;
    /// <summary>Quer umas fotos seguidas, para ver o que se mexe.</summary>
    public sealed record Film(Core.Film Value) : PlanLine;
    /// <summary>Ficar de olho até algo acontecer.</summary>
    public sealed record Watch(Core.Watch Value) : PlanLine;
    /// <summary>Mostrar um passo e esperar a pessoa fazer.</summary>
    public sealed record YourTurn(Core.Step Value) : PlanLine;
    /// <summary>Algo que ele leu e vai precisar em outra tela.</summary>
    public sealed record Note(string Text) : PlanLine;
    public sealed record Sight(string Text) : PlanLine;
    /// <summary>O que foi ouvido não era para o computador.</summary>
    public sealed record Ignore : PlanLine;
    public sealed record Ask(string Text) : PlanLine;
    public sealed record Done(string Text) : PlanLine;

    internal bool IsAct => this is Step or Tour or Seek or YourTurn;

    /// <summary>O tipo da linha, sem nada do que foi dito ou está na tela: pode ir para o registro do sistema.</summary>
    internal string Kind => Log.KindOf(this is Step step ? step.Value : this);
}

public sealed class InvalidPlanLineException(string line) : Exception(Tr("O modelo respondeu fora do formato combinado.", "The model's reply wasn't in the agreed format."))
{
    public string Line { get; } = line;
}

/// <summary>Lê o plano enquanto ele chega e devolve cada linha assim que ela se completa.</summary>
/// <param name="elements">O que há na tela, para conferir se o número que o modelo deu é mesmo o do item que ele disse.</param>
/// <param name="photos">As fotos que o modelo recebeu, na ordem.</param>
public sealed class PlanParser(IReadOnlyList<ScreenElement>? elements = null, IReadOnlyList<ScreenPhoto>? photos = null, IReadOnlyList<string>? said = null)
{
    private const int MostClicks = 100;

    private readonly IReadOnlyList<ScreenElement> elements = elements ?? [];
    private readonly IReadOnlyList<ScreenPhoto> photos = photos ?? [];
    private readonly SaidValues said = new(said ?? []);
    private string pending = "";
    private bool hasPlan;
    /// <summary>A primeira frase solta. Só vira erro se não vier nenhum comando.</summary>
    private string? talk;
    private (int Ref, int Value)? counted;

    public IReadOnlyList<PlanLine> Feed(string chunk)
    {
        pending += chunk;
        var lines = new List<PlanLine>();
        while (pending.AsSpan().IndexOfAny(LineBreaks) is >= 0 and var end)
        {
            var text = pending[..end];
            pending = pending[(end + 1)..];
            lines.AddRange(Read(text));
        }
        return lines;
    }

    public IReadOnlyList<PlanLine> Finish()
    {
        var text = pending;
        pending = "";
        var last = Read(text);
        if (!hasPlan && talk is not null) return Words(talk) is ["ignore"] ? [new PlanLine.Ignore()] : throw new InvalidPlanLineException(talk);
        return last;
    }

    private IReadOnlyList<PlanLine> Read(string text)
    {
        var line = text.Trim();
        if (line == "" || line.StartsWith("```", StringComparison.Ordinal)) return [];
        var start = line.IndexOf("{\"do\"", StringComparison.Ordinal);
        if (start < 0 && line[0] == '{') start = 0;
        if (start < 0)
        {
            talk ??= line;
            return photos.Count == 0 || hasPlan ? [] : [new PlanLine.Sight(line)];
        }
        var command = line[start..];
        if (RawLine.Read(command)?.CountingOnAButton(elements) is not { Times: <= MostClicks } raw || raw.PlanLine(elements, photos, said) is not { } planLine) throw new InvalidPlanLineException(command);
        hasPlan = true;
        return [.. Enumerable.Repeat(planLine, (int)TimesLeft(raw))];
    }

    private long TimesLeft(RawLine raw)
    {
        var before = counted;
        counted = raw.Count;
        return before is { } last && counted is { } now && last.Ref == now.Ref ? Math.Min(raw.Times, Math.Abs((long)now.Value - last.Value)) : raw.Times;
    }

    /// <param name="Name">Como o modelo chama o item do clique ou do campo.</param>
    /// <param name="Side">O "to" de uma rolagem.</param>
    /// <param name="To">O "to" de um clique: o número a que ele deve chegar.</param>
    /// <param name="Goal">O "to" de quem arrasta: o lugar em que solta.</param>
    /// <param name="At">Um ponto da foto, ou os dois cantos de uma área dela.</param>
    /// <param name="Screen">De qual tela é a foto, contando de 1.</param>
    /// <param name="Onto">Onde solta o que é arrastado.</param>
    /// <param name="Note">O que vai escrito ao lado de um item mostrado; Shape e Color são o jeito dele.</param>
    /// <param name="Path">Por onde passa um desenho.</param>
    /// <param name="Wait">Se é para esperar a pessoa fazer.</param>
    /// <param name="For">O que vigiar, e em Then o que fazer depois.</param>
    /// <param name="Happened">Se o que se vigia já aconteceu.</param>
    private sealed record RawLine(string Do, int? Ref, string? Name, string? Text, string? App, string? Key, string? Side, int? To, double[]? Goal, int? From,
        double[]? At, int? Screen, MouseClick Button, string? Onto, string? Note, string? Shape, string? Color, double[][]? Path, bool Wait, double? Seconds, string? For, string? Then, bool? Happened, string[]? Names, string[]? Until)
    {
        /// <summary>null quando não é um objeto com esses campos, cada um do seu tipo.</summary>
        public static RawLine? Read(string command)
        {
            try
            {
                using var json = JsonDocument.Parse(command);
                var line = json.RootElement;
                JsonElement? Field(string name) => line.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;
                var to = Field("to");
                var target = to?.ValueKind;
                if (Field("do")?.GetString() is not { } kind) return null;
                bool isDouble = Field("double")?.GetBoolean() ?? false, isRight = Field("right")?.GetBoolean() ?? false;
                return new(kind, Number(Field("ref")), Field("name")?.GetString(), Field("text")?.GetString(),
                    Field("app")?.GetString(), Field("key")?.GetString(), target == JsonValueKind.String ? to?.GetString() : null,
                    target is JsonValueKind.String or JsonValueKind.Array ? null : Number(to), target == JsonValueKind.Array ? Numbers(to) : null, Number(Field("from")),
                    Numbers(Field("at")), Number(Field("screen")), isRight || kind == "right" ? MouseClick.Right : isDouble || kind == "double" ? MouseClick.Double : MouseClick.Single, Field("onto")?.GetString(),
                    Field("note")?.GetString(), Field("shape")?.GetString(), Field("color")?.GetString(),
                    Field("path") is { } path ? [.. path.EnumerateArray().Select(point => Numbers(point) ?? [])] : null, Field("wait")?.GetBoolean() ?? false,
                    Field("seconds")?.GetDouble(), Field("for")?.GetString(), Field("then")?.GetString(), Field("happened")?.GetBoolean(),
                    Texts(Field("names")), Field("until") is { ValueKind: JsonValueKind.String } text ? [text.GetString()!] : Texts(Field("until")));
            }
            // InvalidOperationException: um campo de outro tipo, ou meio emoji no texto.
            catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException) { return null; }
        }

        /// <summary>Um inteiro, mesmo escrito como 12.0.</summary>
        private static int? Number(JsonElement? value)
        {
            if (value is not { } number) return null;
            if (number.TryGetInt32(out var whole)) return whole;
            var real = number.GetDouble();
            return real == (int)real ? (int)real : throw new FormatException();
        }

        private static double[]? Numbers(JsonElement? value) => value is { } list ? [.. list.EnumerateArray().Select(number => number.GetDouble())] : null;

        private static string[]? Texts(JsonElement? value) => value is { } list ? [.. list.EnumerateArray().Select(text => text.GetString() ?? throw new FormatException())] : null;

        private static readonly HashSet<string> Adding = ["acrescentar", "add", "adicionar", "aumentar", "incrementar", "increase", "mais", "more", "plus", "somar"];
        private static readonly HashSet<string> Removing = ["decrease", "diminuir", "less", "menos", "minus", "reduzir", "remove", "remover", "retirar", "tirar"];
        private const int Nearby = 2;

        public RawLine CountingOnAButton(IReadOnlyList<ScreenElement> elements)
        {
            if (Count is not var (number, goal)) return this;
            var item = TargetMatcher.Corrected(number, Name ?? "", elements);
            var place = Enumerable.Range(0, elements.Count).Where(index => elements[index].Ref == item).DefaultIfEmpty(-1).First();
            if (place < 0 || elements[place].Role != "text") return this;
            var isAdding = goal > From;
            string[] signs = isAdding ? ["+", "＋"] : ["-", "−", "–"];
            var button = Enumerable.Range(0, elements.Count).Where(index => Math.Abs(index - place) <= Nearby).OrderBy(index => Math.Abs(index - place)).Select(index => elements[index])
                .FirstOrDefault(near => near is { Role: "button", IsEnabled: true } && (signs.Contains(near.Label.Trim()) || Words(near.Label) is [var verb, ..] && (isAdding ? Adding : Removing).Contains(verb)));
            return button is null ? this : this with { Ref = button.Ref, Name = button.Label };
        }

        /// <summary>Quem faz a conta é o app: o modelo rápido errava de 1 para 2.</summary>
        public long Times => Do == "click" && From is { } from && To is { } to ? Math.Abs((long)to - from) : 1;

        public (int Ref, int Value)? Count => Do == "click" && From is not null && Ref is { } item && To is { } value ? (item, value) : null;

        /// <summary>Sem número nem ponto, o item é achado pelo nome na tela que estiver aberta. Só para o clique simples, uma vez.</summary>
        private string? ItemName => Ref is null && At is null && From is null && Button == MouseClick.Single && !string.IsNullOrWhiteSpace(Name) ? Name : null;

        private ScrollDirection? Direction => Side switch
        {
            "up" => ScrollDirection.Up,
            "down" => ScrollDirection.Down,
            "left" => ScrollDirection.Left,
            "right" => ScrollDirection.Right,
            _ => null,
        };

        private Ink Colour => Named(Color, Ink.Orange);
        private Mark Style => new(Note ?? "", Named(Shape, MarkShape.Box), Colour);

        /// <summary>Um nome que não existe vale como o de costume. Só o nome: "3" também seria lido como um deles.</summary>
        private static T Named<T>(string? name, T usual) where T : struct, Enum =>
            Enum.GetValues<T>().Cast<T?>().FirstOrDefault(value => value.ToString()!.ToLowerInvariant() == name) ?? usual;

        /// <summary>null se algum ponto cair fora da foto: um desenho pela metade diria outra coisa.</summary>
        private Sketch? SketchOn(IReadOnlyList<ScreenPhoto> photos)
        {
            var number = (Screen ?? 1) - 1;
            if (Path is null || number < 0 || number >= photos.Count) return null;
            var places = Path.Select(point => point is [var x, var y] ? photos[number].PlaceOf(x, y) : null).OfType<Place>().ToArray();
            return places.Length == Path.Length ? Sketch.Of(Named(Shape, SketchShape.Line), places, Colour, Note ?? "") : null;
        }

        private Spot? SpotAt(string? name, double[]? at, IReadOnlyList<ScreenPhoto> photos)
        {
            var number = (Screen ?? 1) - 1;
            if (at is not { Length: 2 or 4 } || number < 0 || number >= photos.Count) return null;
            if (photos[number].PlaceOf(at[0], at[1]) is not { } start || photos[number].PlaceOf(at[^2], at[^1]) is not { } end) return null;
            return new(name ?? "", new(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y)), Button);
        }

        private string? Written(IReadOnlyList<ScreenElement> elements, int? target, SaidValues said)
        {
            var field = elements.FirstOrDefault(element => element.Ref == target)?.Label ?? Name ?? "";
            return Text is null ? null : ReflexParser.Capitalized(said.AsSaid(Text, field), Words(field));
        }

        public PlanLine? PlanLine(IReadOnlyList<ScreenElement> elements, IReadOnlyList<ScreenPhoto> photos, SaidValues said)
        {
            int? target = Ref is { } number ? TargetMatcher.Corrected(number, Name ?? "", elements) : null;
            Step? step = (Do, target) switch
            {
                ("open", _) when App is not null => new Step.OpenApp(App),
                ("click" or "double" or "right", { } item) => new Step.ClickRef(item, Button),
                ("click" or "double" or "right", _) when SpotAt(Name, At, photos) is { } spot => new Step.ClickAt(spot),
                ("click", _) when ItemName is { } name => new Step.Click(name),
                ("show", { } item) => new Step.PointRef(item, Style),
                ("show", _) when SpotAt(Name, At, photos) is { } spot => new Step.PointAt(spot, Style),
                ("draw", _) when SketchOn(photos) is { } sketch => new Step.Draw(sketch),
                ("clear", _) => new Step.Clear(),
                ("drag", _) when SpotAt(Name, At, photos) is { } thing && SpotAt(Onto, Goal, photos) is { } goal => new Step.Drag(thing, goal),
                ("fill", { } item) when Written(elements, target, said) is { } text => new Step.Fill(item, text),
                ("fill", _) when Written(elements, target, said) is { } text && ItemName is { } name => new Step.FillField(name, text, true),
                ("type", _) when Text is not null => new Step.Type(Text),
                ("key", _) when Key is not null => new Step.Key(Key),
                ("scroll", _) when Until is null && Direction is { } side => new Step.Scroll(side),
                _ => null,
            };
            if (step is not null) return Do == "show" && Wait ? new PlanLine.YourTurn(step) : new PlanLine.Step(step);
            return Do switch
            {
                "zoom" when At is { Length: 4 } && SpotAt("", At, photos) is { Area: { IsEmpty: false } area } => new PlanLine.Zoom(area),
                "film" => new PlanLine.Film(new(Seconds ?? 3, Math.Max(0, (Screen ?? 1) - 1))),
                "watch" when !string.IsNullOrWhiteSpace(For) => new PlanLine.Watch(new(For, Then ?? "")),
                "check" when Happened is { } hasHappened => hasHappened ? new PlanLine.Done(Text ?? "") : new PlanLine.Ignore(),
                "look" => new PlanLine.Look(),
                "scroll" when Direction is { } side && Until is ["end"] => new PlanLine.Seek(side, []),
                "scroll" when Direction is { } side && Until?.Where(text => Words(text).Length > 0).ToArray() is { Length: > 0 } texts => new PlanLine.Seek(side, texts),
                "tour" when Names is { Length: > 1 } && Names.All(name => Words(name).Length > 0) => new PlanLine.Tour(Names),
                "see" => new PlanLine.See(),
                "note" when Text is not null => new PlanLine.Note(Text),
                "ignore" => new PlanLine.Ignore(),
                "ask" when Text is not null => new PlanLine.Ask(Text),
                "done" => new PlanLine.Done(Text ?? ""),
                _ => null,
            };
        }
    }
}
