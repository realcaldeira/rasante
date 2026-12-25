using System.Drawing;
using System.Runtime.InteropServices;
using Rasante.Core;

namespace Rasante.Hands;

/// <summary>O INPUT do Windows. MOUSEINPUT é o maior dos dois e dá o tamanho; o do teclado ocupa o mesmo espaço.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct INPUT
{
    public uint Kind;
    public Union Data;

    [StructLayout(LayoutKind.Explicit)]
    public struct Union
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyInput Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyInput
    {
        public ushort Key, Scan;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }
}

/// <summary>Monta os eventos de mouse e teclado, sem mandar nenhum. Todos saem marcados, para não serem confundidos com a pessoa.</summary>
internal static class InputPlan
{
    public const nuint Mark = 0x52415341;
    public const ushort Enter = 0x0D, Backspace = 0x08, Home = 0x24, End = 0x23, LetterA = 0x41;
    /// <summary>Uma tecla que não existe em teclado nenhum. No meio de um Alt ou Windows solto, impede que o menu abra.</summary>
    public const ushort NoKey = 0xE8;
    public const ushort Shift = 0xA0, Control = 0xA2, Alt = 0xA4, Windows = 0x5B;

    private const uint Keyboard = 1;
    private const uint Move = 0x1, LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10, Wheel = 0x800, SideWheel = 0x1000, WholeDesktop = 0x4000, Absolute = 0x8000;
    private const uint Extended = 0x1, KeyUp = 0x2, Unicode = 0x4;
    /// <summary>Um dente da roda. Há apps que só contam eventos, por isso cada dente vai no seu.</summary>
    private const int Notch = 120, NotchDistance = 100;
    private const uint UsualLines = 3;

