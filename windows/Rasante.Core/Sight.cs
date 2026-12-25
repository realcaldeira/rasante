namespace Rasante.Core;

public enum SightRefusal { Passwords, Failed }

/// <summary>Por que não dá para olhar a tela agora. A mensagem aparece para a pessoa.</summary>
public sealed class SightRefusedException(SightRefusal reason) : Exception(reason switch
{
    SightRefusal.Passwords => Tr("Há um app de senhas à vista, e assim eu não olho a tela. Esconda ele e peça de novo.", "A password app is showing, so I won't look at the screen. Hide it and ask again."),
    _ => Tr("Não consegui ver a tela agora. Peça de novo.", "I couldn't see the screen just now. Ask again."),
})
{
    public SightRefusal Reason { get; } = reason;
}

/// <summary>Um ponto da tela, contado de cima para baixo a partir da tela principal, como o do mouse.</summary>
public readonly record struct Place(double X, double Y);

/// <summary>Algo que só se acha olhando. As medidas contam de cima para baixo, a partir da tela principal, como as do mouse.</summary>
/// <param name="Area">Sem tamanho quando é só um ponto.</param>
public sealed record Spot(string Name, Area Area, MouseClick Button = MouseClick.Single)
{
    private const double SmallestSide = 48;

    internal Place Center => new(Area.X + Area.Width / 2, Area.Y + Area.Height / 2);

    /// <summary>A área a contornar. Um ponto sozinho não se vê.</summary>
    internal Area Outline
    {
        get
        {
            double width = Math.Max(Area.Width, SmallestSide), height = Math.Max(Area.Height, SmallestSide);
            return new(Center.X - width / 2, Center.Y - height / 2, width, height);
        }
    }

    /// <summary>O nome que o modelo deu, com o do botão de verdade embaixo do ponto quando ele diz mais alguma coisa.</summary>
    internal string FullName(string under) =>
        string.Join(", ", new[] { Name, $" {string.Join(' ', Words(Name))} ".Contains($" {string.Join(' ', Words(under))} ") || Words(under).Length == 0 ? "" : under }.Where(name => name != ""));
}

/// <summary>A foto de uma tela. Só existe na memória, enquanto o pedido dura.</summary>
/// <param name="frame">O lugar desta tela entre as outras.</param>
/// <param name="grays">A tela em cinza e bem pequena, para saber se ela mudou.</param>
/// <param name="isCloseUp">Se é só um pedaço da tela, visto de perto.</param>
/// <param name="showsMouse">Se um anel marca onde o mouse está.</param>
public sealed class ScreenPhoto(byte[] jpeg, int width, int height, Area frame, short[] grays, bool isCloseUp = false, bool showsMouse = false)
{
    /// <summary>Em grays, o que o próprio Rasante desenhou.</summary>
    public const short Own = -1;
    /// <summary>O lado, em pontos da foto, de cada quadradinho de grays.</summary>
    public const int Cell = 4;
    /// <summary>Um cursor piscando ou o relógio mudando ficam abaixo disto.</summary>
    private const int FewestChanged = 5, SmallestChange = 20;
    /// <summary>Os limites do modelo. Uma foto maior seria encolhida lá, e os pontos dele não bateriam com os da tela.</summary>
    private const int LongestSide = 2576, MostTiles = 4784, Tile = 28;
    /// <summary>Na medição, com 1456 pontos ele acertou 49 de 50 lugares, o mesmo que com 1920. Numa tela muito larga, isso é pouco.</summary>
    private const double UsualSide = 1456, SmallestScale = 0.55;
    /// <summary>Quanto um ponto pode cair fora da foto e ainda ser a borda dela.</summary>
    private const double Slack = 0.02;

    private readonly short[] grays = grays;
    public byte[] Jpeg { get; } = jpeg;
    public int Width { get; } = width;
    public int Height { get; } = height;
    public Area Frame { get; } = frame;
    public bool IsCloseUp { get; } = isCloseUp;
    public bool ShowsMouse { get; } = showsMouse;

    internal ScreenPhoto InThousandths => new(Jpeg, 1000, 1000, Frame, grays, IsCloseUp, ShowsMouse);

    /// <summary>O tamanho da foto para uma tela deste tamanho, medida como a pessoa a vê, sem contar o aumento que ela escolheu.</summary>
    public static (int Width, int Height) SizeFor(double width, double height)
    {
        var longest = Math.Max(Math.Max(width, height), 1);
        return Fitting(width, height, Math.Min(1, Math.Max(UsualSide / longest, SmallestScale)));
    }

