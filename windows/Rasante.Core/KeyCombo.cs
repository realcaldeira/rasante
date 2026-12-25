namespace Rasante.Core;

/// <summary>
/// Um atalho já interpretado, com o código de tecla virtual do Windows (VK_*). Quem compara atalhos compara isto, nunca o
/// texto: "control+enter" e "ctrl+return" são o mesmo.
/// </summary>
public sealed record KeyCombo(ushort KeyCode, KeyCombo.Modifier Modifiers = KeyCombo.Modifier.None)
{
    [Flags] public enum Modifier { None = 0, Control = 1, Shift = 2, Alt = 4, Windows = 8 }

    /// <summary>null quando o texto não é um atalho.</summary>
    public static KeyCombo? Parse(string text)
    {
        var parts = text.ToLowerInvariant().Split('+').Select(part => part.Trim()).ToArray();
        // "ctrl++": o último "+" é a tecla, que no teclado é Shift com "=".
        if (parts is [.. var start, "", ""]) parts = [.. start, "shift", "="];
        if (!KeyCodes.TryGetValue(parts[^1], out var keyCode)) return null;
        var modifiers = Modifier.None;
        foreach (var name in parts[..^1])
        {
            if (!ModifiersByName.TryGetValue(name, out var modifier)) return null;
            modifiers |= modifier;
        }
        return new(keyCode, modifiers);
    }

    /// <summary>O modelo às vezes escapa e usa os nomes do Mac: ⌘ lá faz o que Ctrl faz aqui.</summary>
    private static readonly Dictionary<string, Modifier> ModifiersByName = new()
    {
        ["ctrl"] = Modifier.Control, ["control"] = Modifier.Control, ["⌃"] = Modifier.Control,
        ["cmd"] = Modifier.Control, ["command"] = Modifier.Control, ["⌘"] = Modifier.Control,
        ["shift"] = Modifier.Shift, ["⇧"] = Modifier.Shift,
        ["alt"] = Modifier.Alt, ["option"] = Modifier.Alt, ["opt"] = Modifier.Alt, ["⌥"] = Modifier.Alt,
        ["win"] = Modifier.Windows, ["windows"] = Modifier.Windows,
    };

    private static readonly Dictionary<string, ushort> KeyCodes = new()
    {
        // O código de uma letra ou de um número é o próprio caractere.
        ["a"] = 'A', ["b"] = 'B', ["c"] = 'C', ["d"] = 'D', ["e"] = 'E', ["f"] = 'F', ["g"] = 'G', ["h"] = 'H', ["i"] = 'I', ["j"] = 'J',
        ["k"] = 'K', ["l"] = 'L', ["m"] = 'M', ["n"] = 'N', ["o"] = 'O', ["p"] = 'P', ["q"] = 'Q', ["r"] = 'R', ["s"] = 'S', ["t"] = 'T',
        ["u"] = 'U', ["v"] = 'V', ["w"] = 'W', ["x"] = 'X', ["y"] = 'Y', ["z"] = 'Z',
        ["0"] = '0', ["1"] = '1', ["2"] = '2', ["3"] = '3', ["4"] = '4', ["5"] = '5', ["6"] = '6', ["7"] = '7', ["8"] = '8', ["9"] = '9',
        [","] = 0xBC, ["."] = 0xBE, ["-"] = 0xBD, ["="] = 0xBB,
        ["return"] = 0x0D, ["enter"] = 0x0D, ["tab"] = 0x09, ["space"] = 0x20, ["backspace"] = 0x08,
        // No Mac, "delete" é a tecla que apaga para trás. No Windows, é a Delete.
        ["delete"] = 0x2E, ["forwarddelete"] = 0x2E, ["escape"] = 0x1B, ["esc"] = 0x1B,
        ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28, ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22,
        ["f1"] = 0x70, ["f2"] = 0x71, ["f3"] = 0x72, ["f4"] = 0x73, ["f5"] = 0x74, ["f6"] = 0x75, ["f7"] = 0x76, ["f8"] = 0x77,
        ["f9"] = 0x78, ["f10"] = 0x79, ["f11"] = 0x7A, ["f12"] = 0x7B,
    };
}
