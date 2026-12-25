using System.Runtime.InteropServices;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Rasante.App;
using Rasante.Core;
using Spot = Rasante.App.Spot;

var failures = 0; var count = 0;
void Check(string what, bool isRight) { count++; if (!isRight) { failures++; Console.WriteLine("FALHOU: " + what); } }
void Same<T>(string what, T got, T wanted) => Check($"{what}: veio {got}, era para ser {wanted}", EqualityComparer<T>.Default.Equals(got, wanted));
void Near(string what, double got, double wanted, double slack = 1e-6) => Check($"{what}: veio {got}, era para ser {wanted}", Math.Abs(got - wanted) <= slack);

// Telas e DPI
ScreenInfo plain = new(new(0, 0, 1920, 1080), new(0, 0, 1920, 1032), 1);
ScreenInfo left = new(new(-2560, -200, 2560, 1440), new(-2560, -200, 2560, 1368), 1.5);
Same("sala a 100%", plain.Room, new Area(0, 0, 1920, 1032));
Near("sala a 150%, largura", left.Room.Width, 2560 / 1.5);
Near("sala a 150%, altura", left.Room.Height, 912);
Same("canto de cima à esquerda vira o topo da sala", left.ToRoom(new(-2560, -200, 150, 30)), new Area(0, 892, 100, 20));
foreach (var screen in new[] { plain, left, new ScreenInfo(new(1920, 0, 3840, 2160), new(1920, 60, 3840, 2100), 1.75), new ScreenInfo(new(0, 1080, 1366, 768), new(0, 1080, 1366, 728), 1.25) })
    foreach (var area in new[] { new Area(12, 40, 560, 420), new Area(0, 0, 1, 1), new Area(333.4, 77.7, 91.2, 14) })
    {
        var there = screen.ToPixels(area); var back = screen.ToRoom(new(there.X, there.Y, there.Width, there.Height));
        Check($"ida e volta a {screen.Scale}: {area} e {back}", Math.Abs(back.X - area.X) < 1 && Math.Abs(back.Y - area.Y) < 1.01 && Math.Abs(back.Width - area.Width) < 1 && Math.Abs(back.Height - area.Height) < 1);
    }
Same("seta centrada no ponto", left.Around(-1000, 300, 96), new PixelRect(-1072, 228, 144, 144));
Same("seta centrada com lado ímpar", new ScreenInfo(plain.Bounds, plain.WorkArea, 1.25).Around(100, 100, 97), new PixelRect(40, 40, 121, 121));

// O fio na borda
foreach (var screen in new[] { plain, left })
{
    var edges = screen.Bounds.Edges(screen.Pixels(5)).ToArray();
    var thick = screen.Scale == 1 ? 5 : 8;
    Same($"quatro tiras a {screen.Scale}", edges.Length, 4);
    // Cada ponto da borda está em uma tira só, e nenhum do meio está em alguma.
    var painted = edges.Sum(edge => (long)edge.Width * edge.Height);
    Same("área das tiras", painted, (long)screen.Bounds.Width * screen.Bounds.Height - (long)(screen.Bounds.Width - 2 * thick) * (screen.Bounds.Height - 2 * thick));
    Check("as tiras ficam dentro da tela", edges.All(edge => edge.X >= screen.Bounds.X && edge.Y >= screen.Bounds.Y && edge.Right <= screen.Bounds.Right && edge.Bottom <= screen.Bounds.Bottom));
    foreach (var (x, y) in new[] { (screen.Bounds.X, screen.Bounds.Y), (screen.Bounds.Right - 1, screen.Bounds.Y), (screen.Bounds.X, screen.Bounds.Bottom - 1), (screen.Bounds.Right - 1, screen.Bounds.Bottom - 1), (screen.Bounds.X + screen.Bounds.Width / 2, screen.Bounds.Bottom - 1), (screen.Bounds.X, screen.Bounds.Y + screen.Bounds.Height / 2) })
        Same($"uma tira só em {x},{y}", edges.Count(edge => x >= edge.X && x < edge.Right && y >= edge.Y && y < edge.Bottom), 1);
}
Same("algo menor que as duas tiras é todo pintado", new PixelRect(10, 20, 6, 30).Edges(5).Single(), new PixelRect(10, 20, 6, 30));

