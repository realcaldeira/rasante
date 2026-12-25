using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rasante.Core;

public readonly record struct TokenUsage(int Input = 0, int Output = 0, int CacheRead = 0, int CacheWrite = 0)
{
    internal int Prompt => Input + CacheRead + CacheWrite;
}

public sealed record ModelCall(string Model, double? FirstToken = null, double Total = 0, TokenUsage Usage = default, bool? IsInPlan = null)
{
    private const int LongPrompt = 100_000;

    public double? Cost => IsInPlan == true ? 0 : CostOf(Usage, Model);

    internal static double? CostOf(TokenUsage usage, string model)
    {
        (double Input, double Output, double CacheRead, double CacheWrite)? prices = model switch
        {
            "claude-haiku-5-5" => usage.Prompt > LongPrompt ? (0.5, 2.5, 0.05, 0.625) : (0.1, 0.5, 0.01, 0.125),
            "claude-sonnet-5-5" or "claude-sonnet-5-6" => (2, 10, 0.1, 2.5),
            "claude-opus-5-6" => (4, 20, 0.2, 5),
            "gpt-6-luna" => (0.1, 0.5, 0.01, 0.1),
            "gpt-6.1-terra" => (1, 5, 0.05, 1),
            "gpt-6.2-sol" => (2, 10, 0.1, 2),
            "gpt-6.3-astra" => (8, 40, 0.4, 8),
            "gemini-3.5-flash-lite" => (0.3, 2.5, 0.03, 0.3),
            "gemini-3.6-flash" or "gemini-3.8-flash" => (1.5, 7.5, 0.15, 1.5),
            _ => null,
        };
        return prices is { } price
            ? (usage.Input * price.Input + usage.Output * price.Output + usage.CacheRead * price.CacheRead + usage.CacheWrite * price.CacheWrite) / 1_000_000 : null;
    }
}

public enum MeasureMode { Voice, Text }

public enum MeasureKind { Local, Model, Visual, Complex }

public enum MeasureStage { Screen, Photo, Plan, Aim, Act, Confirm, Settle }

public readonly record struct Spent(int Times = 0, double Total = 0);

public sealed record Measure
{
    private const int ManyRounds = 3, ManyActions = 5;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        IgnoreReadOnlyProperties = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public required string Id { get; init; }
    public required DateTime Date { get; init; }
    public required string Build { get; init; }
    public required string Platform { get; init; }
    public required MeasureMode Mode { get; init; }
    public required string Outcome { get; init; }
    public required double Total { get; init; }
    public double? FirstPartial { get; init; }
    public double? FirstStep { get; init; }
    public double? FirstAction { get; init; }
    public required IReadOnlyList<double> Gaps { get; init; }
    public required IReadOnlyDictionary<string, Spent> Stages { get; init; }
    public required int Rounds { get; init; }
    public required int Images { get; init; }
    public required int Actions { get; init; }
    public required int Failures { get; init; }
    public required int Unseen { get; init; }
    public required IReadOnlyList<ModelCall> Calls { get; init; }
    public required double Cpu { get; init; }
    public required double Memory { get; init; }
    public double? Energy { get; init; }

    public MeasureKind Kind =>
        Rounds >= ManyRounds || Rounds > 0 && Actions >= ManyActions ? MeasureKind.Complex
        : Images > 0 ? MeasureKind.Visual
        : Rounds > 0 ? MeasureKind.Model : MeasureKind.Local;
    public bool IsDone => Outcome == "done";
    public bool IsRecovered => IsDone && Failures + Unseen > 0;
    public int ScreenReads => SpentOn(MeasureStage.Screen)?.Times ?? 0;
    public double Cost => Calls.Sum(call => call.Cost ?? 0);
    public (int Input, int Output) Tokens => (Calls.Sum(call => call.Usage.Prompt), Calls.Sum(call => call.Usage.Output));

    public string Line => JsonSerializer.Serialize(this, Json);

