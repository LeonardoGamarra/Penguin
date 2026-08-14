using System.Linq;
using System.Windows;
using System.Windows.Threading;
using GameLauncher.App.Localization;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.App;

public partial class App : Application
{
    /// <summary>Passado pelo atalho de "iniciar com o Windows" (ver WindowsStartupManager) -- abre só na bandeja, sem mostrar a janela principal sozinha no login do usuário.</summary>
    public const string MinimizedArg = "--minimized";

    public App()
    {
        // Rede de segurança: sem isso, qualquer exceção não tratada num
        // event handler da UI derruba o app inteiro em silêncio (sem
        // mensagem, sem log) — vira só "travou e fechou" pro usuário.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    /// <summary>
    /// Sem StartupUri (ver App.xaml): a MainWindow é criada manualmente
    /// aqui, pra decidir se mostra a janela ou deixa só na bandeja
    /// conforme o argumento de linha de comando -- ShutdownMode
    /// "OnExplicitShutdown" garante que não mostrar/esconder a janela não
    /// derruba o app sozinho (só MainWindow.ExitApplication faz isso).
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var startMinimized = e.Args.Any(arg => string.Equals(arg, MinimizedArg, StringComparison.OrdinalIgnoreCase));
        var window = new MainWindow();
        if (!startMinimized)
            window.Show();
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