// O lugar da legenda
var room = plain.Room;
Spot? Find(Area[] texts, double w, double h, Spot? now = null, bool wasInTag = false, bool must = false, Area? target = null) => Spot.Find(Spot.Map(room, texts, target is { } aim ? [aim] : []), room, w, h, now, wasInTag, must);
var empty = Find([], 200, 60);
Same("tela vazia: em cima à direita", empty, new Spot(new(1920 - 12 - 200, 1032 - 12 - 60, 200, 60), Corner.TopRight));
var grown = Find([], 400, 90, empty);
Same("crescer mantém o canto", grown, new Spot(new(1508, 930, 400, 90), Corner.TopRight));
Area topRight = new(1500, 900, 420, 132);
Same("texto em cima à direita: vai para baixo à direita", Find([topRight], 200, 60)?.Corner, Corner.BottomRight);
Same("texto dos dois lados à direita: em cima à esquerda", Find([topRight, new(1500, 0, 420, 200)], 200, 60)?.Corner, Corner.TopLeft);
Same("três cantos tomados: embaixo à esquerda", Find([topRight, new(1500, 0, 420, 200), new(0, 900, 600, 132)], 200, 60)?.Corner, Corner.BottomLeft);
Same("foge do lugar do clique", Find([], 200, 60, target: topRight)?.Corner, Corner.BottomRight);
Same("tela cheia: nenhum lugar", Find([room], 200, 60), null);
Check("tela cheia, mas é uma pergunta: aparece", Find([room], 200, 60, must: true) is not null);
Area[] tight = [new(0, 0, 1920, 900), new(0, 900, 1500, 132)];
Check("num vão apertado cabe só o cartão", Find(tight, 200, 60) is { } small && small.Card.Width == 200);
Same("quem estava no topo só volta com espaço de sobra", Find(tight, 200, 60, wasInTag: true), null);
foreach (var corner in Enum.GetValues<Corner>())
{
    var spot = Spot.In(new(100, 100, 480, 140), corner, 200, 60); var stage = spot.Stage(560, 420, 28);
    bool isRight = corner is Corner.TopRight or Corner.BottomRight, isTop = corner is Corner.TopRight or Corner.TopLeft;
    Near($"{corner}: margem na horizontal", isRight ? stage.MaxX - spot.Card.MaxX : spot.Card.X - stage.X, 28);
    Near($"{corner}: margem na vertical", isTop ? stage.MaxY - spot.Card.MaxY : spot.Card.Y - stage.Y, 28);
}
Random dice = new(7);
for (var round = 0; round < 300; round++)
{
    var texts = Enumerable.Range(0, dice.Next(1, 60)).Select(_ => new Area(dice.Next(0, 1800), dice.Next(0, 1000), dice.Next(20, 500), dice.Next(10, 40))).ToArray();
    if (Find(texts, 300, 90) is { } spot) Check("a legenda não cobre texto", !texts.Any(text => text.Intersects(spot.Card)) && room.Contains(spot.Card));
}

// O texto
Same("fazendo: o passo vai embaixo", Message.From("abre o Edge\nAbrir o Edge…", CaptionKind.Working), new Message("abre o Edge", Look.Working, "Abrir o Edge…"));
Same("a linha da etiqueta é o passo", Message.From("abre o Edge\nAbrir o Edge…", CaptionKind.Working).Line, "Abrir o Edge…");
Same("ouvindo, inteiro", Message.From("abre\no Edge", CaptionKind.Heard).Line, "abre o Edge");
Check("só a pergunta e a caixa precisam de você", new Message("", Look.Question).NeedsYou && new Message("", Look.Writing).NeedsYou && !new Message("").NeedsYou);
var (skipped, words) = Message.Words(string.Join(' ', Enumerable.Range(0, 50)));
Check("frase comprida mostra o fim", skipped == 16 && words.Length == 34 && words[^1] == "49");
Check("frase vazia", Message.Words("") is (0, { Length: 0 }) && Message.From("", CaptionKind.Working).Step is null);

