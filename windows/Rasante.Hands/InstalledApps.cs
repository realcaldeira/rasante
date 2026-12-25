using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>
/// Os apps do computador, pelo nome que aparece no menu Iniciar e por apelidos em português e inglês. A lista leva algumas
/// centenas de milissegundos: crie fora da thread da interface.
/// </summary>
public sealed class InstalledApps
{
    private readonly Dictionary<string, InstalledApp> byName;

    public InstalledApps() => byName = AppAliases.Index(List().Where(AppAliases.IsWorthListing));

    public IReadOnlyList<string> Names => [.. byName.Keys];

    internal InstalledApp? Find(string name) => byName.GetValueOrDefault(name.Trim());

    /// <summary>O nome na tela de um app pelo identificador. null se ele não estiver na lista.</summary>
    internal string? NameOf(string id) => byName.Values.FirstOrDefault(app => string.Equals(app.Id, id, StringComparison.OrdinalIgnoreCase))?.Name;

    /// <summary>
    /// A pasta "Aplicativos" do Windows junta os da Loja e os clássicos, com o nome já no idioma da pessoa. Vazia se o Windows
    /// não responder: sem a lista, o resto do app continua servindo.
    /// </summary>
    private static List<InstalledApp> List()
    {
        try { return ShellThread.Run(ReadFolder); }
        catch (Exception error)
        {
            Log.Sink?.Invoke("apps", $"não li a lista: {error.GetType().Name}");
            return [];
        }
    }

    private static List<InstalledApp> ReadFolder()
    {
        List<InstalledApp> found = [];
        if (Shell.SHGetKnownFolderItem(Shell.AppsFolder, 0, 0, typeof(IShellItem).GUID, out var pointer) != Ole.Ok) return found;
        var folder = Ole.Wrap<IShellItem>(pointer);
        if (folder is null || folder.BindToHandler(0, Shell.EnumItems, typeof(IEnumShellItems).GUID, out pointer) != Ole.Ok) return found;
        var items = Ole.Wrap<IEnumShellItems>(pointer);
        while (items is not null && items.Next(1, out pointer, out var count) == Ole.Ok && count == 1)
        {
            var item = Ole.Wrap<IShellItem2>(pointer);
            if (item is null) continue;
            if (item.GetDisplayName(Shell.NormalName, out var name) == Ole.Ok && item.GetDisplayName(Shell.ParsingName, out var id) == Ole.Ok)
                found.Add(new(name?.Trim() ?? "", id ?? "", TextOf(item, PropertyKey.LinkTarget), TextOf(item, PropertyKey.LinkArguments)));
            Ole.Release(item);
        }
        Ole.Release(items);
        Ole.Release(folder);
        return found;
    }

    private static string TextOf(IShellItem2 item, PropertyKey key) => item.GetString(key, out var text) == Ole.Ok ? text ?? "" : "";
}

/// <summary>Uma thread só para o trabalho pedido, do tipo que a casca do Windows exige.</summary>
internal static class ShellThread
{
    public static T Run<T>(Func<T> work)
    {
        T? result = default;
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { result = work(); }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true, Name = "Rasante: apps" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return failure is null ? result! : throw failure;
    }
}
