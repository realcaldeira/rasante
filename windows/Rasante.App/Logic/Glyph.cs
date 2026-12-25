namespace Rasante.App;

/// <summary>Os desenhos pequenos, num quadro de 24 por 24. São próprios porque a fonte de ícones do Windows muda de uma versão para outra.</summary>
/// <param name="Fill">O que é preenchido.</param>
/// <param name="Line">O que é só traço, com as pontas redondas.</param>
/// <param name="Cut">Traço por cima, na cor de fundo.</param>
public sealed record Glyph(string Fill = "", string Line = "", double Weight = 1.8, string Cut = "", double CutWeight = 2)
{
    private const string Capsule = "M 12,2.5 A 3.2,3.2 0 0 1 15.2,5.7 L 15.2,11 A 3.2,3.2 0 0 1 8.8,11 L 8.8,5.7 A 3.2,3.2 0 0 1 12,2.5 Z";
    private const string Stand = "M 5.5,10.8 A 6.5,6.5 0 0 0 18.5,10.8 M 12,17.4 L 12,21 M 8.4,21.2 L 15.6,21.2";

    public static readonly Glyph Microphone = new(Capsule, Stand);
    public static readonly Glyph MicrophoneOutline = new("", Capsule + " " + Stand, 1.6);
    public static readonly Glyph MicrophoneOff = new("", Capsule + " " + Stand + " M 4,3 L 20,21", 1.6);
    public static readonly Glyph Person = new("M 12,6.2 A 3.1,3.1 0 0 1 12,12.4 A 3.1,3.1 0 0 1 12,6.2 Z M 5.9,18.6 C 7,15.6 9.2,14.2 12,14.2 C 14.8,14.2 17,15.6 18.1,18.6 C 16.5,20.1 14.4,21 12,21 C 9.6,21 7.5,20.1 5.9,18.6 Z",
        "M 12,2.8 A 9.2,9.2 0 0 1 12,21.2 A 9.2,9.2 0 0 1 12,2.8 Z", 1.6);
    public static readonly Glyph Download = new("", "M 12,3.5 L 12,15 M 7.2,10.6 L 12,15.4 L 16.8,10.6 M 4.8,20.2 L 19.2,20.2");
    public static readonly Glyph Done = new("M 12,2 A 10,10 0 0 1 12,22 A 10,10 0 0 1 12,2 Z", Cut: "M 7.6,12.4 L 10.7,15.6 L 16.6,8.9", CutWeight: 2.2);
    public static readonly Glyph Warning = new("M 12,4 L 21,19.6 L 3,19.6 Z", "M 12,4 L 21,19.6 L 3,19.6 Z", 2.6, "M 12,9.6 L 12,14 M 12,17.4 L 12,17.5", 2.1);
    public static readonly Glyph Hand = new("M 7.3,11 L 18.6,11 L 18.6,15.6 C 18.6,19.6 16.1,22.4 12.7,22.4 C 10.2,22.4 8.8,21.4 7.4,19.3 L 7.3,16 Z",
        "M 8.5,14 L 8.5,5.6 M 11.5,12 L 11.5,3.4 M 14.5,12 L 14.5,4.4 M 17.4,13 L 17.4,7.4 M 8.6,19 L 4.7,13.6", 2.4);
    public static readonly Glyph Pencil = new("M 4,20 L 5,15.4 L 15.4,5 L 19,8.6 L 8.6,19 Z M 16.6,3.8 L 17.7,2.7 A 1.4,1.4 0 0 1 19.7,2.7 L 21.3,4.3 A 1.4,1.4 0 0 1 21.3,6.3 L 20.2,7.4 Z");
    public static readonly Glyph Eye = new("M 12,8.6 A 3.4,3.4 0 0 1 12,15.4 A 3.4,3.4 0 0 1 12,8.6 Z",
        "M 1.8,12 C 4.4,7.4 8,5 12,5 C 16,5 19.6,7.4 22.2,12 C 19.6,16.6 16,19 12,19 C 8,19 4.4,16.6 1.8,12 Z", 2.2);
    public static readonly Glyph Keyboard = new("", "M 4.8,6 L 19.2,6 A 2.4,2.4 0 0 1 21.6,8.4 L 21.6,15.6 A 2.4,2.4 0 0 1 19.2,18 L 4.8,18 A 2.4,2.4 0 0 1 2.4,15.6 L 2.4,8.4 A 2.4,2.4 0 0 1 4.8,6 Z M 6.6,10 L 6.7,10 M 10.2,10 L 10.3,10 M 13.7,10 L 13.8,10 M 17.3,10 L 17.4,10 M 8.4,14.2 L 15.6,14.2");
    public static readonly Glyph Steps = new("", "M 3.2,6.4 L 5,8.2 L 8.2,4.6 M 3.2,16.6 L 5,18.4 L 8.2,14.8 M 12,6.6 L 21,6.6 M 12,16.8 L 21,16.8");
    public static readonly Glyph Spark = new("M 10,3.6 C 10.9,9 12.6,10.7 18,11.6 C 12.6,12.5 10.9,14.2 10,19.6 C 9.1,14.2 7.4,12.5 2,11.6 C 7.4,10.7 9.1,9 10,3.6 Z M 18.6,2.6 C 19,5 19.7,5.7 22.1,6.1 C 19.7,6.5 19,7.2 18.6,9.6 C 18.2,7.2 17.5,6.5 15.1,6.1 C 17.5,5.7 18.2,5 18.6,2.6 Z");
    public static readonly Glyph Tick = new("", "M 5,12.6 L 10,17.4 L 19.2,6.8", 3.4);
    public static readonly Glyph Down = new("", "M 7.5,10 L 12,14.4 L 16.5,10", 2.4);
    public static readonly Glyph More = new("", "M 5.6,12 L 5.7,12 M 12,12 L 12.1,12 M 18.3,12 L 18.4,12", 3.2);
    public static readonly Glyph Minimize = new("", "M 7,12 L 17,12", 1.1);
    public static readonly Glyph Close = new("", "M 7,7 L 17,17 M 17,7 L 7,17", 1.1);
}