// A etiqueta do topo
double Letters(string text) => text.Length * 7;
Same("cabe inteiro", TagText.Ending("abre o Edge", 320, Letters), "abre o Edge");
Same("some do começo", TagText.Ending("abre o Edge e procura o telefone", 100, Letters), "… o telefone");
Same("uma palavra maior que tudo", TagText.Ending("abre inconstitucionalissimamente", 50, Letters), "… inconstitucionalissimamente");
var parts = TagText.Parts("um recado comprido que não cabe de uma vez só", 100, Letters);
Same("as partes juntas dão o texto", string.Join(' ', parts), "um recado comprido que não cabe de uma vez só");
Check("cada parte cabe", parts.All(part => Letters(part) <= 100) && parts.Count > 2);
Same("recado vazio", TagText.Parts("", 100, Letters).Count, 1);
Same("a primeira parte", TagText.PartAt(TimeSpan.FromSeconds(2.1), 3), 0);
Same("a terceira parte", TagText.PartAt(TimeSpan.FromSeconds(4.5), 3), 2);
Same("volta ao começo", TagText.PartAt(TimeSpan.FromSeconds(6.7), 3), 0);
Same("relógio atrasado", TagText.PartAt(TimeSpan.FromSeconds(-1), 3), 0);
Near("barrinha parada", TagText.BarHeight(1, 0), 3); Near("barrinha cheia", TagText.BarHeight(1, 12), 12); Near("barrinha do lado", TagText.BarHeight(0, 12), 8.4);
Check("barrinhas", TagText.Bars(0) == 0 && TagText.Bars(1) == 12 && TagText.Bars(7) == 12 && TagText.Bars(0.5) == 6);
Near("no meio do topo", TagText.Left(room, 100, 24, [], null), 910);
Area middle = new(800, 1010, 320, 20);
var moved = TagText.Left(room, 100, 24, [middle], null);
Check($"desvia do texto do meio: {moved}", (moved >= 1120 || moved + 100 <= 800) && Math.Abs(moved - 910) <= 224);
Near("fica onde está se já está livre", TagText.Left(room, 100, 24, [middle], 1300), 1300);
Near("sem vão nenhum, no meio", TagText.Left(room, 100, 24, [new(0, 1000, 1920, 32)], 300), 910);
Near("texto longe do topo não conta", TagText.Left(room, 100, 24, [new(0, 0, 1920, 1000)], null), 910);

// Movimento
Same("a ponta da seta é o ponto", Motion.ArrowAt(50, 60, 1, 1, 0)[0], (50.0, 60.0));
var turned = Motion.ArrowAt(0, 0, 1, 1, Math.PI / 2)[1]; Near("girar 90° leva o que está embaixo para a esquerda", turned.X, -32); Near("e zera a altura", turned.Y, 0);
Check("a seta em voo cabe no quadro com folga", Enumerable.Range(0, 200).All(at => Motion.FlyingArrow(at * 0.1).All(point => point.X is > -4 and < 30 && point.Y is > -4 and < 30)));
Same("já está no ponto: sem voo", Motion.Glide(1), TimeSpan.Zero);
Near("voo curto", Motion.Glide(30).TotalSeconds, 0.1); Near("voo médio", Motion.Glide(750).TotalSeconds, 0.15); Near("voo comprido", Motion.Glide(9000).TotalSeconds, 0.2);
Flight sea = new(); sea.Step(0, false, 0, isInstant: true); var still = sea.Arrow(540);
Near("desligado, o sol fica debaixo da água", sea.Sun(540).Y, 200); Check("desligado, a cena está parada", sea.IsSettled(false)); Same("desligado, sem rastro", sea.Trail(540).Sum(point => point.Strength), 0.0);
Near("desligado, a seta voa baixo", (Wave.Near.At(244, 0, 0) + Wave.Near.At(296, 0, 0)) / 2 - still.Arrow[0].Y, 12); Check("o reflexo fica embaixo da seta", still.Reflection[0].Y > still.Arrow[0].Y);
for (var frame = 1; frame <= 180; frame++) sea.Step(frame / 60.0, true, 1, isInstant: false);
Check("ligado, o sol nasce em até três segundos", sea.Awake > 0.99 && sea.Sun(540).Y < 136 && sea.IsSettled(true)); Check("a voz levanta a água", sea.Swell > 0.99);
Check("o rastro vai sumindo", sea.Trail(540).Zip(sea.Trail(540).Skip(1)).All(pair => pair.First.Strength > pair.Second.Strength && pair.First.Weight > pair.Second.Weight));
foreach (var wave in new[] { Wave.Far, Wave.Middle, Wave.Near }) Check("a onda cabe na cena", sea.Water(wave, 540)[1..^1].All(point => point.Y is > 120 and < 190));
sea.Pointer = 5; for (var frame = 181; frame <= 420; frame++) sea.Step(frame / 60.0, true, 0, isInstant: false);
Near("a seta segue o mouse sem sair da cena", sea.Place, 0.86, 1e-3); Check("em silêncio, a água acalma", sea.Swell < 0.01);
sea.Sink(); Near("a janela aberta começa com o sol nascendo", sea.Sun(540).Y, 200);
Flight paused = new(); paused.Step(0, true, 0, false); paused.Step(3600, true, 0, false); Check("uma pausa comprida não faz a cena saltar", paused.Phase < 0.06);
foreach (var isBack in new[] { true, false }) Check("a maré da legenda fica no pé do cartão", Enumerable.Range(0, 600).All(at => Motion.Tide(at, at * 0.1, at % 2, isBack) is > 0 and < 26));
Same("o respingo sai de perto da ponta", Motion.Splash(0).From, 21.0); Near("vai até a borda da janela", Motion.Splash(1).To, 41); Near("e some", Motion.Splash(1).Strength, 0);
Check("cada raio anda sempre para fora", Enumerable.Range(0, 99).All(at => Motion.Splash(at / 100.0) is var one && Motion.Splash((at + 1) / 100.0) is var next && next.From >= one.From && next.To >= one.To && one.To >= one.From));
(double, double)[] tick = [(0, 0), (3, 4), (3, 14)];
Same("o traço ainda não começou", Motion.Part(tick, 0).Length, 1); Near("um terço do traço", Motion.Part(tick, 1 / 3.0)[^1].Y, 4); Same("dois terços do traço", Motion.Part(tick, 2 / 3.0)[^1], (3.0, 9.0)); Same("o traço inteiro", Motion.Part(tick, 1)[^1], (3.0, 14.0));

