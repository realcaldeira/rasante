using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rasante.Core;

namespace Rasante.App;

/// <summary>O que você escolheu nos ajustes. Vale na hora, sem reabrir o app.</summary>
public sealed class Preferences
{
    private readonly string path;
    private volatile bool listens, showsCursor, showsCaptions, showsTag, needsName, seesScreen, knowsPlanUse;
    private volatile Pace pace;
    private volatile Language language;
    private volatile Provider provider;
    private volatile IReadOnlyDictionary<Provider, string> models;
    private volatile IReadOnlyList<Routine> routines;
    private volatile IReadOnlyList<LabelCorrection> corrections;

    /// <summary>Depois de cada mudança, na thread de quem mudou.</summary>
    public event Action? Changed;

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rasante", "ajustes.json");

    public Preferences(string? path = null)
    {
        this.path = path ?? DefaultPath;
        var saved = Read(this.path);
        bool Flag(string key, bool usual) => saved?[key] is JsonValue value && value.TryGetValue(out bool flag) ? flag : usual;
        listens = Flag("listens", true);
        showsCursor = Flag("showsCursor", true);
        showsCaptions = Flag("showsCaptions", true);
        showsTag = Flag("showsTag", true);
        needsName = Flag("needsName", false);
        seesScreen = Flag("seesScreen", false);
        pace = Named(TextOf(saved?["pace"]));
        language = Languages.Named(TextOf(saved?["language"]));
        provider = Providers.All.FirstOrDefault(each => each.Name == TextOf(saved?["provider"]));
        knowsPlanUse = Flag("knowsPlanUse", false);
        models = Providers.All.Select(each => (Provider: each, Model: TextOf((saved?["models"] as JsonObject)?[each.Name]))).Where(each => each.Model is not null).ToDictionary(each => each.Provider, each => each.Model!);
        routines = ListOf(saved?["routines"], RoutineOf);
        corrections = ListOf(saved?["corrections"], CorrectionOf);
    }

    public bool Listens { get => listens; set { listens = value; Save(); } }
    public bool ShowsCursor { get => showsCursor; set { showsCursor = value; Save(); } }
    public bool ShowsCaptions { get => showsCaptions; set { showsCaptions = value; Save(); } }
    /// <summary>A etiqueta "Ouvindo", no topo da tela.</summary>
    public bool ShowsTag { get => showsTag; set { showsTag = value; Save(); } }
    /// <summary>Desligado de fábrica: é só ir falando.</summary>
    public bool NeedsName { get => needsName; set { needsName = value; Save(); } }
    /// <summary>Desligado de fábrica: uma foto da tela só vai para a IA depois do seu sim.</summary>
    public bool SeesScreen { get => seesScreen; set { seesScreen = value; Save(); } }
    public Pace Pace { get => pace; set { pace = value; Save(); } }
    public Language Language { get => language; set { language = value; Save(); } }
    public bool KnowsPlanUse { get => knowsPlanUse; set { knowsPlanUse = value; Save(); } }
    public ModelChoice Choice
    {
        get => ChoiceOf(provider);
        set
        {
            Dictionary<Provider, string> next = new(models);
            next.Remove(value.Provider);
            if (value.Model is { } model) next[value.Provider] = model.Id;
            (provider, models) = (value.Provider, next);
            Save();
        }
    }
    public ModelChoice ChoiceOf(Provider provider) => new(provider, models.GetValueOrDefault(provider));
    public IReadOnlyList<Routine> Routines { get => routines; set { routines = value; Save(); } }
    public IReadOnlyList<LabelCorrection> Corrections { get => corrections; set { corrections = value; Save(); } }

    private static Pace Named(string? name) => name switch { "relaxed" => Pace.Relaxed, "calm" => Pace.Calm, _ => Pace.Quick };
    private static string Name(Pace pace) => pace switch { Pace.Relaxed => "relaxed", Pace.Calm => "calm", _ => "quick" };

    private static string? TextOf(JsonNode? saved) => saved is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static T[] ListOf<T>(JsonNode? saved, Func<JsonObject, T?> read) where T : class =>
        saved is JsonArray all ? [.. all.OfType<JsonObject>().Select(read).OfType<T>()] : [];

    private static Routine? RoutineOf(JsonObject saved) =>
        TextOf(saved["name"]) is { } name && saved["commands"] is JsonArray commands && commands.All(command => TextOf(command) is not null)
            ? new(name, commands.Select(TextOf).OfType<string>()) : null;

    private static LabelCorrection? CorrectionOf(JsonObject saved) =>
        TextOf(saved["app"]) is { } app && TextOf(saved["spoken"]) is { } spoken && TextOf(saved["label"]) is { } label ? new(app, spoken, label) : null;

    private static JsonArray ArrayOf<T>(IEnumerable<T> all, Func<T, JsonNode?> write) => new([.. all.Select(write)]);

    /// <summary>Um arquivo estragado vale como nenhum: o app abre com os ajustes de fábrica.</summary>
    private static JsonObject? Read(string path)
    {
        try { return JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { AllowDuplicateProperties = false }) as JsonObject; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return null; }
    }

    /// <summary>Escreve ao lado e troca de uma vez: se a luz cair no meio, fica o arquivo antigo inteiro.</summary>
    private void Save()
    {
        JsonObject all = new()
        {
            ["listens"] = listens, ["showsCursor"] = showsCursor, ["showsCaptions"] = showsCaptions,
            ["showsTag"] = showsTag, ["needsName"] = needsName, ["seesScreen"] = seesScreen, ["pace"] = Name(pace),
            ["language"] = language.Code, ["provider"] = provider.Name, ["knowsPlanUse"] = knowsPlanUse,
            ["models"] = new JsonObject(models.Select(each => KeyValuePair.Create(each.Key.Name, (JsonNode?)each.Value))),
            ["routines"] = ArrayOf(routines, routine => new JsonObject { ["name"] = routine.Name, ["commands"] = ArrayOf(routine.Commands, command => JsonValue.Create(command)) }),
            ["corrections"] = ArrayOf(corrections, correction => new JsonObject { ["app"] = correction.AppId, ["spoken"] = correction.Spoken, ["label"] = correction.Label }),
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var draft = path + ".novo";
            using (var file = File.Create(draft))
            {
                file.Write(JsonSerializer.SerializeToUtf8Bytes(all, new JsonSerializerOptions { WriteIndented = true }));
                file.Flush(flushToDisk: true);
            }
            File.Move(draft, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Sem conseguir gravar, a escolha vale até o app fechar.
            Log.Sink?.Invoke("ajustes", $"não gravou: {error.GetType().Name}");
        }
        Changed?.Invoke();
    }
}
