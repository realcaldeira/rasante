using System.IO;
using System.Windows;
using Rasante.Core;
using Rasante.Hands;

namespace Rasante.App;

internal static class Program
{
    private const string Once = @"Local\Rasante", Showing = @"Local\Rasante.ajustes";

    [STAThread]
    private static void Main(string[] arguments)
    {
        using EventWaitHandle show = new(false, EventResetMode.AutoReset, Showing);
        using Mutex turn = new(true, Once, out var isFirst);
        // Abrir de novo mostra os Ajustes de quem já está aberto.
        if (!isFirst)
        {
            show.Set();
            return;
        }
        Diary.Start();
        Application app = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, failure) =>
        {
            Log.Sink?.Invoke("app", $"erro sem dono: {failure.Exception}");
            failure.Handled = true;
        };
        Assistant? assistant = null;
        app.Startup += async (_, _) =>
        {
            try
            {
                Preferences preferences = new();
                Current = preferences.Language;
                assistant = new(await Task.Run(() => new InstalledApps()), preferences);
                assistant.Start(showsSettings: !arguments.Contains("--background"));
                ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.BeginInvoke(assistant.ShowSettings), null, Timeout.Infinite, executeOnlyOnce: false);
            }
            catch (Exception error)
            {
                // Sem isto, o app sumiria sem dizer nada.
                Log.Sink?.Invoke("app", $"não abriu: {error}");
                MessageBox.Show(Tr($"O Rasante não conseguiu abrir.\n\n{error.Message}\n\nOs detalhes estão em {Diary.Folder}", $"Rasante couldn't open.\n\n{error.Message}\n\nThe details are in {Diary.Folder}"), "Rasante", MessageBoxButton.OK, MessageBoxImage.Error);
                app.Shutdown(1);
            }
        };
        app.Exit += (_, _) => assistant?.Dispose();
        app.Run();
    }
}

/// <summary>
/// O registro do que o app faz, para achar um defeito depois. Nunca tem o que você disse nem o que está na sua tela. Fica só o
/// da última vez e o da anterior.
/// </summary>
internal static class Diary
{
    private static readonly Lock Gate = new();

    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rasante");

    public static void Start()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, "registro.txt");
            if (File.Exists(path)) File.Move(path, Path.Combine(Folder, "registro-anterior.txt"), overwrite: true);
            StreamWriter file = new(path) { AutoFlush = true };
            Log.Sink = (area, text) => { lock (Gate) file.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{area}] {text}"); };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
