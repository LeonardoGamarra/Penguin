using Microsoft.Win32;

namespace GameLauncher.App.Infrastructure;

/// <summary>
/// Liga/desliga "iniciar com o Windows" via
/// HKCU\...\CurrentVersion\Run -- de propósito NÃO usa Serviço do Windows
/// (exigiria privilégio de admin e é overkill pra esse caso de uso) nem
/// a pasta Startup (um valor de registro é mais fácil de checar/limpar
/// programaticamente do que gerenciar um arquivo .lnk). HKCU (não HKLM)
/// porque não precisa de admin e só afeta o usuário atual, que é o
/// suficiente aqui.
/// </summary>
public static class WindowsStartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Penguin";

    /// <summary>True se já existe uma entrada nossa no Run -- não compara o valor exato (ex.: caminho do .exe pode ter mudado se o app foi movido), só a presença.</summary>
    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(ValueName) is not null;
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (enabled)
            key.SetValue(ValueName, BuildStartupCommand());
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>Caminho do .exe atual entre aspas (necessário se a instalação estiver numa pasta com espaço) + a flag que faz o app abrir só na bandeja.</summary>
    private static string BuildStartupCommand()
    {
        var exePath = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;
        return $"\"{exePath}\" {App.MinimizedArg}";
    }
}
