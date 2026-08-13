using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Platforms.Shared;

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
    private static readonly string[] ClientProcessNames = { "EpicGamesLauncher" };
    private static readonly string[] ClientDisplayNameCandidates = { "Epic Games Launcher" };
    private static readonly string[] ClientFallbackPaths =
    {
        @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe",
    };

    public Platform Platform => Platform.EpicGames;

    public event EventHandler<string>? LaunchStatusChanged;

    public void Launch(Game game)
    {
        var parts = game.PlatformGameId.Split(':');
        if (parts.Length != 3)
            throw new InvalidOperationException(
                $"PlatformGameId inválido para lançamento via Epic: '{game.PlatformGameId}' (esperado 'namespace:itemId:appName').");

        var (catalogNamespace, catalogItemId, appName) = (parts[0], parts[1], parts[2]);
        var uri = $"com.epicgames.launcher://apps/{catalogNamespace}%3A{catalogItemId}%3A{appName}?action=launch&silent=true";

        FileLogger.Log($"[Epic] Launch iniciado para '{game.Name}'. URI: {uri}");

        // Não bloqueia a UI: abrir a Epic (se necessário) e esperar ela subir
        // pode levar alguns segundos.
        Task.Run(() =>
        {
            try
            {
                FileLogger.Log("[Epic] Verificando se o client já está rodando / localizando executável...");
                ExternalClientLauncher.EnsureRunning(
                    ClientProcessNames,
                    () => ExternalClientLauncher.FindInstalledExecutable(
                        ClientDisplayNameCandidates,
                        installLocation => new[] { Path.Combine(installLocation, "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe") },
                        ClientFallbackPaths));

                FileLogger.Log($"[Epic] Disparando deep link: {uri}");
                Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
                FileLogger.Log("[Epic] Process.Start(uri) retornou sem exceção.");
            }
            catch (Exception ex)
            {
                FileLogger.LogException("[Epic] Launch", ex);
                LaunchStatusChanged?.Invoke(this, $"Falha ao iniciar '{game.Name}' pela Epic: {ex.Message}");
            }
        });
    }
}