// Voz
VoiceLevel voice = new(); voice.Hear(-24); Near("voz alta", voice.Current, 1); voice.Hear(double.NegativeInfinity); Near("desce aos poucos", voice.Current, 0.93);
voice.Set(0); voice.Hear(double.NaN); Near("NaN não estraga", voice.Current, 0); voice.Hear(-41); Near("voz média", voice.Current, 0.5);

// Estado
ListeningState on = new(true, MicrophoneStatus.Hearing);
Check("ouvindo", on.IsHearing && on.Headline == "Ouvindo"); Same("dica", on.Tip([]), "Rasante: Ouvindo. Clique para desligar a escuta.");
Same("desligado", default(ListeningState).Headline, "Desligado"); Same("dica desligado", default(ListeningState).Tip([]), "Rasante: Desligado. Clique para ligar a escuta.");
Same("abrindo", new ListeningState(true).Headline, "Abrindo o microfone");
Check("sem permissão ganha de tudo", (on with { IsMicrophoneDenied = true }) is { IsHearing: false, Headline: "Falta uma permissão" });
Check("baixando", (on with { Download = 0 }) is { IsHearing: false, Headline: "Preparando" }); Check("não baixou", (on with { DownloadProblem = "x" }) is { IsHearing: false, Headline: "Falta baixar a voz" });
Same("linha do download", ListeningState.DownloadLine(0.42), "Baixando o reconhecimento de voz… 42%"); Same("quase", ListeningState.DownloadLine(0.9999), "Baixando o reconhecimento de voz… 99%");
foreach (var isOn in new[] { true, false }) foreach (var mic in new MicrophoneStatus?[] { null, MicrophoneStatus.Opening, MicrophoneStatus.Hearing, MicrophoneStatus.Missing, MicrophoneStatus.Silent })
    Check("a dica cabe nos 127 caracteres do Windows", new ListeningState(isOn, mic).Tip([]).Length <= 127);

Languages.Current = Language.English;
Same("ouvindo, em inglês", on.Headline, "Listening"); Same("dica em inglês", on.Tip([]), "Rasante: Listening. Click to turn listening off.");
Same("dica desligada em inglês", default(ListeningState).Tip([]), "Rasante: Off. Click to turn listening on.");
Same("dica de olho em inglês", on.Tip(["the download is done"]), "Rasante: Listening. Watching: the download is done. Click to turn listening off.");
Same("linha do download em inglês", ListeningState.DownloadLine(0.42), "Downloading speech recognition… 42%");
Same("modelo em inglês", ModelMenu.Title(new(Provider.Claude, "claude-haiku-5-5"), isDetailed: true), "Haiku 5.5, the fastest and cheapest");
Same("automático em inglês", ModelMenu.Title(new(Provider.Claude), isDetailed: true), "Automatic (recommended)");
foreach (var isOn in new[] { true, false }) foreach (var mic in new MicrophoneStatus?[] { null, MicrophoneStatus.Opening, MicrophoneStatus.Hearing, MicrophoneStatus.Missing, MicrophoneStatus.Silent })
    Check("a dica em inglês cabe nos 127 caracteres do Windows", new ListeningState(isOn, mic).Tip([new('x', 200)]) is { Length: <= 127 } tip && !tip.Contains("Clique") && tip.Contains("Watching: x"));
Languages.Current = Language.Portuguese;
Same("de volta ao português", on.Headline, "Ouvindo"); Same("modelo em português", ModelMenu.Title(new(Provider.Claude, "claude-haiku-5-5"), isDetailed: true), "Haiku 5.5, o mais rápido e barato");
Same("dica de olho", on.Tip(["o download terminar"]), "Rasante: Ouvindo. De olho: o download terminar. Clique para desligar a escuta.");

