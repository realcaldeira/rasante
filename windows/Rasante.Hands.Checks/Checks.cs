using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rasante.Core;
using Rasante.Hands;
using Rasante.Hands.Interop;

static partial class Checks
{
    private static int passed, failed;

    public static void True(bool ok, string what)
    {
        if (ok) { passed++; return; }
        failed++;
        Console.WriteLine($"FALHOU: {what}");
    }

    public static void Equal<T>(T expected, T actual, string what) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: esperado {expected}, veio {actual}");

    public static void Same<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what) =>
        True(expected.SequenceEqual(actual), $"{what}: esperado [{string.Join(", ", expected)}], veio [{string.Join(", ", actual)}]");

    private static async Task<int> Main()
    {
        foreach (var (name, run) in new (string, Func<Task>)[]
        {
            ("tabelas COM", () => { Slots.Run(); return Task.CompletedTask; }),
            ("estruturas", Do(Structures)), ("reamostrador", Do(Resampling)), ("formato do som", Do(Formats)),
            ("mouse", Do(MouseEvents)), ("cliques e arrasto", Do(Clicks)), ("foto da tela", Do(Pictures)), ("telas", Do(Screens)), ("acompanhar", Do(Following)), ("teclado", Do(KeyEvents)), ("gestos", Do(Gestures)),
            ("regras da árvore", Do(Rules)), ("leitura", Do(Reading)), ("painéis que rolam", Do(Panes)), ("onde rolar", Do(Scrolling)), ("lugar da janela", Do(Placing)), ("cor e forma", Do(Targets)), ("linhas e pedaços", Do(Rows)), ("o mais perto", Do(Nearest)), ("cor de cada item", Do(ItemColors)), ("imagens da janela", Do(Feeding)), ("perseguir", Pursuing), ("elemento lido", Do(Nodes)), ("clique", Do(Pressing)),
            ("nomes de apps", Do(Aliases)), ("app de trás", Do(Behind)), ("fila com limite", Worker), ("contas", Signing),
        })
        {
            var (p, f) = (passed, failed);
            try { await run(); }
            catch (Exception error) { failed++; Console.WriteLine($"FALHOU: {name}: {error}"); }
            Console.WriteLine($"{name}: {passed - p} certas, {failed - f} erradas");
        }
        Console.WriteLine($"TOTAL: {passed} certas, {failed} erradas");
        return failed == 0 ? 0 : 1;
    }

    private static Func<Task> Do(Action work) => () => { work(); return Task.CompletedTask; };

    private static async Task Signing()
    {
        var places = Providers.All.Select(KeyVault.PlaceOf).ToArray();
        Equal(3, places.Select(place => place.Target).Distinct().Count(), "cada IA guarda a sua chave num lugar");
        Equal(("Rasante", "anthropic-api-key"), places[0], "a chave que já estava guardada continua valendo");

        var folder = Path.Combine(Path.GetTempPath(), "rasante-prova-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "chatgpt.login");
        static byte[] Turned(byte[] content) => [.. content.Select(one => (byte)(one ^ 0x5a))];
        var shelf = SealedFile.At(path, Turned, Turned);
        True(shelf.Read() is null, "sem login não há arquivo");
        True(shelf.Write("segredo"u8.ToArray()) && shelf.Write("outro segredo"u8.ToArray()), "guarda e troca");
        Same("outro segredo"u8.ToArray(), shelf.Read() ?? [], "volta como foi guardado");
        True(!File.ReadAllText(path).Contains("segredo") && Directory.GetFiles(folder).Length == 1, "no disco vai fechado, e não sobra rascunho");
        True(!SealedFile.At(path, _ => null, Turned).Write([1]) && shelf.Read() is { Length: 13 }, "sem conseguir fechar, não grava aberto");

        using Accounts accounts = new(shelf: SealedFile.At(Path.Combine(folder, "vazio"), Turned, Turned), readKey: provider => provider == Provider.Claude ? null : $"chave do {provider}");
        Equal<Credential?>(new Credential.ApiKey("chave do Gemini"), await accounts.CredentialFor(Provider.Gemini), "a chave é a da IA escolhida");
        Equal<Credential?>(new Credential.ApiKey("chave do ChatGPT"), await accounts.CredentialFor(Provider.ChatGPT), "a chave vem antes do login");
        using Accounts none = new(shelf: SealedFile.At(Path.Combine(folder, "vazio"), Turned, Turned), readKey: _ => null);
        Equal(null, await none.CredentialFor(Provider.ChatGPT), "sem chave nem login não há acesso");
        Equal(null, await none.CredentialFor(Provider.Gemini), "o Gemini só entra com chave");
        Directory.Delete(folder, recursive: true);
    }

    private static unsafe void Structures()
    {
        // Os tamanhos do Windows de 64 bits.
        Equal(40, sizeof(INPUT), "INPUT");
        Equal(8, (int)Marshal.OffsetOf<INPUT>(nameof(INPUT.Data)), "INPUT.Data");
        Equal(32, sizeof(INPUT.MouseInput), "MOUSEINPUT");
        Equal(24, sizeof(INPUT.KeyInput), "KEYBDINPUT");
        Equal(48, sizeof(MSG), "MSG");
        Equal(24, sizeof(KBDLLHOOKSTRUCT), "KBDLLHOOKSTRUCT");
        Equal(32, sizeof(MSLLHOOKSTRUCT), "MSLLHOOKSTRUCT");
        Equal(8, sizeof(LASTINPUTINFO), "LASTINPUTINFO");
        Equal(72, sizeof(GUITHREADINFO), "GUITHREADINFO");
        Equal(80, sizeof(CREDENTIALW), "CREDENTIALW");
        Equal(16, sizeof(DATA_BLOB), "DATA_BLOB");
        Equal(40, sizeof(MONITORINFO), "MONITORINFO");
        Equal(40, sizeof(BITMAPINFOHEADER), "BITMAPINFOHEADER");
        Equal(20, sizeof(PropertyKey), "PROPERTYKEY");
        Equal(24, sizeof(ComVariantSize), "VARIANT");
        Equal((32, 24), (sizeof(USER_INFO_10), (int)Marshal.OffsetOf<USER_INFO_10>(nameof(USER_INFO_10.FullName))), "USER_INFO_10");
        Equal((96, 64, 88), (sizeof(DXGI_OUTPUT_DESC), (int)Marshal.OffsetOf<DXGI_OUTPUT_DESC>(nameof(DXGI_OUTPUT_DESC.Frame)), (int)Marshal.OffsetOf<DXGI_OUTPUT_DESC>(nameof(DXGI_OUTPUT_DESC.Monitor))), "DXGI_OUTPUT_DESC");
        Equal((48, 28), (sizeof(DXGI_OUTDUPL_FRAME_INFO), (int)Marshal.OffsetOf<DXGI_OUTDUPL_FRAME_INFO>(nameof(DXGI_OUTDUPL_FRAME_INFO.Mouse))), "DXGI_OUTDUPL_FRAME_INFO");
        Equal((44, 16, 28), (sizeof(D3D11_TEXTURE2D_DESC), (int)Marshal.OffsetOf<D3D11_TEXTURE2D_DESC>(nameof(D3D11_TEXTURE2D_DESC.Format)), (int)Marshal.OffsetOf<D3D11_TEXTURE2D_DESC>(nameof(D3D11_TEXTURE2D_DESC.Usage))), "D3D11_TEXTURE2D_DESC");
        Equal((24, 16), (sizeof(D3D11_BOX), sizeof(D3D11_MAPPED_SUBRESOURCE)), "D3D11_BOX e D3D11_MAPPED_SUBRESOURCE");
    }

    private struct ComVariantSize { public System.Runtime.InteropServices.Marshalling.ComVariant Value; }

    // --- som

    private static float[] Tone(double hertz, int rate, double seconds) =>
        [.. Enumerable.Range(0, (int)(rate * seconds)).Select(i => (float)Math.Sin(2 * Math.PI * hertz * i / rate))];

    private static double Level(IEnumerable<float> samples) => Math.Sqrt(samples.Average(x => (double)x * x)) * Math.Sqrt(2);

    private static double Gain(double hertz, int rate)
    {
        var output = new Resampler(rate).Process(Tone(hertz, rate, 1));
        return Level(output.Skip(800).Take(output.Length - 1600));
    }

    private static void Resampling()
    {
        foreach (var rate in new[] { 48_000, 44_100, 96_000, 32_000, 24_000, 22_050, 16_000, 11_025, 8_000 })
        {
            foreach (var hertz in new[] { 100.0, 1000, 3000 })
                True(Math.Abs(Gain(hertz, rate) - 1) < 0.01, $"{hertz} Hz de {rate}: ganho {Gain(hertz, rate):0.0000}");
            var output = new Resampler(rate).Process(Tone(440, rate, 2));
            True(Math.Abs(output.Length - 32_000) <= 100, $"{rate}: {output.Length} amostras em 2 s");
        }
        True(Gain(6500, 48_000) > 0.97, $"6500 Hz passa: {Gain(6500, 48_000):0.000}");
        foreach (var hertz in new[] { 9000.0, 10_000, 12_000, 15_000, 20_000 })
        {
            True(Gain(hertz, 48_000) < 0.002, $"{hertz} Hz de 48000 vaza {Gain(hertz, 48_000):0.00000}");
            True(Gain(hertz, 44_100) < 0.002, $"{hertz} Hz de 44100 vaza {Gain(hertz, 44_100):0.00000}");
        }

        // Aos pedaços sai igual a inteiro, amostra por amostra: nenhum estalo na emenda.
        Random random = new(7);
        foreach (var rate in new[] { 48_000, 44_100, 16_000, 8_000 })
        {
            var input = Enumerable.Range(0, rate).Select(_ => random.NextSingle() * 2 - 1).ToArray();
            var whole = new Resampler(rate).Process(input);
            foreach (var most in new[] { 1, 7, 480, 5000 })
            {
                Resampler piecewise = new(rate);
                List<float> joined = [];
                for (var at = 0; at < input.Length;)
                {
                    var size = Math.Min(most == 1 ? 1 : random.Next(0, most + 1), input.Length - at);
                    joined.AddRange(piecewise.Process(input.AsSpan(at, size)));
                    at += size;
                }
                True(whole.SequenceEqual(joined), $"{rate} em pedaços de até {most}");
            }
        }

        // Comparado com o seno exato, com o atraso descontado: nem ondulação, nem fase escorregando.
        var sine = new Resampler(44_100).Process(Tone(1000, 44_100, 3));
        var worst = Enumerable.Range(1000, sine.Length - 2000).Max(i => Math.Abs(sine[i] - Math.Sin(2 * Math.PI * 1000 * i / 16_000.0)));
        True(worst < 0.002, $"seno de 1 kHz difere do exato em {worst:0.00000}");
        True(new Resampler(48_000).Process(Enumerable.Repeat(0.5f, 48_000).ToArray()).Skip(200).All(x => Math.Abs(x - 0.5f) < 1e-4), "som constante");
        var same = Tone(500, 16_000, 0.1);
        Same(same, new Resampler(16_000).Process(same), "16 kHz passa intacto");
        Equal(0, new Resampler(48_000).Process([]).Length, "pedaço vazio");

        Resampler again = new(48_000);
        var first = again.Process(same);
        again.Reset();
        Same(first, again.Process(same), "Reset");

        Resampler busy = new(48_000);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var second = Tone(440, 48_000, 0.01);
        for (var i = 0; i < 1000; i++) busy.Process(second);
        Console.WriteLine($"  10 s de som de 48 kHz em {clock.ElapsedMilliseconds} ms");
        True(clock.ElapsedMilliseconds < 1000, "rápido o bastante");
    }

    private static void Formats()
    {
        Same([0.5f, -1f], SoundFormat.ToMono([0x00, 0x40, 0x00, 0x80], SampleKind.Int16, 1), "16 bits");
        Same([0.5f, -1f], SoundFormat.ToMono([0, 0, 0x40, 0, 0, 0x80], SampleKind.Int24, 1), "24 bits");
        Same([0.5f, -1f], SoundFormat.ToMono([0, 0, 0, 0x40, 0, 0, 0, 0x80], SampleKind.Int32, 1), "32 bits");
        byte[] stereo = [.. BitConverter.GetBytes(0.25f), .. BitConverter.GetBytes(0.75f)];
        Same([0.5f], SoundFormat.ToMono(stereo, SampleKind.Float32, 2), "média dos canais");
        Equal(0, SoundFormat.ToMono(stereo, SampleKind.Unknown, 2).Length, "formato desconhecido");
        Equal(1, SoundFormat.ToMono([.. stereo, 1, 2, 3], SampleKind.Float32, 2).Length, "sobra ignorada");
        Same([320, 320, 60], SoundFormat.Split(new float[700], 320).Select(x => x.Length), "pedaços de 20 ms");
        Equal(0, SoundFormat.Split([], 320).Count(), "nada para partir");
    }

    // --- entrada

    private static ushort Scan(ushort key) => (ushort)(key + 100);
    private static (ushort Key, bool IsDown) Of(INPUT it) => (it.Data.Key.Key, (it.Data.Key.Flags & 2) == 0);

    private static void MouseEvents()
    {
        foreach (var desktop in new Rectangle[] { new(0, 0, 1920, 1080), new(-2560, -300, 4480, 1740), new(0, 0, 7680, 4320), new(-1366, 0, 1366 + 3840, 2160) })
        {
            var wrong = 0;
            for (var x = desktop.Left; x < desktop.Right; x++)
            {
                var it = InputPlan.MoveTo(new(x, desktop.Top + (x - desktop.Left) % desktop.Height), desktop).Data.Mouse;
                // Há relatos de o Windows cortar e de arredondar: nos dois casos tem de cair no mesmo pixel.
                if (desktop.Left + (int)((long)it.X * desktop.Width / 65536) != x) wrong++;
                if (desktop.Left + (int)((long)it.X * desktop.Width / 65535) != x) wrong++;
                if (desktop.Top + (int)((long)it.Y * desktop.Height / 65536) != desktop.Top + (x - desktop.Left) % desktop.Height) wrong++;
            }
            Equal(0, wrong, $"pixels errados em {desktop}");
        }
        var outside = InputPlan.MoveTo(new(-50, 9999), new(0, 0, 1920, 1080)).Data.Mouse;
        True(outside.X is >= 0 and < 40 && outside.Y is > 65400 and <= 65535, "fora da tela fica na borda");
        var click = InputPlan.Click(new(10, 10), new(0, 0, 1920, 1080), isSwapped: false);
        Same<uint>([0xC001u, 0x2, 0x4], click.Select(x => x.Data.Mouse.Flags), "clique");
        Same<uint>([0xC001u, 0x8, 0x10], InputPlan.Click(new(10, 10), new(0, 0, 1920, 1080), isSwapped: true).Select(x => x.Data.Mouse.Flags), "clique com botões trocados");
        True(click.All(x => x is { Kind: 0, Data.Mouse.ExtraInfo: 0x52415341 }), "marca no mouse");
        foreach (var (direction, flag, amount) in new[] { (ScrollDirection.Up, 0x800u, 120), (ScrollDirection.Down, 0x800u, -120), (ScrollDirection.Right, 0x1000u, 120), (ScrollDirection.Left, 0x1000u, -120) })
            True(InputPlan.Scroll(direction, 5).All(x => x.Data.Mouse.Flags == flag && (int)x.Data.Mouse.Data == amount), $"rolar {direction}");
        Equal(0u, InputPlan.Nothing.Data.Mouse.Flags, "evento vazio");
    }

    private static void KeyEvents()
    {
        const ushort ctrl = InputPlan.Control, shift = InputPlan.Shift, alt = InputPlan.Alt;
        var combo = InputPlan.Press(KeyCombo.Parse("ctrl+shift+t")!, Scan);
        Same([(ctrl, true), (shift, true), ((ushort)0x54, true), ((ushort)0x54, false), (shift, false), (ctrl, false)], combo.Select(Of), "ctrl+shift+t");
        True(combo.All(x => x is { Kind: 1, Data.Key.ExtraInfo: 0x52415341 } && x.Data.Key.Scan == x.Data.Key.Key + 100), "marca e scancode");
        foreach (var (name, key, isExtended) in new (string, ushort, bool)[] { ("enter", 0x0D, false), ("left", 0x25, true), ("delete", 0x2E, true), ("tab", 0x09, false), ("home", 0x24, true) })
        {
            var it = InputPlan.Press(KeyCombo.Parse(name)!, Scan)[0].Data.Key;
            Equal((key, isExtended), (it.Key, (it.Flags & 1) != 0), $"tecla {name}");
        }

        List<INPUT[]> batches = [.. InputPlan.Type("Olá 😀\r\nfim\nç", 5, Scan)];
        var all = batches.SelectMany(x => x).ToList();
        var typed = string.Concat(all.Where(x => (x.Data.Key.Flags & 2) == 0).Select(x => (x.Data.Key.Flags & 4) != 0 ? (char)x.Data.Key.Scan : '\n'));
        Equal("Olá 😀\nfim\nç", typed, "texto digitado");
        True(batches.All(x => !char.IsHighSurrogate((char)x[^1].Data.Key.Scan)), "emoji inteiro na mesma leva");
        Equal(12, batches[0].Length, "a primeira leva estica para caber o emoji");
        True(all.Where(x => (x.Data.Key.Flags & 4) != 0).All(x => x.Data.Key.Key == 0), "letra vai sem tecla");
        True(all.Chunk(2).All(x => (x[0].Data.Key.Flags & 2) == 0 && (x[1].Data.Key.Flags & 2) != 0 && x[0].Data.Key.Scan == x[1].Data.Key.Scan), "aperta e solta");
        Equal(0, InputPlan.Type("", 5, Scan).Count(), "texto vazio");
        Equal(1, InputPlan.Type("\ud83d", 1, Scan).Count(), "metade de emoji sozinha não trava");

        Equal(0, InputPlan.Release([], Scan).Length, "nada a soltar");
        Same([(shift, false), (ctrl, false)], InputPlan.Release([shift, ctrl], Scan).Select(Of), "solta shift e ctrl");
        Same([(InputPlan.NoKey, true), (InputPlan.NoKey, false), (alt, false)], InputPlan.Release([alt], Scan).Select(Of), "alt solto não abre o menu");
    }

    private static void Gestures()
    {
        const uint right = 0xA3, left = 0xA2, c = 0x43, esc = 0x1B;
        InputJudge judge = new();
        Gesture Down(uint key, bool other = false) => judge.Key(key, true, () => other);
        Gesture Up(uint key) => judge.Key(key, false, () => false);
        Down(right); Equal(Gesture.Tap, Up(right), "toque no ctrl direito");
        Down(right); Down(right); Down(right); Equal(Gesture.Tap, Up(right), "toque segurado");
        Down(right); Equal(Gesture.Typing, Down(c), "ctrl direito + c digita"); Up(c); Equal(Gesture.None, Up(right), "e não é toque");
        Down(right); Down(right); Down(c); Down(right); Equal(Gesture.None, Up(right), "a repetição não recomeça o toque");
        Down(right, other: true); Equal(Gesture.None, Up(right), "com outro modificador não é toque");
        Down(right); judge.Click(); Equal(Gesture.None, Up(right), "ctrl + clique não é toque");
        Down(left); Equal(Gesture.None, Up(left), "ctrl esquerdo não faz nada");
        Equal(Gesture.Interrupt, Down(esc), "esc"); Equal(Gesture.None, Up(esc), "soltar esc");
        foreach (var key in new uint[] { 0x10, 0xA0, 0x14, 0x5B, 0xAF, 0xB3, 0xE8 }) Equal(Gesture.None, Down(key), $"tecla 0x{key:X} não digita");
        foreach (var key in new uint[] { 0x20, 0x0D, 0x08, 0x31, 0x70, 0xE7 }) Equal(Gesture.Typing, Down(key), $"tecla 0x{key:X} digita");

        Equal(Gesture.None, judge.Click(), "clique sem vigiar");
        judge.Move(0, 0, false); Equal(Gesture.None, judge.Move(900, 0, false), "mouse sem vigiar");
        judge.IsWatchingMouse = true;
        Equal(Gesture.Interrupt, judge.Click(), "clique vigiando");
        Equal(Gesture.None, judge.Move(960, 0, false), "60 px"); Equal(Gesture.None, judge.Move(900, 0, false), "120 px, ida e volta");
        Equal(Gesture.Interrupt, judge.Move(901, 0, false), "mais de 120 px");
        Equal(Gesture.None, judge.Move(100, 500, true), "movimento do Rasante"); Equal(Gesture.None, judge.Move(110, 500, false), "não conta a distância dele");
        judge.Move(200, 500, false); judge.IsWatchingMouse = true; Equal(Gesture.None, judge.Move(230, 500, false), "vigiar de novo zera a conta");
    }

    // --- árvore

    private sealed class Node : ITreeNode
    {
        public int Kind { get; init; } = 50033;
        public string Name { get; init; } = "";
        public string Help { get; init; } = "";
        public string Value { get; init; } = "";
        public string Framework { get; init; } = "";
        public bool IsEnabled { get; init; } = true;
        public bool IsPassword { get; init; }
        public bool IsOffscreen { get; init; }
        public bool IsFocusable { get; init; }
        public bool IsInvokable { get; init; }
        public Rectangle Area { get; init; } = new(10, 10, 100, 20);
        public int? Toggle { get; init; }
        public bool? IsSelected { get; init; }
        public int? Expansion { get; init; }
        public bool IsWritableComboBox { get; init; }
        public bool KnowsScroll { get; init; }
        public double? VerticalScroll { get; init; }
        public double? HorizontalScroll { get; init; }
        public Node[] Beyond { get; init; } = [];
        public int Asked { get; private set; }
        public Node[] Children { get; init; } = [];
        IReadOnlyList<ITreeNode> ITreeNode.Children => Children;
        IReadOnlyList<ITreeNode> ITreeNode.Ends { get { Asked++; return Beyond; } }
    }

    private static readonly Rectangle Frame = new(0, 0, 1000, 800);

    private static TreeReader Read(Node root, int first = 1, int most = 400, Func<bool>? isLate = null)
    {
        TreeReader reader = new(first, most, isLate ?? (() => false));
        reader.Read(root, Frame);
        return reader;
    }

    private static Node Window(params Node[] children) => new() { Kind = 50032, Name = "Janela", Area = Frame, Children = children };
    private static Node Page(params Node[] children) => Window(new Node { Kind = Kind.Document, Name = "Site", Value = "https://a.b", Framework = "Chrome", Area = new(0, 100, 1000, 700), Children = children });
    private static string Text(TreeReader reader) => string.Join(" | ", reader.Elements.Select(x => $"{x.Ref} {x.Role} {x.Label}{(x.Value != "" ? "=" + x.Value : "")}{(x.IsEnabled ? "" : " off")}{(x.IsSecure ? " secure" : "")}"));

    private static void Rules()
    {
        Equal("Fechar", TreeRules.LabelOf(new Node { Name = " Fechar ", Help = "x" }), "nome");
        Equal("Buscar", TreeRules.LabelOf(new Node { Name = "  ", Help = "Buscar" }), "dica quando não há nome");
        Equal("Salvar", TreeRules.LabelOrInnerText(new Node { Kind = Kind.Button, Children = [new() { Kind = Kind.Image }, new() { Children = [new() { Kind = Kind.Text, Name = "Salvar" }] }] }), "texto de dentro");
        Equal("", TreeRules.LabelOrInnerText(new Node { Kind = Kind.Button }), "sem nome nenhum");
        True(TreeRules.IsOutside(new(-300, 10, 100, 20), Frame), "à esquerda"); True(TreeRules.IsOutside(new(10, 900, 100, 20), Frame), "abaixo");
        True(!TreeRules.IsOutside(new(990, 10, 100, 20), Frame), "pela metade"); True(!TreeRules.IsOutside(Rectangle.Empty, Frame), "sem tamanho não conta como fora");
        Equal(new Point(950, 20), TreeRules.PressPoint(new(900, 10, 300, 20), Frame), "clica no meio da parte que aparece");
        Equal(null, TreeRules.PressPoint(Rectangle.Empty, Frame), "sem lugar");
        Equal(new Point(1500, 20), TreeRules.PressPoint(new(1450, 10, 100, 20), Frame), "fora da área conhecida vale o meio dele");
        foreach (var (state, mark) in new[] { (0, "unchecked"), (1, "checked"), (2, "mixed") }) Equal(mark, TreeRules.MarkOf(new Node { Kind = Kind.CheckBox, Toggle = state }), $"caixa {state}");
        Equal("checked", TreeRules.MarkOf(new Node { Kind = Kind.RadioButton, IsSelected = true }), "rádio marcado");
        foreach (var kind in new[] { Kind.Button, Kind.Hyperlink, Kind.CheckBox, Kind.MenuItem, Kind.TabItem, Kind.ComboBox }) Equal("Excluir", TreeRules.NameOf(new Node { Kind = kind, Name = "Excluir" }), $"o que está no ponto: {kind}");
        Equal("Excluir", TreeRules.NameOf(new Node { Kind = Kind.Button, Children = [new() { Kind = Kind.Text, Name = "Excluir" }] }), "botão que só tem o texto dentro");
        Equal("", TreeRules.NameOf(new Node { Kind = Kind.Button }), "um botão sem nome ainda é um botão");
        foreach (var kind in new[] { Kind.Text, Kind.Image, Kind.Edit, Kind.ListItem, Kind.Document, 50033 }) Equal(null, TreeRules.NameOf(new Node { Kind = kind, Name = "Excluir" }), $"não é botão: {kind}");
        Equal("unchecked", TreeRules.MarkOf(new Node { Kind = Kind.RadioButton, IsSelected = false }), "rádio vazio");
        Equal("", TreeRules.MarkOf(new Node { Kind = Kind.Button }), "botão não tem marca");
    }

    private static void Reading()
    {
        Equal("7 button Salvar | 8 link Ajuda | 9 checkbox Lembrar=checked | 10 radio Sim=unchecked | 11 slider Volume=40 | 12 field Nome=Ana | 13 field Senha secure | 14 text Olá | 15 button Enviar off",
            Text(Read(Window(
                new() { Kind = Kind.Button, Name = "Salvar", Children = [new() { Kind = Kind.Text, Name = "Salvar" }] },
                new() { Kind = Kind.Hyperlink, Name = "Ajuda" }, new() { Kind = Kind.CheckBox, Name = "Lembrar", Toggle = 1 },
                new() { Kind = Kind.RadioButton, Name = "Sim", IsSelected = false }, new() { Kind = Kind.Slider, Name = "Volume", Value = "40" },
                new() { Kind = Kind.Edit, Name = "Nome", Value = "Ana" }, new() { Kind = Kind.Edit, Name = "Senha", Value = "1234", IsPassword = true },
                new() { Kind = Kind.Text, Name = "Olá" }, new() { Kind = Kind.Button, Name = "Enviar", IsEnabled = false }), first: 7)), "papéis e números");
        Equal("1 button Dentro", Text(Read(Window(
            new() { Kind = Kind.Button, Name = "Longe", Area = new(10, 5000, 50, 20) }, new() { Kind = Kind.Button, Name = "Escondido", IsOffscreen = true },
            new() { Area = Rectangle.Empty, Children = [new() { Kind = Kind.Button, Name = "Dentro" }] },
            new() { Kind = Kind.ScrollBar, Children = [new() { Kind = Kind.Button, Name = "Linha acima" }] }))), "fora da tela");
        Equal("1 item Aba 1 | 2 button Fechar | 3 item Pasta | 4 item Filha", Text(Read(Window(
            new() { Kind = Kind.TabItem, Name = "Aba 1", IsSelected = true, Children = [new() { Kind = Kind.Text, Name = "Aba 1" }, new() { Kind = Kind.Button, Name = "Fechar" }] },
            new() { Kind = Kind.TreeItem, Name = "Pasta", Expansion = 1, Children = [new() { Kind = Kind.TreeItem, Name = "Filha" }] }))), "abas e galhos");
        Equal("1 item foto.png", Text(Read(Window(new Node { Kind = Kind.ListItem, Name = "foto.png", Children = [new() { Kind = Kind.Edit, Name = "Nome", Value = "foto.png" }] }))), "arquivo do Explorador não vira campo");
        Equal("1 menu Idioma=Português | 2 menu Mais | 3 item Copiar | 4 button Dividido", Text(Read(Window(
            new() { Kind = Kind.ComboBox, Name = "Idioma", Value = "Português" },
            new() { Kind = Kind.Button, Name = "Mais", Expansion = 1, Children = [new() { Kind = Kind.Menu, Area = new(900, 700, 200, 400), Children = [new() { Kind = Kind.MenuItem, Name = "Copiar", Area = new(910, 900, 100, 20) }] }] },
            new() { Kind = Kind.SplitButton, Name = "Dividido" }))), "menus, e o menu aberto passa da janela");
        Equal("1 field Fonte=Arial", Text(Read(Window(new Node { Kind = Kind.ComboBox, Name = "Fonte", Children = [new() { Kind = Kind.Edit, Value = "Arial" }] }))), "caixa de opções em que se escreve");
        Equal("1 checkbox Bluetooth=unchecked", Text(Read(Window(new Node { Kind = Kind.Button, Name = "Bluetooth", Toggle = 0 }))), "chave das Configurações");
        Equal("1 field Editor de texto=oi", Text(Read(Window(new Node { Kind = Kind.Document, Name = "Editor de texto", Value = "oi", IsFocusable = true, Framework = "Win32" }))), "Bloco de Notas");

        var page = Read(Page(new() { Kind = Kind.ComboBox, Name = "Pesquisar", IsWritableComboBox = true }, new() { Kind = Kind.ComboBox, Name = "Estado", Value = "PR" },
            new() { Kind = Kind.ListItem, Name = "Uma linha" }, new() { Kind = Kind.ListItem, Children = [new() { Kind = Kind.Hyperlink, Name = "Notícia" }] },
            new() { Kind = Kind.Text, Name = "Título", Children = [new() { Kind = Kind.Hyperlink, Name = "Título" }] }));
        Equal("1 field Pesquisar | 2 menu Estado=PR | 3 text Uma linha | 4 link Notícia | 5 text Título | 6 link Título", Text(page), "página");
        True(page.HasPage && page.Found.Values.All(x => x.IsInPage && x.Visible == new Rectangle(0, 100, 1000, 700)), "itens da página e a parte visível");
        True(!Read(Window(new Node { Kind = Kind.Document, Framework = "Chrome" })).HasPage, "o Document de fora do Chrome não é página");

        var many = Window([.. Enumerable.Range(0, 900).Select(i => new Node { Kind = Kind.Button, Name = $"b{i}" })]);
        Equal((400, true), (Read(many).Elements.Count, Read(many).IsCut), "para nos 400");
        True(!Read(Window(new Node { Kind = Kind.Button, Name = "x" })).IsCut, "inteira");
        True(Read(Window([.. Enumerable.Range(0, 9000).Select(_ => new Node())])).IsCut, "para nos 4000 visitados");
        var calls = 0;
        True(Read(many, isLate: () => ++calls > 50) is { IsCut: true, Elements.Count: < 50 }, "para no tempo");
        Node deep = new() { Kind = Kind.Button, Name = "fundo" };
        for (var i = 0; i < 5000; i++) deep = new() { Children = [deep] };
        Equal(0, Read(deep).Elements.Count, "árvore sem fim não estoura");

        TreeReader two = new(1, 400, () => false);
        two.Read(Window(new Node { Kind = Kind.MenuItem, Name = "Abrir" }), Frame);
        two.Read(Window(new Node { Kind = Kind.Button, Name = "Ok" }), Frame);
        Equal("1 item Abrir | 2 button Ok", Text(two), "menu solto e janela, na mesma conta");

        var areas = Read(Window(new() { Kind = Kind.Text, Name = "oi", Area = new(950, 10, 100, 20) }, new() { Kind = Kind.Image, Area = new(0, 0, 900, 700) }, new() { Kind = Kind.Image, Area = new(50, 50, 30, 30) })).Areas;
        Same([new(950, 10, 50, 20), new(50, 50, 30, 30)], areas, "áreas com texto, sem a imagem de fundo");
    }

    private static Node Rolling(int kind, Rectangle area, double? down, double? right = null, params Node[] children) =>
        new() { Kind = kind, Area = area, KnowsScroll = true, VerticalScroll = down, HorizontalScroll = right, Children = children };

    private static string Sides(IEnumerable<ScrollDirection> sides) => string.Join(",", sides.Order());

    private static string Of(TreeReader reader) => string.Join(" | ", reader.Panes.Select(pane => $"{pane.Area.X},{pane.Area.Y},{pane.Area.Width},{pane.Area.Height} {Sides(pane.GoesOn)}"));

    private static void Panes()
    {
        const int pane = 50033, group = 50026;
        foreach (var (down, sides) in new (double, string)[] { (0, "Down"), (0.004, "Down"), (0.5, "Up,Down"), (50, "Up,Down"), (99.9, "Up,Down"), (99.996, "Up"), (100, "Up"), (100.00000000000001, "Up") })
            Equal($"0,0,1000,800 {sides}", Of(Read(Window(Rolling(pane, Frame, down)))), $"painel em {down}%");
        foreach (var (right, sides) in new (double, string)[] { (0, "Right"), (30, "Left,Right"), (100, "Left") })
            Equal($"0,0,1000,800 {sides}", Of(Read(Window(Rolling(pane, Frame, null, right)))), $"para o lado, em {right}%");
        Equal("0,0,1000,800 Down,Right", Of(Read(Window(Rolling(pane, Frame, 0, 0)))), "nos dois sentidos");
        Equal("", Of(Read(Window(Rolling(pane, Frame, null)))), "cabe tudo: não é painel");
        Equal("", Of(Read(Window(new Node { Kind = Kind.Button, Name = "Salvar" }))), "nada que role");
        Equal("Down", Sides(Read(Window(Rolling(pane, new(0, 0, 200, 800), 0), Rolling(pane, new(200, 0, 800, 800), null))).GoesOn), "a janela continua se um painel continua");
        Equal("Up,Down", Sides(Read(Window(Rolling(pane, new(0, 0, 200, 800), 0), Rolling(pane, new(200, 0, 800, 800), 100))).GoesOn), "a soma dos painéis");
        Equal("0,100,1000,700 Up,Down", Of(Read(Window(Rolling(Kind.Document, new(0, 100, 1000, 9000), 20)))), "só a parte que aparece");
        Equal("100,100,300,300 Down | 200,200,200,200 Up,Down",
            Of(Read(Window(Rolling(pane, new(100, 100, 300, 300), 0, null, new Node { Kind = group, Area = new(100, 100, 300, 900), Children = [Rolling(Kind.List, new(200, 200, 500, 500), 50)] })))), "um dentro do outro");
        Equal("", Of(Read(Window(Rolling(pane, new(-10, 100, 10, 300), 0)))), "fora da janela");
        Equal("", Of(Read(Window(Rolling(pane, Rectangle.Empty, 0)))), "sem tamanho");
        Equal("1 field Texto=oi / 10,10,100,20 Down", Text(Read(Window(new Node { Kind = Kind.Edit, Name = "Texto", Value = "oi", KnowsScroll = true, VerticalScroll = 0 }))) + " / "
            + Of(Read(Window(new Node { Kind = Kind.Edit, Name = "Texto", Value = "oi", KnowsScroll = true, VerticalScroll = 0 }))), "um campo de texto comprido também rola");

        Node Row(int top, bool isOffscreen = true, int left = 0) => new() { Kind = Kind.ListItem, Name = $"linha {top}", Area = new(left, top, 400, 30), IsOffscreen = isOffscreen };
        Node List(params Node[] ends) => new() { Kind = Kind.List, Area = new(0, 100, 400, 300), Beyond = ends };
        Equal("0,100,400,300 Down", Of(Read(Window(List(Row(100, false), Row(2000))))), "lista sem o percentual: há linhas abaixo");
        Equal("0,100,400,300 Up", Of(Read(Window(List(Row(-900), Row(370, false))))), "há linhas acima");
        Equal("0,100,400,300 Up,Down", Of(Read(Window(List(Row(-900), Row(2000))))), "dos dois lados");
        Equal("", Of(Read(Window(List(Row(100, false), Row(370, false))))), "a lista inteira à vista");
        Equal("", Of(Read(Window(List(Row(96), Row(374))))), "a margem de uma linha não é continuação");
        Equal("0,100,400,300 Up,Down", Of(Read(Window(List(Row(95), Row(375))))), "passou da margem");
        Equal("", Of(Read(Window(List(Row(2000, left: 700))))), "o que está ao lado não é continuação");
        Equal("", Of(Read(Window(List(new Node { Area = Rectangle.Empty, IsOffscreen = true })))), "sem lugar, não diz nada");
        Equal("", Sides(TreeRules.GoesOn(List(new Node { Area = Rectangle.Empty, IsOffscreen = true }), new(-100, 100, 400, 300), false)), "nem com uma tela à esquerda da principal");
        Equal("", Of(Read(Window(List()))), "lista vazia");
        Equal("0,100,400,300 Down", Of(Read(Window(List(new Node { Kind = group, Area = new(0, 100, 400, 5000) })))), "tudo num grupo só, que passa da borda");
        foreach (var kind in new[] { 50023, 50028, 50036 }) Equal("10,10,100,20 Down", Of(Read(Window(new Node { Kind = kind, Beyond = [new() { Area = new(10, 900, 100, 20), IsOffscreen = true }] }))), $"também em {kind}");
        Equal("", Of(Read(Window(new Node { Kind = group, Beyond = [Row(2000)] }))), "num grupo qualquer não se pergunta");

        Node known = Rolling(Kind.List, new(0, 100, 400, 300), 100), bare = List(Row(2000)), other = new() { Kind = pane, Beyond = [Row(2000)] };
        Node whole = new() { Kind = Kind.List, Area = new(0, 100, 400, 300), KnowsScroll = true, Beyond = [Row(2000)] };
        Equal("0,100,400,300 Up", Of(Read(Window(known, other, whole))), "quem sabe rolar e cabe inteiro não continua");
        Equal((0, 0, 0), (known.Asked, other.Asked, whole.Asked), "só pergunta pelas pontas a quem não diz o percentual e costuma rolar");
        Equal("0,100,1000,700 Down", Of(Read(Window(new Node { Kind = Kind.Document, Name = "Site", Value = "https://a.b", Framework = "Gecko", Area = new(0, 100, 1000, 700), Beyond = [Row(110, false), Row(4000)], Children = [bare] }))), "página do Firefox");
        Equal(0, bare.Asked, "dentro de uma página, cada lista é só texto");
        Equal("1 menu Estado=Acre | 2 item Acre / 10,40,200,300 Down", Text(Read(Window(Open()))) + " / " + Of(Read(Window(Open()))), "uma lista de opções aberta que continua");
        Node Open() => new() { Kind = Kind.ComboBox, Name = "Estado", Expansion = 1, Children = [Rolling(Kind.List, new(10, 40, 200, 300), 0, null, new Node { Kind = Kind.ListItem, Name = "Acre", Area = new(10, 40, 200, 20) })] };
        Equal("0,0,1000,100 Down | 10,40,200,300 Down", Of(Read(Window(Rolling(pane, new(0, 0, 1000, 100), 0, null, Open())))), "aberta, ela passa por cima do painel de onde saiu");
        var twice = new TreeReader(1, 400, () => false);
        twice.Read(Window(List(Row(2000))), Frame);
        twice.Read(Window(Rolling(pane, Frame, 100)), Frame);
        Equal("0,100,400,300 Down | 0,0,1000,800 Up", Of(twice), "menu solto e janela");
    }

    private static void Scrolling()
    {
        Rectangle window = new(100, 100, 1000, 800);
        ScrollPane Pane(int x, int y, int width, int height, params ScrollDirection[] goesOn) => new(new(x, y, width, height), new HashSet<ScrollDirection>(goesOn));
        const ScrollDirection up = ScrollDirection.Up, down = ScrollDirection.Down, left = ScrollDirection.Left, right = ScrollDirection.Right;
        ScrollPane sidebar = Pane(100, 150, 200, 750, down), list = Pane(300, 150, 800, 750, down);
        Equal(new ScrollSpot(null, 500), ScrollSpot.Of(down, window, [sidebar, list], new(150, 400)), "rola onde o mouse está");
        var brief = Pane(300, 150, 800, 200);
        Equal(160.0, ScrollSpot.Of(down, window, [sidebar, brief], new(400, 200)).Distance, "uma lista curta nunca é pulada");
        Equal(80.0, ScrollSpot.Of(right, window, [Pane(300, 150, 100, 700)], new(350, 200)).Distance, "nem para o lado");
        var inner = Pane(400, 200, 300, 100);
        Equal(80.0, ScrollSpot.Of(down, window, [list, inner], new(500, 250)).Distance, "vale o painel de dentro");
        Equal(new Point(200, 525), ScrollSpot.Of(down, window, [Pane(100, 150, 900, 750), sidebar], new(500, 110)).Place, "com o mouse na barra, rola a lista que continua");
        Equal(new Point(700, 525), ScrollSpot.Of(up, window, [sidebar, list], new(3000, 10)).Place, "com o mouse em outra tela, vai até a lista");
        Equal(new Point(700, 525), ScrollSpot.Of(up, window, [Pane(300, 150, 800, 750), Pane(1000, 150, 300, 750)], new(1200, 400)).Place, "e um painel que passa da borda da janela só vale dentro dela");
        Equal(new Point(600, 500), ScrollSpot.Of(up, window, [], new(3000, 10)).Place, "ou até o meio da janela");
        Equal(new ScrollSpot(null, 500), ScrollSpot.Of(down, window, [], new(500, 400)), "sem painéis, como antes");
        Equal(new ScrollSpot(null, 500), ScrollSpot.Of(down, null, [], new(5, 4)), "sem janela");
        Equal(new ScrollSpot(new(700, 525), 500), ScrollSpot.Of(down, window, [sidebar, list], null), "com outra janela embaixo do mouse, vai até a lista maior");
        Equal(new ScrollSpot(null, 500), ScrollSpot.Of(down, null, [], null), "sem janela e sem mouse");
        Equal(new ScrollSpot(null, 160), ScrollSpot.Of(down, null, [brief], new(400, 200)), "sem janela, vale o painel embaixo do mouse");
        Equal(new ScrollSpot(null, 320), ScrollSpot.Of(down, new(0, 0, 800, 400), [], new(10, 10)), "numa janela baixa, a distância é a dela");

        var table = Pane(400, 300, 300, 150, right);
        Equal(new ScrollSpot(null, 500), ScrollSpot.Of(down, window, [list, table], new(500, 350)), "uma tabela que só rola para o lado não encurta a descida");
        Equal(new ScrollSpot(null, 240), ScrollSpot.Of(left, window, [list, table], new(500, 350)), "e é ela que rola para o lado");
        Equal(new ScrollSpot(null, 120), ScrollSpot.Of(down, window, [sidebar, table], new(500, 350)), "sozinha embaixo do mouse, a descida é ali mesmo, e não na lista ao lado");
        Equal(new ScrollSpot(new(550, 375), 120), ScrollSpot.Of(down, window, [table], new(500, 110)), "com o mouse na barra e só ela na janela, vai até ela");

        Equal(320.0, ScrollSpot.Of(down, window, [Pane(300, 150, 800, 600, down)], new(400, 200), scale: 1.5).Distance, "a tela em 150% cabe menos");
        Equal(500.0, ScrollSpot.Of(down, new(0, 0, 3000, 2000), [], new(400, 200), scale: 2).Distance, "e a distância é a mesma para quem olha");

        foreach (var (distance, lines, notches) in new (double, uint, int)[] { (500, 3, 5), (499, 3, 4), (160, 3, 1), (240, 3, 2), (80, 3, 1), (0, 3, 1), (500, 1, 15), (500, 5, 3), (500, 100, 1), (500, uint.MaxValue, 1), (500, 0, 5) })
            Equal(notches, InputPlan.Notches(distance, lines), $"dentes da roda para {distance} com {lines} linhas em cada um");
        Equal((2, 5), (InputPlan.Scroll(down, 2).Length, InputPlan.Scroll(up, 5).Length), "um evento por dente");
    }

    // --- elemento de verdade, com um IUIAutomationElement de mentira

    private class FakeElement : System.Reflection.DispatchProxy
    {
        public Dictionary<int, object> Properties = [];
        public Dictionary<string, object?> Answers = [];

        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IUIAutomationElement.GetCachedPropertyValueEx))
            {
                args![2] = Properties.TryGetValue((int)args[0]!, out var value)
                    ? value switch
                    {
                        bool flag => System.Runtime.InteropServices.Marshalling.ComVariant.Create(flag),
                        int number => System.Runtime.InteropServices.Marshalling.ComVariant.Create(number),
                        double real => System.Runtime.InteropServices.Marshalling.ComVariant.Create(real),
                        _ => System.Runtime.InteropServices.Marshalling.ComVariant.Create((string)value),
                    }
                    : default(System.Runtime.InteropServices.Marshalling.ComVariant);
                return 0;
            }
            if (!Answers.TryGetValue(method.Name, out var answer))
            {
                var type = method.GetParameters()[^1].ParameterType.GetElementType()!;
                args![^1] = type.IsValueType ? RuntimeHelpers.GetUninitializedObject(type) : null;
                return Automation.NotAvailable;
            }
            args![^1] = answer;
            return 0;
        }
    }

    private static AutomationNode Made(Dictionary<string, object?> answers, Dictionary<int, object>? properties = null)
    {
        var element = System.Reflection.DispatchProxy.Create<IUIAutomationElement, FakeElement>();
        ((FakeElement)(object)element).Answers = answers;
        ((FakeElement)(object)element).Properties = properties ?? [];
        return new(null!, element, isWhole: true, hasLink: false, _ => { });
    }

    private static void Nodes()
    {
        var node = Made(new() { ["CachedControlType"] = Kind.CheckBox, ["CachedName"] = "Lembrar", ["CachedIsPassword"] = 0, ["CachedIsEnabled"] = 0,
            ["CachedBoundingRectangle"] = new RECT { Left = -10, Top = 20, Right = 90, Bottom = 50 } },
            new() { [30086] = 1, [30045] = "valor", [30079] = true, [30070] = 3, [30031] = true });
        Equal((Kind.CheckBox, "Lembrar", "", false, false), (node.Kind, node.Name, node.Help, node.IsEnabled, node.IsPassword), "propriedades lidas");
        Equal(new Rectangle(-10, 20, 100, 30), node.Area, "retângulo");
        Equal((1, true, 3, true, "valor"), (node.Toggle, node.IsSelected, node.Expansion, node.IsInvokable, node.Value), "valores dos padrões");
        var bare = Made([]);
        Equal((null, null, null, false), (bare.Toggle, bare.IsSelected, bare.Expansion, bare.IsInvokable), "o que ele não sabe fazer");
        Equal((true, "", true, 0), (bare.IsPassword, bare.Value, bare.IsEnabled, bare.Children.Count), "sem resposta, conta como senha");
        Equal((false, null, null, 0), (bare.KnowsScroll, bare.VerticalScroll, bare.HorizontalScroll, bare.Ends.Count), "o que não rola");
        var half = Made([], new() { [30058] = true, [30055] = 40.5, [30057] = false, [30053] = -1.0 });
        Equal((true, 40.5, null), (half.KnowsScroll, half.VerticalScroll, half.HorizontalScroll), "rola para baixo, e não para o lado");
        var still = Made([], new() { [30058] = false, [30055] = -1.0, [30057] = false, [30053] = -1.0 });
        Equal((true, null, null), (still.KnowsScroll, still.VerticalScroll, still.HorizontalScroll), "sabe rolar, mas cabe tudo");
        Equal(null, Made([], new() { [30058] = true, [30055] = -1.0 }).VerticalScroll, "sem dizer em que ponto está");
        Equal(null, Made([], new() { [30058] = false, [30055] = 0.0 }).VerticalScroll, "o que não rola não tem ponto");
        Equal(12.0, Made([], new() { [30057] = true, [30053] = 12.0 }).HorizontalScroll, "rola para o lado");
        Equal("", Made(new() { ["CachedIsPassword"] = 1 }, new() { [30045] = "segredo" }).Value, "senha nunca é lida");
        Equal(5000, Made(new() { ["CachedIsPassword"] = 0 }, new() { [30045] = new string('a', 90_000) }).Value.Length, "valor enorme é cortado");
    }

    private static void Pressing()
    {
        Same([10000, 10015, 10010, 10005], PressRules.WaysFor(Kind.Button), "botão");
        Same([10015, 10000], PressRules.WaysFor(Kind.CheckBox), "caixa");
        Same([10010], PressRules.WaysFor(Kind.TabItem), "aba"); Same([10005], PressRules.WaysFor(Kind.ComboBox), "caixa de opções");
        Equal(0, PressRules.WaysFor(Kind.Edit).Length, "campo é com o mouse");
        True(PressRules.PrefersMouse(Kind.ListItem) && !PressRules.PrefersMouse(Kind.Button), "item de lista prefere o mouse");
        True(PressRules.IsSameText("a\r\nb\r", "a\nb"), "quebras de linha"); True(!PressRules.IsSameText("a", "b"), "texto diferente");
        Same([new KeyCombo(0x41, KeyCombo.Modifier.Control)], PressRules.SelectAll("notepad"), "selecionar tudo");
        Same([new KeyCombo(0x24, KeyCombo.Modifier.Control), new(0x23, KeyCombo.Modifier.Control | KeyCombo.Modifier.Shift)], PressRules.SelectAll("winword"), "selecionar tudo no Word");
    }

    private static void Aliases()
    {
        InstalledApp notepad = new("Bloco de Notas", "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"), settings = new("Settings", "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"), chrome = new("Google Chrome", "Chrome", @"C:\chrome.exe");
        var index = AppAliases.Index([notepad, settings, chrome]);
        foreach (var name in new[] { "Bloco de Notas", "bloco de notas", "Notepad", "NOTEPAD" }) Equal(notepad, index.GetValueOrDefault(name), name);
        foreach (var name in new[] { "Configurações", "configuracoes", "Ajustes", "Settings" }) Equal(settings, index.GetValueOrDefault(name), name);
        Equal(null, index.GetValueOrDefault("Calculadora"), "app que não está instalado não ganha apelido");
        InstalledApp own = new("Ajustes", "outro");
        Equal(own, AppAliases.Index([settings, own])["Ajustes"], "nome de verdade ganha do apelido");
        True(notepad.IsPackaged && !chrome.IsPackaged, "app da Loja");
        True(AppAliases.IsWorthListing(chrome), "app comum");
        foreach (var app in new InstalledApp[] { new("Desinstalar Foo", "a"), new("Uninstall Foo", "a"), new("Site do Foo", "https://foo.com"), new("Manual", "a", @"C:\foo\manual.pdf"), new("Ajuda", @"{x}\foo.chm"), new("", "a") })
            True(!AppAliases.IsWorthListing(app), $"fora da lista: {app.Name}");
    }

    private static void Behind()
    {
        Dictionary<nint, int> owners = new() { [1] = 7, [2] = 7, [3] = 8, [4] = 9 };
        Equal(4, AppInUse.FirstBehind(7, [1, 2, 3, 4], x => owners[x], x => x != 3), "pula as próprias e as que não são de app");
        Equal(0, AppInUse.FirstBehind(7, [1, 2], x => owners[x], _ => true), "não há ninguém atrás");
    }

    // --- fila

    private sealed class Tool { public int Thread = Environment.CurrentManagedThreadId; }

    private static async Task Worker()
    {
        var opened = 0;
        var refuses = true;
        TimedWorker<Tool> worker = new("prova", () => { if (refuses) throw new HandsException("não abriu"); opened++; return new(); }, _ => { }, run => run());
        var second = TimeSpan.FromSeconds(1);
        await Throws<HandsException>(worker.Run(_ => 1, second), "erro ao abrir chega a quem pediu");
        refuses = false;
        Equal(5, await worker.Run(_ => 5, second), "e a próxima vez tenta de novo");
        var thread = await worker.Run(tool => tool.Thread, second);
        Equal(thread, await worker.Run(_ => Environment.CurrentManagedThreadId, second), "mesma thread");
        await Throws<InvalidOperationException>(worker.Run<int>(_ => throw new InvalidOperationException(), second), "erro do trabalho");
        Equal(6, await worker.Run(_ => 6, second), "segue depois de um erro");

        using ManualResetEventSlim gate = new();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Throws<TimeoutException>(worker.Run(_ => { gate.Wait(); return 0; }, TimeSpan.FromMilliseconds(100)), "app travado");
        True(clock.ElapsedMilliseconds < 1000, "não segura quem pediu");
        True(thread != await worker.Run(_ => Environment.CurrentManagedThreadId, second), "thread nova depois do travamento");
        Equal(2, opened, "com a sua própria ferramenta");
        gate.Set();

        // Um clique de que já se desistiu não pode acontecer depois.
        using ManualResetEventSlim other = new();
        using CancellationTokenSource cancel = new();
        var stuck = worker.Run(_ => { other.Wait(); return 0; }, TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        var clicked = false;
        var click = worker.Run(_ => clicked = true, second, cancel.Token);
        cancel.Cancel();
        await Throws<OperationCanceledException>(click, "cancelado na fila");
        clock.Restart();
        var late = worker.Run(_ => clicked = true, second);
        await Throws<TimeoutException>(late, "cansou de esperar a vez");
        True(clock.Elapsed is { TotalSeconds: > 2.5 and < 4 }, "espera 3 s pela vez");
        other.Set();
        await stuck;
        await Task.Delay(100);
        True(!clicked, "nenhum dos dois cliques aconteceu");
    }

    private static async Task Throws<TError>(Task work, string what) where TError : Exception
    {
        try { await work; True(false, $"{what}: não falhou"); }
        catch (Exception error) { True(error is TError, $"{what}: veio {error.GetType().Name}"); }
    }
}