    /// <summary>O tamanho da foto de um pedaço da tela. scale é quantos pontos da foto saem de cada ponto dele.</summary>
    public static (int Width, int Height) CloseUpSize(double width, double height, double scale) => Fitting(width, height, scale);

    private static (int Width, int Height) Fitting(double width, double height, double scale)
    {
        scale = Math.Min(scale, LongestSide / Math.Max(Math.Max(width, height), 1));
        while (true)
        {
            int across = Side(width * scale), down = Side(height * scale);
            if ((across + Tile - 1) / Tile * ((down + Tile - 1) / Tile) <= MostTiles) return (across, down);
            scale *= 0.99;
        }
        static int Side(double length) => Math.Max(1, (int)Math.Round(length, MidpointRounding.AwayFromZero));
    }

    /// <summary>O ponto da foto em que fica um lugar da tela. null se ele está fora dela.</summary>
    internal Place? PixelOf(Place place)
    {
        if (place.X < Frame.X || place.X >= Frame.MaxX || place.Y < Frame.Y || place.Y >= Frame.MaxY) return null;
        return new(Math.Round((place.X - Frame.X) / Frame.Width * Width, MidpointRounding.AwayFromZero), Math.Round((place.Y - Frame.Y) / Frame.Height * Height, MidpointRounding.AwayFromZero));
    }

    /// <summary>Onde fica na tela um ponto da foto. null quando ele cai longe dela.</summary>
    internal Place? PlaceOf(double x, double y)
    {
        double across = x / Width, down = y / Height;
        if (across is not (>= -Slack and <= 1 + Slack) || down is not (>= -Slack and <= 1 + Slack)) return null;
        // O último ponto da tela, e não o primeiro da tela ao lado.
        return new(Frame.X + Math.Clamp(across * Frame.Width, 0, Frame.Width - 1), Frame.Y + Math.Clamp(down * Frame.Height, 0, Frame.Height - 1));
    }

    internal bool HasChanged(ScreenPhoto before)
    {
        if (grays.Length != before.grays.Length) return true;
        var changed = 0;
        for (var index = 0; index < grays.Length; index++)
        {
            short now = grays[index], then = before.grays[index];
            if (now == Own || then == Own || Math.Abs(now - then) <= SmallestChange) continue;
            if (++changed == FewestChanged) return true;
        }
        return false;
    }
}

public sealed partial class ReflexParser
{
    private const int FirstWords = 4;

    /// <summary>Se o pedido fala de algo que só se acha olhando. Conversa sobre "a blusa azul" não conta: falta o pedido.</summary>
    internal bool NeedsEyes(Heard heard) => heard.Readings.Any(reading =>
    {
        var said = Words(reading.AsCount ?? reading.Text);
        var isQuestion = IsQuestion(said);
        var start = said.Take(FirstWords).ToArray();
        if (start.Any(PlaceWords.Contains) && !IsDictation(said)) return true;
        var isAsking = isQuestion || start.Any(LookingWords.Contains) && !IsDictation(said);
        if (isAsking && said.Any(MovingWords.Contains)) return true;
        return said.Any(VisualWords.Contains) && (isQuestion || !IsDictation(said))
            && start.Any(word => RequestVerbs.Contains(word) || NounLikeVerbs.Contains(word) || LookingWords.Contains(word));
    });

    /// <summary>"O que diz esse gráfico" é uma pergunta. "Diz que a blusa é azul" é um texto para escrever.</summary>
    private static bool IsQuestion(string[] said) => IsEnglish ? said is ["what" or "whats" or "which", ..] : said is ["que", ..] or ["o" or "para" or "por", "que", ..];

    /// <summary>Se a frase aponta para algo com o mouse, como em "o que é isso aqui".</summary>
    internal bool PointsWithMouse(Heard heard) =>
        heard.Readings.Any(reading => Words(reading.Text) is var said && said.Any(HereWords.Contains) && (IsQuestion(said) || !IsDictation(said)));

