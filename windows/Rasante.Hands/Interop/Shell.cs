using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Rasante.Hands.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey(Guid format, uint id)
{
    public Guid Format = format;
    public uint Id = id;

    /// <summary>O identificador com que o Windows agrupa as janelas de um app.</summary>
    public static readonly PropertyKey AppId = new(new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5);
    public static readonly PropertyKey LinkTarget = new(new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), 2);
    public static readonly PropertyKey LinkArguments = new(new("436F2667-14E2-4FEB-B30A-146C53B5B674"), 100);
}

// Na ordem de ShObjIdl_core.h, com os lugares dos métodos sem uso guardados, como em UIAutomation.cs.

[GeneratedComInterface, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
internal partial interface IShellItem
{
    [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid asked, out nint found);
    [PreserveSig] int GetParent();
    [PreserveSig] int GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string? name);
    [PreserveSig] int GetAttributes();
    [PreserveSig] int Compare();
}

[GeneratedComInterface, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93")]
internal partial interface IShellItem2 : IShellItem
{
    [PreserveSig] int GetPropertyStore();
    [PreserveSig] int GetPropertyStoreWithCreateObject();
    [PreserveSig] int GetPropertyStoreForKeys();
    [PreserveSig] int GetPropertyDescriptionList();
    [PreserveSig] int Update();
    [PreserveSig] int GetProperty();
    [PreserveSig] int GetCLSID();
    [PreserveSig] int GetFileTime();
    [PreserveSig] int GetInt32();
    [PreserveSig] int GetString(in PropertyKey key, [MarshalAs(UnmanagedType.LPWStr)] out string? text);
}

[GeneratedComInterface, Guid("70629033-E363-4A28-A567-0DB78006E6D7")]
internal partial interface IEnumShellItems
{
    /// <summary>Só pode ser chamado com count 1: item é um lugar só.</summary>
    [PreserveSig] int Next(uint count, out nint item, out uint fetched);
}

[GeneratedComInterface, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
internal partial interface IPropertyStore
{
    [PreserveSig] int GetCount();
    [PreserveSig] int GetAt();
    [PreserveSig] int GetValue(in PropertyKey key, out ComVariant value);
}

[GeneratedComInterface, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D")]
internal partial interface IApplicationActivationManager
{
    [PreserveSig]
    int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string? arguments, uint options, out uint process);
}

internal static partial class Shell
{
    public static readonly Guid AppsFolder = new("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
    public static readonly Guid EnumItems = new("94F60519-2850-4924-AA5A-D15E84868039");
    public static readonly Guid ActivationManager = new("45BA127D-10A8-46EA-8AB7-56EA9078943C");
    /// <summary>O nome que aparece na tela e o que serve para achar o item de novo dentro da pasta.</summary>
    public const uint NormalName = 0, ParsingName = 0x80018001;

    [LibraryImport("shell32.dll")]
    public static partial int SHGetKnownFolderItem(in Guid folder, uint flags, nint token, in Guid asked, out nint item);

    [LibraryImport("shell32.dll")]
    public static partial int SHGetPropertyStoreForWindow(nint window, in Guid asked, out nint store);
}
