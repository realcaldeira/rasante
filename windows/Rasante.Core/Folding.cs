global using static Rasante.Core.Folding;

using System.Globalization;
using System.Text;

namespace Rasante.Core;

internal static class Folding
{
    /// <summary>O que o Unicode conta como quebra de linha.</summary>
    public const string LineBreaks = "\n\r\v\f\u0085\u2028\u2029";

    public static string Beginning(string text, int length) => StringInfo.ParseCombiningCharacters(text) is var starts && starts.Length > length ? text[..starts[length]] : text;

    /// <summary>Minúsculas, sem acento e com um espaço entre palavras: a forma em que fala e tela são comparadas.</summary>
    public static string Fold(string text)
    {
        var plain = new StringBuilder(text.Length);
        // Caractere por caractere: o Windows às vezes corta um texto no meio de um emoji, e Normalize recusaria o texto todo.
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.IsAscii) plain.Append(char.ToLowerInvariant((char)rune.Value));
            else foreach (var part in Spelled(rune).Normalize(NormalizationForm.FormD).EnumerateRunes())
                if (Rune.GetUnicodeCategory(part) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)) plain.Append(Rune.ToLowerInvariant(part).ToString());
        }
        return string.Join(' ', SplitAtSpaces(plain.ToString()));
    }

    /// <summary>Letras que o PDF junta numa só ("ﬁm"), separadas de novo.</summary>
    private static string Spelled(Rune rune) => rune.Value switch
    {
        'ß' or 'ẞ' => "ss",
        'ſ' => "s",
        'ŉ' => "ʼn",
        >= 0xFB00 and <= 0xFB06 => rune.ToString().Normalize(NormalizationForm.FormKD),
        _ => rune.ToString(),
    };

    /// <summary>As palavras do texto já normalizado, sem pontuação.</summary>
    public static string[] Words(string text) => SplitAtSpaces(OnlyLetters(text, others: " "));

    /// <summary>Só o que se ouve: "e-mail" e "email" são o mesmo som, e "y" soa como "i".</summary>
    public static string Letters(string text) => OnlyLetters(text, others: "").Replace('y', 'i');

    /// <summary>Quantas letras é preciso trocar, pôr ou tirar para um virar o outro.</summary>
    public static int EditDistance(string first, string second)
    {
        var previous = Enumerable.Range(0, second.Length + 1).ToArray();
        for (var row = 0; row < first.Length; row++)
        {
            var current = new int[second.Length + 1];
            current[0] = row + 1;
            for (var column = 0; column < second.Length; column++)
                current[column + 1] = Math.Min(previous[column] + (first[row] == second[column] ? 0 : 1), Math.Min(previous[column + 1], current[column]) + 1);
            previous = current;
        }
        return previous[second.Length];
    }

    public static string[] SplitAtSpaces(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public static bool Holds(string[] words, string[] wanted) =>
        Enumerable.Range(0, Math.Max(0, words.Length - wanted.Length + 1)).Any(start => words.Skip(start).Take(wanted.Length).SequenceEqual(wanted));

    public static bool HasLineBreak(string text) => text.AsSpan().IndexOfAny(LineBreaks) >= 0;

    private static string OnlyLetters(string text, string others)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var rune in Fold(text).EnumerateRunes()) plain.Append(Rune.IsLetter(rune) || Rune.IsNumber(rune) ? rune.ToString() : others);
        return plain.ToString();
    }
}
