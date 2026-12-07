using System.IO;
using System.Windows;

namespace OnyxChat;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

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