    public static Measure Read(string line) => JsonSerializer.Deserialize<Measure>(line, Json) ?? throw new JsonException();

    internal Spent? SpentOn(MeasureStage stage) => Stages.TryGetValue(NameOf(stage), out var spent) ? spent : null;

    internal static string NameOf(MeasureStage stage) => JsonNamingPolicy.CamelCase.ConvertName(stage.ToString());
}

public sealed class Trace(MeasureMode mode)
{
    private static readonly AsyncLocal<Trace?> Running = new();
    private static readonly string Build = Environment.ProcessPath is { } program && File.Exists(program)
        ? File.GetLastWriteTimeUtc(program).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) : "?";

    private readonly Lock guard = new();
    private readonly string id = Guid.NewGuid().ToString();
    private readonly double cpuBefore = Use().Cpu;
    private readonly List<TimeSpan> acted = [];
    private readonly Dictionary<string, Spent> stages = [];
    private readonly List<ModelCall> calls = [];
    private TimeSpan? began;
    private TimeSpan? firstPartial;
    private TimeSpan? firstStep;
    private int rounds;
    private int images;
    private int failures;
    private int unseen;

    public static Trace? Current => Running.Value;

    public static T With<T>(Trace? trace, Func<T> work)
    {
        var before = Running.Value;
        Running.Value = trace;
        try { return work(); }
        finally { Running.Value = before; }
    }

    public static async Task<T> Timing<T>(MeasureStage stage, Func<Task<T>> work)
    {
        if (Current is not { } trace) return await work();
        var start = Clock.Now;
        try { return await work(); }
        finally { trace.Spend(stage, Clock.Now - start); }
    }

    public void Begin(TimeSpan silence = default) { lock (guard) began = Clock.Now - silence; }

    internal void Heard() { lock (guard) firstPartial ??= Clock.Now; }

    internal void Planned() { lock (guard) firstStep ??= Clock.Now; }

    internal void Asked(int photos)
    {
        lock (guard)
        {
            rounds++;
            images += photos;
        }
    }

    internal int Open(ModelCall call)
    {
        lock (guard)
        {
            calls.Add(call);
            return calls.Count - 1;
        }
    }

    internal void Update(int place, ModelCall call) { lock (guard) calls[place] = call; }

    public void Acted() { lock (guard) acted.Add(Clock.Now); }

    internal void Stumbled(bool isUnseen)
    {
        lock (guard)
        {
            if (isUnseen) unseen++; else failures++;
        }
    }

    internal void Spend(MeasureStage stage, TimeSpan time)
    {
        lock (guard)
        {
            var name = Measure.NameOf(stage);
            var spent = stages.GetValueOrDefault(name);
            stages[name] = new(spent.Times + 1, spent.Total + time.TotalMilliseconds);
        }
    }

    public Measure Finish(Outcome outcome)
    {
        var end = Clock.Now;
        var (cpu, memory) = Use();
        lock (guard)
        {
            var start = began ?? end;
            double? Since(TimeSpan? time) => time is { } moment ? (moment - start).TotalMilliseconds : null;
            var now = DateTime.UtcNow;
            return new()
            {
                Id = id, Date = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)), Build = Build, Platform = RuntimeInformation.OSDescription, Mode = mode,
                Outcome = outcome.Kind, Total = (end - start).TotalMilliseconds, FirstPartial = Since(firstPartial), FirstStep = Since(firstStep),
                FirstAction = acted.Count == 0 ? null : Since(acted[0]), Gaps = [.. acted.Skip(1).Zip(acted, (next, last) => (next - last).TotalMilliseconds)],
                Stages = new Dictionary<string, Spent>(stages), Rounds = rounds, Images = images, Actions = acted.Count, Failures = failures, Unseen = unseen,
                Calls = [.. calls], Cpu = cpu - cpuBefore, Memory = memory,
            };
        }
    }

    private static (double Cpu, double Memory) Use()
    {
        using var process = Process.GetCurrentProcess();
        return (process.TotalProcessorTime.TotalMilliseconds, process.WorkingSet64 / 1_048_576.0);
    }
}

