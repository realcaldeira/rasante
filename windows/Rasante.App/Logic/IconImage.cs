using System.Buffers.Binary;

namespace Rasante.App;

/// <summary>Uma imagem no formato que o Windows espera de um ícone: cabeçalho, cores de baixo para cima e uma máscara.</summary>
public static class IconImage
{
    private const int Header = 40;

    /// <param name="premultiplied">side × side pixels, em azul, verde, vermelho e alfa, com as cores já multiplicadas pelo alfa, como o WPF entrega.</param>
    public static byte[] From(ReadOnlySpan<byte> premultiplied, int side)
    {
        // Cada linha da máscara é múltipla de 4 bytes. Ela fica zerada: quem diz o que é transparente é o alfa.
        var maskRow = (side + 31) / 32 * 4;
        var icon = new byte[Header + side * side * 4 + maskRow * side];
        BinaryPrimitives.WriteInt32LittleEndian(icon, Header);
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(4), side);
        // A altura conta as cores e a máscara, uma em cima da outra.
        BinaryPrimitives.WriteInt32LittleEndian(icon.AsSpan(8), side * 2);
        BinaryPrimitives.WriteInt16LittleEndian(icon.AsSpan(12), 1);
        BinaryPrimitives.WriteInt16LittleEndian(icon.AsSpan(14), 32);
        for (var row = 0; row < side; row++)
        {
            var from = premultiplied.Slice((side - 1 - row) * side * 4, side * 4);
            var to = icon.AsSpan(Header + row * side * 4, side * 4);
            for (var at = 0; at < from.Length; at += 4)
            {
                int alpha = from[at + 3];
                for (var color = 0; color < 3; color++) to[at + color] = alpha == 0 ? (byte)0 : (byte)Math.Min(255, (from[at + color] * 255 + alpha / 2) / alpha);
                to[at + 3] = (byte)alpha;
            }
        }
        return icon;
    }
}
