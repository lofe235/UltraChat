using System.IO;
using System.Windows;

namespace OnyxChat;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            Directory.CreateDirectory(SessionStore.RootDir);
            var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
            File.AppendAllText(
                Path.Combine(SessionStore.RootDir, "onyx.log"),
                $"[{DateTime.Now:O}] OnyxChat {version} starting\n" +
                $"[{DateTime.Now:O}] ultra-compat: on\n");
        }
        catch
        {
            // лог не критичен
        }

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                Directory.CreateDirectory(SessionStore.RootDir);
                File.AppendAllText(
                    Path.Combine(SessionStore.RootDir, "error.log"),
                    $"[{DateTime.Now:O}] {args.Exception}\n\n");
            }
            catch
            {
                // лог не критичен
            }

            MessageBox.Show(
                "Что-то сломалось внутри приложения. Подробности — в %APPDATA%\\OnyxChat\\error.log",
                "OnyxChat", MessageBoxButton.OK, MessageBoxImage.Error);
        };
    }
}