    /// <summary>Todos os modificadores, dos dois lados do teclado.</summary>
    public static readonly ushort[] AllModifiers = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C];

    /// <summary>
    /// O Windows recebe a posição de 0 a 65535 na área de todas as telas juntas. Vai o meio do pixel, que cai nele tanto se o
    /// Windows cortar a conta quanto se arredondar.
    /// </summary>
    public static INPUT MoveTo(Point point, Rectangle desktop) => Mouse(Move | Absolute | WholeDesktop,
        Scale(point.X - desktop.X, desktop.Width), Scale(point.Y - desktop.Y, desktop.Height));

    private static int Scale(int distance, int length) =>
        length <= 0 ? 0 : (int)Math.Clamp((2L * Math.Clamp(distance, 0, length - 1) + 1) * 32768 / length, 0, 65535);

    /// <param name="isSwapped">Se a pessoa trocou os botões do mouse. O evento é do botão físico, e o clique tem de ser o que ela vê.</param>
    public static INPUT[] Click(Point point, Rectangle desktop, bool isSwapped, MouseClick click = MouseClick.Single)
    {
        var usesRight = (click == MouseClick.Right) != isSwapped;
        INPUT[] once = [Mouse(usesRight ? RightDown : LeftDown), Mouse(usesRight ? RightUp : LeftUp)];
        // Os dois cliques vão juntos: é pelo intervalo entre eles que o Windows sabe que fazem par.
        return click == MouseClick.Double ? [MoveTo(point, desktop), .. once, .. once] : [MoveTo(point, desktop), .. once];
    }

    public static INPUT[] Grab(Point point, Rectangle desktop, bool isSwapped) => [MoveTo(point, desktop), Mouse(isSwapped ? RightDown : LeftDown)];
    public static INPUT[] Drop(Point point, Rectangle desktop, bool isSwapped) => [MoveTo(point, desktop), Mouse(isSwapped ? RightUp : LeftUp)];

    /// <summary>O caminho de um arrasto, sem o ponto de partida. Os apps só percebem que algo foi arrastado se o ponteiro passar por ele.</summary>
    public static IEnumerable<Point> Way(Point start, Point end, int moves)
    {
        for (var move = 1; move <= moves; move++)
            yield return new(start.X + (int)((long)(end.X - start.X) * move / moves), start.Y + (int)((long)(end.Y - start.Y) * move / moves));
    }

    public static int Notches(double distance, uint lines) => Math.Max(1, (int)(distance * UsualLines / ((double)NotchDistance * (lines == 0 ? UsualLines : lines))));

    public static INPUT[] Scroll(ScrollDirection direction, int notches)
    {
        var amount = direction is ScrollDirection.Up or ScrollDirection.Right ? Notch : -Notch;
        return [.. Enumerable.Repeat(Mouse(ScrollSpot.IsSideways(direction) ? SideWheel : Wheel, data: unchecked((uint)amount)), notches)];
    }

    /// <summary>Um evento que não faz nada. Serve para o Windows contar o Rasante como quem mexeu por último e deixá-lo trocar a janela.</summary>
    public static INPUT Nothing => Mouse(0);

    public static INPUT[] Press(KeyCombo combo, Func<ushort, ushort> scanOf)
    {
        ushort[] held = [.. Held(combo.Modifiers)];
        return
        [
            .. held.Select(key => Key(key, true, scanOf)),
            Key(combo.KeyCode, true, scanOf), Key(combo.KeyCode, false, scanOf),
            .. held.Reverse().Select(key => Key(key, false, scanOf)),
        ];
    }

    private static IEnumerable<ushort> Held(KeyCombo.Modifier modifiers)
    {
        if (modifiers.HasFlag(KeyCombo.Modifier.Control)) yield return Control;
        if (modifiers.HasFlag(KeyCombo.Modifier.Alt)) yield return Alt;
        if (modifiers.HasFlag(KeyCombo.Modifier.Shift)) yield return Shift;
        if (modifiers.HasFlag(KeyCombo.Modifier.Windows)) yield return Windows;
    }

    /// <summary>Solta o que a pessoa está segurando: com Ctrl apertado, uma letra digitada vira atalho.</summary>
    public static INPUT[] Release(IReadOnlyCollection<ushort> held, Func<ushort, ushort> scanOf)
    {
        if (held.Count == 0) return [];
        var opensMenu = held.Any(key => key is 0xA4 or 0xA5 or 0x5B or 0x5C);
        return
        [
            .. opensMenu ? [Key(NoKey, true, scanOf), Key(NoKey, false, scanOf)] : Array.Empty<INPUT>(),
            .. held.Select(key => Key(key, false, scanOf)),
        ];
    }

    /// <summary>
    /// O texto em levas pequenas, para o app acompanhar. Uma quebra de linha vira Enter, e um emoji, que ocupa dois lugares,
    /// nunca fica metade em cada leva.
    /// </summary>
    public static IEnumerable<INPUT[]> Type(string text, int size, Func<ushort, ushort> scanOf)
    {
        List<INPUT> events = [];
        var count = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var letter = text[index];
            if (letter == '\r' && index + 1 < text.Length && text[index + 1] == '\n') continue;
            if (letter is '\r' or '\n') events.AddRange([Key(Enter, true, scanOf), Key(Enter, false, scanOf)]);
            else events.AddRange([Letter(letter, true), Letter(letter, false)]);
            count++;
            var isHalf = char.IsHighSurrogate(letter) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]);
            if (count < size || isHalf) continue;
            yield return [.. events];
            events.Clear();
            count = 0;
        }
        if (events.Count > 0) yield return [.. events];
    }

    private static INPUT Letter(char letter, bool isDown) => new()
    {
        Kind = Keyboard,
        Data = { Key = new() { Scan = letter, Flags = Unicode | (isDown ? 0 : KeyUp), ExtraInfo = Mark } },
    };

    public static INPUT Key(ushort key, bool isDown, Func<ushort, ushort> scanOf) => new()
    {
        Kind = Keyboard,
        Data = { Key = new() { Key = key, Scan = scanOf(key), Flags = (IsExtended(key) ? Extended : 0) | (isDown ? 0 : KeyUp), ExtraInfo = Mark } },
    };

    /// <summary>As teclas que o teclado manda com o prefixo E0. Sem ele, uma seta seria a do teclado numérico.</summary>
    private static bool IsExtended(ushort key) =>
        key is >= 0x21 and <= 0x28 or 0x2C or 0x2D or 0x2E or 0x5B or 0x5C or 0x5D or 0x6F or 0x90 or 0xA3 or 0xA5;

    private static INPUT Mouse(uint flags, int x = 0, int y = 0, uint data = 0) => new()
    {
        Data = { Mouse = new() { X = x, Y = y, Data = data, Flags = flags, ExtraInfo = Mark } },
    };
}