internal sealed class MeasuredHands : IHands
{
    private readonly IHands hands;

    private MeasuredHands(IHands hands) => this.hands = hands;

    public static MeasuredHands Of(IHands hands) => hands as MeasuredHands ?? new(hands);

    public Task<string> FrontmostAppId() => hands.FrontmostAppId();
    public Task<string> WindowTitle() => hands.WindowTitle();
    public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Trace.Timing(MeasureStage.Screen, () => hands.Snapshot(cancel));
    public Task<Snapshot?> Peek(CancellationToken cancel = default) => Trace.Timing(MeasureStage.Screen, () => hands.Peek(cancel));
    public Task<bool> CanSee() => hands.CanSee();
    public Task AllowSight() => hands.AllowSight();
    public Task<IReadOnlyList<ScreenPhoto>> Look(CancellationToken cancel = default) => Trace.Timing(MeasureStage.Photo, () => hands.Look(cancel));
    public Task<ScreenPhoto> LookAt(Area area, CancellationToken cancel = default) => Trace.Timing(MeasureStage.Photo, () => hands.LookAt(area, cancel));
    public Task<ScreenPhoto> LookAround(Place mouse, CancellationToken cancel = default) => Trace.Timing(MeasureStage.Photo, () => hands.LookAround(mouse, cancel));
    public Task<(Spot Spot, ScreenPhoto? Region)> Inspect(Spot spot, CancellationToken cancel = default) => hands.Inspect(spot, cancel);
    public Task<IReadOnlyList<PaintedItem>> Painted(IReadOnlyList<int> refs, CancellationToken cancel = default) => Trace.Timing(MeasureStage.Photo, () => hands.Painted(refs, cancel));
    public Task<IReadOnlyList<Area>> Shapes(ShapeName name, CancellationToken cancel = default) => Trace.Timing(MeasureStage.Photo, () => hands.Shapes(name, cancel));
    public Task<Pointer?> Pointer() => hands.Pointer();
    public Task<IReadOnlyList<Sketch>> Drawings() => hands.Drawings();
    public Task<string> NameAt(Place place) => hands.NameAt(place);
    public Task<int?> Chase(Chase chase, Func<ChaseSignal> signal, Func<string, bool> mayClick, CancellationToken cancel = default) =>
        hands.Chase(chase, signal, mayClick, cancel);

    public Task Perform(HandAction action, CancellationToken cancel = default) =>
        action is HandAction.Clear or HandAction.Flag or HandAction.Unflag ? hands.Perform(action, cancel) : Measured(() => hands.Perform(action, cancel));
    public Task PlaceWindow(WindowPlacement placement, CancellationToken cancel = default) => Measured(() => hands.PlaceWindow(placement, cancel));

    private static async Task Measured(Func<Task> work)
    {
        var trace = Trace.Current;
        try
        {
            await work();
            trace?.Acted();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            trace?.Stumbled(isUnseen: error is UnexpectedValueException);
            throw;
        }
    }
}

internal sealed class MeasuredBrain : IBrain
{
    private readonly IBrain brain;

    private MeasuredBrain(IBrain brain) => this.brain = brain;

    public static MeasuredBrain Of(IBrain brain) => brain as MeasuredBrain ?? new(brain);

    public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
    {
        if (Trace.Current is not { } trace) return brain.Plan(request, cancel);
        var start = Clock.Now;
        var lines = brain.Plan(request, cancel);
        trace.Asked(request.Photos.Count);
        return EagerStream.Start<PlanLine>(async (deliver, stop) =>
        {
            var isFirst = true;
            await foreach (var line in lines.WithCancellation(stop))
            {
                if (line is not PlanLine.Sight)
                {
                    if (isFirst) trace.Spend(MeasureStage.Plan, Clock.Now - start);
                    isFirst = false;
                }
                if (line is PlanLine.Step) trace.Planned();
                deliver(line);
            }
        }, cancel);
    }
}