// Ajustes
var folder = Path.Combine(Path.GetTempPath(), "rasante-prova-" + Guid.NewGuid().ToString("N")); var file = Path.Combine(folder, "Rasante", "ajustes.json");
Preferences first = new(file);
Check("de fábrica", first is { Listens: true, ShowsCursor: true, ShowsCaptions: true, ShowsTag: true, NeedsName: false, SeesScreen: false, Pace: Pace.Quick } && !File.Exists(file));
var changes = 0; first.Changed += () => changes++;
first.NeedsName = true; first.Pace = Pace.Calm; first.ShowsCursor = false; first.SeesScreen = true;
Same("avisa a cada mudança", changes, 4);
Check("volta como foi gravado", new Preferences(file) is { Listens: true, ShowsCursor: false, NeedsName: true, SeesScreen: true, Pace: Pace.Calm });
Same("não sobra rascunho", Directory.GetFiles(Path.GetDirectoryName(file)!).Length, 1);
File.WriteAllText(file, "{\"listens\": false, \"pace\": 3, \"needsName\": \"sim\", \"novo\": []}");
Check("campo errado vale o de fábrica, sem perder os outros", new Preferences(file) is { Listens: false, NeedsName: false, Pace: Pace.Quick });
foreach (var broken in new[] { "", "{", "[]", "null", "\0\0\0", "{\"listens\": false, \"listens\": false}" }) { File.WriteAllText(file, broken); Check($"arquivo estragado: {broken}", new Preferences(file) is { Listens: true, Pace: Pace.Quick }); }
new Preferences(Path.Combine(file, "dentro-de-um-arquivo.json")) { Listens = false }.ToString(); Check("sem poder gravar não quebra", true);

File.WriteAllText(file, "{\"seesScreen\": true}");
ReflexParser reader = new(["Edge"]);
Preferences chosen = new(file); LocalCommands commands = new(chosen);
Routine morning = new("Manhã", ["Abre o Edge", "janela à esquerda", "rola para baixo"]);
LabelCorrection forward = new("loja", "avança", "Continuar"), elsewhere = new("agenda", "avança", "Seguir");
commands.Remember("Abre o Edge");
Check("salva a rotina aprovada", commands.Add(morning, reader));
Check("o mesmo nome não entra duas vezes", !commands.Add(new("  manha ", ["rola para baixo"]), reader));
Check("ditado não entra numa rotina", !commands.Add(new("Outra", ["digita segredo"]), reader));
Check("salva a correção, e a de outro app também", commands.Add(forward) && commands.Add(elsewhere));
foreach (var (why, wrong) in new (string, LabelCorrection)[]
{
    ("repetida", new("loja", "AVANÇA", "Seguir")), ("ação sensível", new("loja", "ok", "Excluir")), ("sem app", new("", "ok", "Seguir")), ("app de senhas", new("1password", "ok", "Seguir")),
    ("sem o que ouviu", new("loja", "  ", "Seguir")), ("sem o botão", new("loja", "ok", " ")), ("fala comprida", new("loja", new('a', 81), "Seguir")), ("nome comprido", new("loja", "ok", new('a', 81))),
}) Check($"correção recusada: {why}", !commands.Add(wrong));
LocalCommands restored = new(new(file));
Check("voltam como foram gravadas", restored.Routines.SequenceEqual([morning]) && restored.Corrections.SequenceEqual([forward, elsewhere]));
Check("os passos recentes não vão para o arquivo", restored.Recent.Count == 0 && commands.Recent is ["Abre o Edge"] && !File.ReadAllText(file).Contains("recent", StringComparison.OrdinalIgnoreCase));
Check("os outros ajustes ficam", new Preferences(file) is { SeesScreen: true });
chosen.NeedsName = true;
Check("e mudar um deles não apaga as rotinas", new Preferences(file) is { NeedsName: true, Routines.Count: 1, Corrections.Count: 2 });
foreach (var step in Enumerable.Range(1, 13)) commands.Remember($"rola para baixo {step}");
Check("lembra só os doze últimos passos", commands.Recent is { Count: 12 } && commands.Recent[0] == "rola para baixo 2" && commands.Recent[^1] == "rola para baixo 13");
restored.Remove(new Routine("Manhã", ["Abre o Edge"]));
Same("só tira a rotina igual", restored.Routines.Count, 1);
restored.Remove(morning); restored.Remove(forward);
Check("o que se tira some do arquivo", new Preferences(file) is { Routines: [], Corrections: [var last] } && last == elsewhere);
File.WriteAllText(file, """{"listens": false, "routines": [3, {"name": 5}, {"name": "Sem passos"}, {"name": "Torta", "commands": [1]}, {"name": "Boa", "commands": ["rola para baixo"]}, {"name": "Texto", "commands": "rola"}], "corrections": {"app": "loja"}}""");
Check("uma entrada estragada não leva as outras", new Preferences(file) is { Listens: false, Routines: [{ Name: "Boa" }], Corrections: [] });
File.WriteAllText(file, """{"needsName": true, "corrections": [{"app": "loja", "spoken": "avança"}, {"app": "loja", "spoken": "avança", "label": "Continuar"}, null]}""");
Check("nem uma correção pela metade", new Preferences(file) is { NeedsName: true, Routines: [], Corrections: [var complete] } && complete == forward);

