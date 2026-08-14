using System.Windows;
using System.Windows.Threading;
using GameLauncher.App.Localization;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.App;

public partial class App : Application
{
    public App()
    {
        // Rede de segurança: sem isso, qualquer exceção não tratada num
        // event handler da UI derruba o app inteiro em silêncio (sem
        // mensagem, sem log) — vira só "travou e fechou" pro usuário.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        FileLogger.LogException("[App] Exceção não tratada", e.Exception);

        MessageBox.Show(
            Loc.Instance.Format("Error_UnhandledMessage", e.Exception.Message),
            Loc.Instance["Error_Title"],
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        // Evita que o app feche direto -- deixa o usuário continuar
        // usando (e reportar o log) em vez de perder tudo sem explicação.
        e.Handled = true;
    }
}
