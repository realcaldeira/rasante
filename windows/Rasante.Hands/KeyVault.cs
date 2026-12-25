using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>A chave da API, guardada no Gerenciador de Credenciais do Windows.</summary>
public static unsafe class KeyVault
{
    private const string Target = "Rasante", Account = "anthropic-api-key";
    private const uint Generic = 1, ThisComputer = 2;

    /// <summary>null se não houver chave salva.</summary>
    public static string? Read()
    {
        if (Native.CredReadW(Target, Generic, 0, out var found) == 0 || found is null) return null;
        try
        {
            var key = found->Blob is null ? "" : Encoding.UTF8.GetString(found->Blob, (int)found->BlobSize);
            return key == "" ? null : key;
        }
        finally { Native.CredFree(found); }
    }

    public static void Remove() => Native.CredDeleteW(Target, Generic, 0);

    public static bool Save(string key)
    {
        var secret = Encoding.UTF8.GetBytes(key.Trim());
        if (secret.Length == 0) return false;
        try
        {
            fixed (char* target = Target, account = Account)
            fixed (byte* blob = secret)
            {
                CREDENTIALW credential = new()
                {
                    Type = Generic, TargetName = target, UserName = account, Blob = blob, BlobSize = (uint)secret.Length, Persist = ThisComputer,
                };
                return Native.CredWriteW(credential, 0) != 0;
            }
        }
        finally { CryptographicOperations.ZeroMemory(secret); }
    }
}