Preferences picked = new(Path.Combine(folder, "ia.json"));
Check("de fábrica, Claude no automático e em português", picked is { Choice: { Provider: Provider.Claude, Model: null }, Language: Language.Portuguese, KnowsPlanUse: false });
picked.Choice = new(Provider.Gemini, "gemini-3.6-flash"); picked.Choice = new(Provider.ChatGPT); picked.Language = Language.English; picked.KnowsPlanUse = true;
Preferences reopened = new(Path.Combine(folder, "ia.json"));
Check("a IA, o modelo de cada uma e o idioma voltam", reopened is { Choice: { Provider: Provider.ChatGPT, Model: null }, Language: Language.English, KnowsPlanUse: true } && reopened.ChoiceOf(Provider.Gemini).Model?.Id == "gemini-3.6-flash");
reopened.Choice = new(Provider.Gemini);
Check("voltar ao automático esquece o modelo", new Preferences(Path.Combine(folder, "ia.json")).Choice is { Provider: Provider.Gemini, Model: null });
File.WriteAllText(file, """{"provider": "Outra", "language": "fr-FR", "models": {"Gemini": "gemini-1.0-pro", "ChatGPT": 5}}""");
Check("uma IA, um idioma ou um modelo que não existe valem o de fábrica", new Preferences(file) is { Choice: { Provider: Provider.Claude, Model: null }, Language: Language.Portuguese } odd && odd.ChoiceOf(Provider.Gemini).Model is null);

List<ModelChoice> clicked = [];
var menu = ModelMenu.Lines(new(Provider.ChatGPT, "gpt-6.1-terra"), provider => provider == Provider.Gemini ? AccountState.None : AccountState.Key, clicked.Add);
Same("um título por IA", string.Join(", ", menu.Where(line => line.Press is null && line != MenuLine.Divider).Select(line => line.Title)), "Claude, ChatGPT, Gemini");
Same("só o modelo em uso tem a marca", string.Join(", ", menu.Where(line => line.IsChosen).Select(line => line.Title)), "GPT-6.1 Terra");
Same("sem login, o caminho é entrar", string.Join(", ", menu.SkipWhile(line => line.Title != "Gemini").Skip(1).Select(line => line.Title)), "Entrar…");
foreach (var line in menu) line.Press?.Invoke();
Check("cada linha escolhe o que diz", clicked.Count == 10 && clicked.Distinct().Count() == 10 && clicked[^1] == new ModelChoice(Provider.Gemini));
foreach (var provider in Providers.All)
    foreach (var state in Enum.GetValues<AccountState>())
        Check($"textos da conta: {provider}, {state}", AccountText.Detail(provider, state, false) != "" && AccountText.Note(provider, state).EndsWith('.') && AccountText.Guide(provider).Page.Scheme == "https");
Same("esperando o navegador", AccountText.Detail(Provider.Claude, AccountState.None, true), "Termine no navegador");

// Ícone da bandeja
var image = new byte[20 * 20 * 4]; image[0] = 64; image[1] = 32; image[2] = 128; image[3] = 128;
var icon = IconImage.From(image, 20);
Same("tamanho do ícone", icon.Length, 40 + 20 * 20 * 4 + 4 * 20); Same("altura em dobro", BinaryPrimitives.ReadInt32LittleEndian(icon.AsSpan(8)), 40);
Same("de baixo para cima, e com a cor inteira", Convert.ToHexString(icon.AsSpan(40 + 19 * 20 * 4, 4)), "8040FF80");

