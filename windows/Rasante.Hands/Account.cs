using Rasante.Hands.Interop;

namespace Rasante.Hands;

internal static unsafe class Account
{
    private const int Longest = 512;
    private const uint WithFullName = 10;

    public static string Name => Display().Trim() is { Length: > 0 } name ? name : Full().Trim();

    private static string Display()
    {
        var name = stackalloc char[Longest];
        uint length = Longest;
        return Native.GetUserNameExW(Native.DisplayName, name, ref length) != 0 && length < Longest ? new(name, 0, (int)length) : "";
    }

    private static string Full()
    {
        if (Native.NetUserGetInfo(null, Environment.UserName, WithFullName, out var info) != 0 || info is null) return "";
        try { return new(info->FullName); }
        finally { Native.NetApiBufferFree(info); }
    }
}
