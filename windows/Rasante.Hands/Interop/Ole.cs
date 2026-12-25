using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

// Os tipos passam para o Windows como estão na memória, sem conversão escondida.
[assembly: DisableRuntimeMarshalling]

namespace Rasante.Hands.Interop;

/// <summary>Cria e solta objetos COM.</summary>
internal static partial class Ole
{
    public const int Ok = 0;
    private const uint InProcess = 1, LocalServer = 4;

    private static readonly StrategyBasedComWrappers Wrappers = new();

    /// <summary>Cria um objeto do Windows. null se ele não existir ou não abrir nesta máquina.</summary>
    public static T? Create<T>(Guid type) where T : class
    {
        if (CoCreateInstance(type, 0, InProcess | LocalServer, typeof(T).GUID, out var pointer) != Ok) return null;
        return Wrap<T>(pointer);
    }

    /// <summary>Fica dono do ponteiro recebido.</summary>
    public static T? Wrap<T>(nint pointer) where T : class
    {
        if (pointer == 0) return null;
        try { return Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance) as T; }
        finally { Marshal.Release(pointer); }
    }

    /// <summary>Solta na hora, sem esperar o coletor. O objeto não pode ser usado depois.</summary>
    public static void Release(object? instance) => (instance as ComObject)?.FinalRelease();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid asked, out nint instance);
}