// O tamanho do que vai para o Windows de 64 bits: errado, a bandeja e o teclado falham calados
unsafe
{
    Same("NOTIFYICONDATAW", sizeof(NotifyIconData), 976); Same("INPUT", sizeof(MouseInput), 40);
    Same("MONITORINFO", sizeof(MonitorInfo), 40); Same("POINT", sizeof(NativePoint), 8); Same("RECT", sizeof(NativeRect), 16);
    NotifyIconData data = default; var start = (byte*)&data;
    Same("szTip", (byte*)data.Tip - start, 40L); Same("dwState", (byte*)&data.State - start, 296L); Same("szInfo", (byte*)data.Info - start, 304L);
    Same("uVersion", (byte*)&data.Version - start, 816L); Same("szInfoTitle", (byte*)data.InfoTitle - start, 820L); Same("guidItem", (byte*)&data.Item - start, 952L); Same("hBalloonIcon", (byte*)&data.BalloonIcon - start, 968L);
    // Como o Windows recebe a dica: sem dizer que o texto é Unicode, só a primeira letra chegaria.
    "Rasante: ouvindo".AsSpan().CopyTo(new Span<char>(data.Tip, 128));
    var sent = Marshal.AllocHGlobal(sizeof(NotifyIconData));
    Marshal.StructureToPtr(data, sent, false);
    Same("a dica chega inteira", Marshal.PtrToStringUni(sent + 40), "Rasante: ouvindo");
    Marshal.FreeHGlobal(sent);
}
foreach (var isOn in new[] { false, true })
    foreach (var microphone in new MicrophoneStatus?[] { null, MicrophoneStatus.Opening, MicrophoneStatus.Hearing, MicrophoneStatus.Missing, MicrophoneStatus.Silent })
        foreach (var problem in new[] { null, "sem internet" })
            Check("a dica cabe nos 127 da bandeja", new ListeningState(isOn, microphone, false, null, problem).Tip([]).Length <= 127);

// Janelas empilhadas: achatadas, têm de dar o mesmo mapa que o núcleo faz com as camadas
Same("texto atrás de outra janela some", VisibleTexts.In([new(new(0, 0, 100, 100), []), new(new(0, 0, 200, 200), [new(10, 10, 50, 20)])]).Count, 0);
Same("texto fora da própria janela some", VisibleTexts.In([new(new(0, 0, 100, 100), [new(150, 0, 20, 20)])]).Count, 0);
Same("coberto no meio: sobram quatro faixas", VisibleTexts.In([new(new(40, 40, 20, 20), []), new(new(0, 0, 100, 100), [new(0, 0, 100, 100)])]).Sum(area => area.Width * area.Height), 9600);
Random piles = new(7);
for (var turn = 0; turn < 60; turn++)
{
    // Em múltiplos de 8, o tamanho do quadradinho do núcleo, para a comparação ser exata.
    Area Some(int most) => new(piles.Next(0, 160) * 8, piles.Next(0, 90) * 8, piles.Next(1, most) * 8, piles.Next(1, most) * 8);
    TextLayer[] stack = [.. Enumerable.Range(0, 6).Select(_ => new TextLayer(Some(90), [.. Enumerable.Range(0, 12).Select(_ => Some(30))]))];
    Area whole = new(0, 0, 1280, 720);
    TextMap layered = new(whole, stack), flat = new(whole, [new(whole, VisibleTexts.In(stack))]);
    Check($"pilha {turn}", Enumerable.Range(0, 300).All(_ => { var spot = Some(12); return layered.IsFree(spot) == flat.IsFree(spot); }));
}

// O que é desenhado por cima da tela
new BoardChecks(Check).Run().GetAwaiter().GetResult();

var diaryRoom = Directory.CreateTempSubdirectory("rasante-").FullName;
MeasureLog use = new(Path.Combine(diaryRoom, "Rasante"));
Same("um arquivo de medidas por mês", Path.GetFileName(use.FileOf(new(2026, 3, 9))), "uso-2026-03.jsonl");
use.Add(new Rasante.Core.Trace(MeasureMode.Voice).Finish(new Outcome.Ignored()));
Check("o que não era para o app não vira medida", !File.Exists(use.FileOf(DateTime.Now)));
foreach (var outcome in new Outcome[] { new Outcome.Done("segredo"), new Outcome.Cancelled() }) use.Add(new Rasante.Core.Trace(MeasureMode.Text).Finish(outcome));
var written = File.ReadAllLines(use.FileOf(DateTime.Now));
Same("uma linha por pedido", string.Join(' ', written.Select(line => Measure.Read(line).Outcome)), "done cancelled");
Check("a medida não leva o que foi dito", written.All(line => !line.Contains("segredo")));
var taken = Path.Combine(diaryRoom, "ocupado");
File.WriteAllText(taken, "");
new MeasureLog(taken).Add(new Rasante.Core.Trace(MeasureMode.Text).Finish(new Outcome.Done("")));
Same("sem onde gravar, o app segue", File.ReadAllText(taken), "");
Directory.Delete(diaryRoom, recursive: true);

