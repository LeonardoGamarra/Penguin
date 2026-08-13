using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Win32;

namespace GameLauncher.Infrastructure.Platforms.Ea;

/// <summary>
/// Inicia jogos da EA via protocolo "origin2://game/launch?offerIds={offerId}"
/// (mantido pelo EA App por compatibilidade com o antigo Origin).
///
/// Assim como a Epic, o app da EA precisa estar de pé para processar o
/// deep link — então garantimos isso antes de mandar o comando de "play".
/// </summary>
public class EaLauncher : IGameLauncher
{
    private static readonly string[] ClientProcessNames = { "EADesktop", "Origin" };

    public Platform Platform => Platform.Ea;

    public void Launch(Game game)
    {
        var uri = $"origin2://game/launch?offerIds={game.PlatformGameId}";

        Task.Run(() =>
        {
            EnsureClientIsRunning();
            Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        });
    }

    private static void EnsureClientIsRunning()
    {
        if (ClientProcessNames.Any(name => Process.GetProcessesByName(name).Length > 0))
            return;

        var executablePath = FindClientExecutable();
        if (executablePath is null)
            return; // Sem o caminho, tenta o deep link mesmo assim como último recurso.

        Process.Start(new ProcessStartInfo { FileName = executablePath, UseShellExecute = true });

        for (var attempt = 0; attempt < 20 && ClientProcessNames.All(name => Process.GetProcessesByName(name).Length == 0); attempt++)
            Thread.Sleep(500);

        Thread.Sleep(3000);
    }

    /// <summary>
    /// Acha o executável do cliente da EA (EA App ou, em instalações mais
    /// antigas, Origin) pelo registro de programas instalados do Windows.
    /// </summary>
    private static string? FindClientExecutable()
    {
        var candidateDisplayNames = new[] { "EA app", "EA Desktop", "Origin" };
        var candidateExeNames = new[] { "EADesktop.exe", "Origin.exe" };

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
                if (displayName is null || !candidateDisplayNames.Any(c => displayName.Contains(c, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var installLocation = subKey?.GetValue("InstallLocation") as string;
                if (string.IsNullOrWhiteSpace(installLocation))
                    continue;

                foreach (var exeName in candidateExeNames)
                {
                    var exePath = Path.Combine(installLocation, exeName);
                    if (File.Exists(exePath))
                        return exePath;
                }
            }
        }

        var defaultPaths = new[]
        {
            @"C:\Program Files\Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe",
            @"C:\Program Files (x86)\Origin\Origin.exe",
        };
        return defaultPaths.FirstOrDefault(File.Exists);
    }
}
