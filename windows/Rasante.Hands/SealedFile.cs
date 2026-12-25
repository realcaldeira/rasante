using System.Security.Cryptography;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

public static unsafe class SealedFile
{
    private const uint AsksNothing = 1;

    private delegate int Turn(in DATA_BLOB from, out DATA_BLOB to);

    public static Shelf SignIn => At(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rasante", "chatgpt.login"), Seal, Open);

    internal static Shelf At(string path, Func<byte[], byte[]?> seal, Func<byte[], byte[]?> open) => new(
        () =>
        {
            try { return File.Exists(path) ? open(File.ReadAllBytes(path)) : null; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        },
        content =>
        {
            try
            {
                if (seal(content) is not { } secret) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var draft = path + ".novo";
                File.WriteAllBytes(draft, secret);
                File.Move(draft, path, overwrite: true);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Log.Sink?.Invoke("login", $"não guardou o acesso: {error.GetType().Name}");
                return false;
            }
            finally { CryptographicOperations.ZeroMemory(content); }
        });

    private static byte[]? Seal(byte[] open) => Turned(open, (in DATA_BLOB from, out DATA_BLOB to) => Native.CryptProtectData(from, null, null, null, null, AsksNothing, out to));

    private static byte[]? Open(byte[] secret) => Turned(secret, (in DATA_BLOB from, out DATA_BLOB to) => Native.CryptUnprotectData(from, null, null, null, null, AsksNothing, out to));

    private static byte[]? Turned(byte[] content, Turn turn)
    {
        fixed (byte* data = content)
        {
            if (turn(new() { Size = (uint)content.Length, Data = data }, out var made) == 0 || made.Data is null) return null;
            Span<byte> whole = new(made.Data, (int)made.Size);
            try { return whole.ToArray(); }
            finally
            {
                CryptographicOperations.ZeroMemory(whole);
                Native.LocalFree(made.Data);
            }
        }
    }
}