// Um desenho das partes calculadas, para olhar
string Points((double X, double Y)[] points) => string.Join(' ', points.Select(point => string.Create(CultureInfo.InvariantCulture, $"{point.X:0.##},{point.Y:0.##}")));
StringBuilder svg = new("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1080\" height=\"520\">");
for (var dark = 0; dark < 2; dark++)
{
    Flight view = new();
    for (var frame = 0; frame <= 200 + dark * 40; frame++) view.Step(frame / 60.0, true, 0.7, isInstant: false);
    var (arrow, reflection) = view.Arrow(520); var (sunX, sunY) = view.Sun(520);
    svg.Append($"<svg x=\"{dark * 540}\" width=\"520\" height=\"232\"><rect width=\"520\" height=\"232\" fill=\"{(dark == 1 ? "#143D54" : "#D4EDEB")}\"/><circle cx=\"{Points([(sunX, 0)]).Split(',')[0]}\" cy=\"{Points([(sunY, 0)]).Split(',')[0]}\" r=\"33\" fill=\"#FFAB3D\"/>");
    foreach (var (wave, fill) in new[] { (Wave.Far, dark == 1 ? "#1C4F61" : "#66ADBA"), (Wave.Middle, dark == 1 ? "#0F3D4D" : "#247D91"), (Wave.Near, dark == 1 ? "#082E3B" : "#0B5466") }) svg.Append($"<polygon points=\"{Points(view.Water(wave, 520))}\" fill=\"{fill}\"/>");
    svg.Append($"<polygon points=\"{Points(reflection)}\" fill=\"#fff\" fill-opacity=\".12\"/>");
    var trail = view.Trail(520);
    foreach (var (from, to) in trail.Zip(trail.Skip(1))) svg.Append(string.Create(CultureInfo.InvariantCulture, $"<path d=\"M{from.X:0.#},{from.Y:0.#}L{to.X:0.#},{to.Y:0.#}\" stroke=\"#FF781A\" stroke-opacity=\"{to.Strength:0.##}\" stroke-width=\"{to.Weight:0.##}\"/>"));
    svg.Append($"<polygon points=\"{Points(arrow)}\" stroke=\"#fff\" stroke-width=\"5\" stroke-linejoin=\"round\"/><polygon points=\"{Points(arrow)}\" fill=\"#FF8D28\"/></svg>");
}
for (var at = 0; at < 8; at++) svg.Append($"<g transform=\"translate({20 + at * 60},240) scale(2)\"><rect width=\"26\" height=\"26\" fill=\"#0B2C35\"/><polygon points=\"{Points(Motion.FlyingArrow(at * 0.35))}\" fill=\"#FF8D28\"/></g>");
string Web(Tone tone) => string.Create(CultureInfo.InvariantCulture, $"rgba({tone.Red},{tone.Green},{tone.Blue},{tone.Alpha:0.##})");
string Trace(IReadOnlyList<Place[]> lines) => string.Concat(lines.Select(line => "M" + Points([.. line.Select(point => (point.X, point.Y))])));
void Stroke(IReadOnlyList<Place[]> lines, Rasante.Core.Ink ink)
{
    foreach (var (color, weight) in new[] { (ink.Halo(), 7.5), (ink.Color(), 4) }) svg.Append($"<path d=\"{Trace(lines)}\" fill=\"none\" stroke=\"{Web(color)}\" stroke-width=\"{Points([(weight, 0)]).Split(',')[0]}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>");
}
svg.Append("<rect y=\"320\" width=\"540\" height=\"200\" fill=\"#f7f7f7\"/><rect x=\"540\" y=\"320\" width=\"540\" height=\"200\" fill=\"#2a2a2a\"/>");
foreach (var ink in Enum.GetValues<Rasante.Core.Ink>())
{
    Area item = new(30 + (int)ink * 132, 350, 80, 24);
    svg.Append($"<rect x=\"{item.X}\" y=\"{item.Y}\" width=\"{item.Width}\" height=\"{item.Height}\" fill=\"#999\"/>");
    Stroke(Figures.Around(item, (int)ink % 2 == 0 ? MarkShape.Box : MarkShape.Circle, 1), ink);
    Stroke(Figures.Of(Sketch.Of(SketchShape.Arrow, [new(item.X, 480), new(item.X + 50, 490), new(item.X + 90, 430)])!, 1), ink);
}
foreach (var (glyph, at) in new[] { Glyph.Eye, Glyph.Microphone, Glyph.Warning, Glyph.Keyboard, Glyph.Steps, Glyph.Spark, Glyph.Tick, Glyph.Down, Glyph.More }.Select((glyph, at) => (glyph, at)))
    svg.Append($"<g transform=\"translate({500 + at * 62},250) scale(2)\"><rect width=\"24\" height=\"24\" rx=\"5\" fill=\"#FF8D28\"/><path d=\"{glyph.Fill}\" fill=\"#1F1200\"/><path d=\"{glyph.Line}\" fill=\"none\" stroke=\"#1F1200\" stroke-width=\"{Points([(glyph.Weight, 0)]).Split(',')[0]}\" stroke-linecap=\"round\"/></g>");
if (args.Length > 0) File.WriteAllText(args[0], svg.Append("</svg>").ToString());
Console.WriteLine($"{count - failures} de {count} certas"); return failures;
