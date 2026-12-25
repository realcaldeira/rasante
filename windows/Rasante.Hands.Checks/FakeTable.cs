using System.Runtime.InteropServices;
using Rasante.Hands.Interop;

/// <summary>Um objeto COM de mentira, cuja tabela anota qual lugar foi chamado.</summary>
static unsafe partial class Slots
{
    private const int Refused = unchecked((int)0x80004005);
    private static int called;
    private static Guid asked;
    private static nint pointer;
    private static int checkedCount;

    [UnmanagedCallersOnly] private static int Query(nint self, Guid* type, nint* found) { asked = *type; *found = self; return 0; }
    [UnmanagedCallersOnly] private static uint Count(nint self) => 1;

    public static void Run()
    {
        var table = (nint*)NativeMemory.AllocZeroed(160, (nuint)sizeof(nint));
        table[0] = (nint)(delegate* unmanaged<nint, Guid*, nint*, int>)&Query;
        table[1] = table[2] = (nint)(delegate* unmanaged<nint, uint>)&Count;
        Fill(table);
        var instance = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
        *instance = (nint)table;
        pointer = (nint)instance;
        CallAll();
        Checks.Equal(Total, checkedCount, "todos os métodos chamados");
    }

    private static T Cast<T>(string type) where T : class
    {
        var it = Ole.Wrap<T>(pointer)!;
        Checks.Equal(new Guid(type), asked, $"identificador de {typeof(T).Name}");
        return it;
    }

    private static void Slot(string name, int expected, Action call)
    {
        call();
        Slot(name, expected, Refused);
    }

    private static void Slot(string name, int expected, int result)
    {
        checkedCount++;
        Checks.Equal((expected, Refused), (called, result), $"lugar de {name}");
        called = -1;
    }
}
