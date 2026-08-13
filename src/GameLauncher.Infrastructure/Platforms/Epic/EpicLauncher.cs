using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Win32;

namespace GameLauncher.Infrastructure.Platforms.Epic;

/// <summary>
/// Inicia jogos da Epic Games Store via protocolo customizado do launcher.
/// PlatformGameId aqui é sempre "namespace:itemId:appName" (ver EpicScanner),
/// que é o formato que a URI de lançamento da Epic espera.
///
/// Diferente da Steam, a Epic Games Launcher não se auto-inicia de forma
/// confiável a partir do deep link quando está fechada — então garantimos
/// isso manualmente antes de mandar o comando de "play".
/// </summary>
public class EpicLauncher : IGameLauncher
{
    private const string ProcessName = "EpicGamesLauncher";

    public Platform Platform => Platform.EpicGames;

    public void Launch(Game game)
    {
        var parts = game.PlatformGameId.Split(':');
        if (parts.Length != 3)
            throw new InvalidOperationException(
                $"PlatformGameId inválido para lançamento via Epic: '{game.PlatformGameId}' (esperado 'namespace:itemId:appName').");

        var (catalogNamespace, catalogItemId, appName) = (parts[0], parts[1], parts[2]);
        var uri = $"com.epicgames.launcher://apps/{catalogNamespace}%3A{catalogItemId}%3A{appName}?action=launch&silent=true";

        // Não bloqueia a UI: abrir a Epic (se necessário) e esperar ela subir
        // pode levar alguns segundos.
        Task.Run(() =>
        {
            EnsureLauncherIsRunning();
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        });
    }

    private static void EnsureLauncherIsRunning()
    {
        if (Process.GetProcessesByName(ProcessName).Length > 0)
            return;

        var executablePath = FindLauncherExecutable();
        if (executablePath is null)
            return; // Sem o caminho, tentamos o deep link mesmo assim como último recurso.

        Process.Start(new ProcessStartInfo { FileName = executablePath, UseShellExecute = true });

        // Espera o processo aparecer e dá um tempo extra para a UI/login
        // dela terminar de subir antes de mandar o deep link — mandar cedo
        // demais faz o comando de "play" ser perdido silenciosamente.
        for (var attempt = 0; attempt < 20 && Process.GetProcessesByName(ProcessName).Length == 0; attempt++)
            Thread.Sleep(500);

        Thread.Sleep(3000);
    }

    /// <summary>
    /// Acha o executável da Epic Games Launcher pelo registro de programas
    /// instalados do Windows, com um caminho padrão como último recurso.
    /// </summary>
    private static string? FindLauncherExecutable()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var uninstallKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstallKey is null)
                continue;

            foreach (var subKeyName in uninstallKey.GetSubKeyNames())
            {
                using var subKey = uninstallKey.OpenSubKey(subKeyName);
                var displayName = subKey?.GetValue("DisplayName") as string;
                if (displayName is null || !displayName.Contains("Epic Games Launcher", StringComparison.OrdinalIgnoreCase))
                    continue;

                var installLocation = subKey?.GetValue("InstallLocation") as string;
                if (string.IsNullOrWhiteSpace(installLocation))
                    continue;

                var exePath = Path.Combine(installLocation, "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe");
                if (File.Exists(exePath))
                    return exePath;
            }
        }

        const string defaultPath = @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe";
        return File.Exists(defaultPath) ? defaultPath : null;
    }
}