    /// <summary>"Esta" fica de fora: quase sempre é "está".</summary>
    private static readonly Worded HereWords = new(
        ["aqui", "isso", "isto", "esse", "essa", "este", "nesse", "nessa", "neste", "nesta", "disso", "disto", "desse", "dessa", "deste", "desta"],
        ["here", "this", "that", "these", "those"]);
    /// <summary>Arrastar, desenhar e ensinar pedem um lugar na foto.</summary>
    private static readonly Worded PlaceWords = new(
    [
        "arrasta", "arraste", "arrastar", "desenha", "desenhe", "desenhar", "rabisca", "rabisque", "circula", "circule", "circular", "contorna", "contorne",
        "sublinha", "sublinhe", "risca", "risque", "ensina", "ensine", "ensinar",
    ],
    [
        "drag", "draw", "sketch", "doodle", "circle", "outline", "underline", "teach",
    ]);
    private static readonly Worded MovingWords = new(
        ["video", "filme", "animacao", "jogo", "andando", "mexendo", "movendo", "girando", "piscando", "correndo", "passando", "acontecendo", "miuda", "miudo", "letrinha", "letrinhas"],
        ["video", "movie", "animation", "game", "walking", "moving", "spinning", "blinking", "running", "passing", "happening", "tiny", "playing"]);
    private static readonly Worded LookingWords = new(
    [
        "mostra", "mostre", "acha", "ache", "encontra", "encontre", "pega", "pegue", "joga", "jogue", "qual", "quais", "quanto", "quantos", "quantas",
        "onde", "cade", "que", "quem", "como", "ve", "veja", "olha", "olhe", "le", "leia",
    ],
    [
        "show", "find", "locate", "get", "grab", "which", "what", "how", "where", "who", "see", "look", "read", "is", "are", "does",
    ]);
    /// <summary>"Rosa" fica de fora: quase sempre é nome de gente.</summary>
    private static readonly Worded VisualWords = new(
    [
        "azul", "azuis", "vermelho", "vermelha", "vermelhos", "vermelhas", "verde", "verdes", "amarelo", "amarela", "amarelos", "amarelas",
        "laranja", "roxo", "roxa", "preto", "preta", "branco", "branca", "cinza", "marrom", "colorido", "colorida", "cor", "cores",
        "circulo", "circulos", "bolinha", "bolinhas", "bola", "quadrado", "quadrados", "quadradinho", "triangulo", "retangulo", "estrela", "estrelinha",
        "seta", "setinha", "coracao", "coracaozinho", "engrenagem", "lupa", "sininho", "desenho", "figura", "imagem", "imagens", "foto", "fotos",
        "icone", "icones", "simbolo", "logo", "logotipo", "grafico", "graficos", "mapa", "tela", "aparece", "aparecendo", "vendo",
    ],
    [
        "blue", "red", "green", "yellow", "orange", "purple", "black", "white", "gray", "grey", "brown", "pink", "colorful", "colored", "color", "colors", "colour", "circle", "circles",
        "dot", "dots", "ball", "square", "squares", "triangle", "rectangle", "star", "arrow", "heart", "gear", "cog", "magnifier", "magnifying", "bell", "drawing", "figure", "image",
        "images", "picture", "pictures", "photo", "photos", "icon", "icons", "symbol", "logo", "chart", "charts", "graph", "graphs", "map", "screen", "appears", "showing", "seeing",
    ]);
}

internal static class Showing
{
    /// <summary>Se o pedido pode ser de mostrar, ensinar, desenhar ou vigiar.</summary>
    internal static bool IsAboutShowing(this BrainRequest request) => request.Photos.Count > 0 || request.Pointer is not null
        || new[] { request.Utterance, request.OtherReading, request.Pending?.Request }.OfType<string>().Concat(request.Later).Any(SpeaksOfShowing);

    internal static bool SpeaksOfShowing(string text) => Words(text) is var said && (said.Any(ShowingWords.Contains) || (IsEnglish ? said is ["when" or "whenever" or "once", ..] or ["as", "soon", "as", ..] : said is ["quando", ..] or ["assim", "que", ..]));

    private static readonly Worded ShowingWords = new(
    [
        "mostra", "mostre", "mostrar", "ensina", "ensine", "ensinar", "guia", "guie", "passo", "explica", "explique", "aponta", "aponte", "destaca", "destaque",
        "desenha", "desenhe", "desenhar", "desenho", "desenhos", "rabisca", "rabisque", "circula", "circule", "contorna", "contorne", "sublinha", "sublinhe", "risca", "risque",
        "seta", "setas", "avisa", "avise", "avisar", "chama", "chame", "vigia", "vigie", "olho", "aproxima", "aproxime",
    ],
    [
        "show", "showing", "teach", "guide", "step", "steps", "explain", "point", "highlight", "draw", "drawing", "drawings", "sketch", "circle", "outline", "underline", "arrow", "arrows",
        "notify", "warn", "alert", "call", "watch", "tell", "zoom", "remind",
    ]);
}
