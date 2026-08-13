using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Platforms.Shared;

namespace GameLauncher.Infrastructure.Platforms.Ea;

/// <summary>
/// Inicia jogos da EA lançando o executável diretamente (sem um offerId
/// confiável, não dá pra montar o protocolo origin2://game/launch com
/// segurança — ver EaScanner). Mas, na prática, o próprio jogo depende do
/// client da EA (EA App/Origin) estar rodando em segundo plano mesmo
/// quando lançado direto — sem ele, o jogo acusa erro ao abrir. Por isso,
/// assim como na Epic, garantimos que o client esteja de pé antes.
/// </summary>
public class EaLauncher : IGameLauncher
{
    private static readonly string[] ClientProcessNames = { "EADesktop", "Origin" };
    private static readonly string[] ClientDisplayNameCandidates = { "EA app", "EA Desktop", "Origin" };
    private static readonly string[] ClientExecutableNameCandidates = { "EADesktop.exe", "Origin.exe" };
    private static readonly string[] ClientFallbackPaths =
    {
        @"C:\Program Files\Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe",
        @"C:\Program Files (x86)\Origin\Origin.exe",
    };

    public Platform Platform => Platform.Ea;

    public event EventHandler<string>? LaunchFailed;

    public void Launch(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            throw new InvalidOperationException(
                $"Executável de '{game.Name}' não encontrado em '{game.ExecutablePath}'.");

        FileLogger.Log($"[EA] Launch iniciado para '{game.Name}'. Executável: {game.ExecutablePath}");

        // Não bloqueia a UI: abrir o client da EA (se necessário) e esperar
        // ele subir pode levar alguns segundos.
        Task.Run(() =>
        {
            try
            {
                FileLogger.Log("[EA] Verificando se o client já está rodando / localizando executável...");
                ExternalClientLauncher.EnsureRunning(
                    ClientProcessNames,
                    () => ExternalClientLauncher.FindInstalledExecutable(
                        ClientDisplayNameCandidates,
                        installLocation => ClientExecutableNameCandidates.Select(name => Path.Combine(installLocation, name)),
                        ClientFallbackPaths),
                    warmupDelay: TimeSpan.FromSeconds(15));

                FileLogger.Log($"[EA] Iniciando o jogo: {game.ExecutablePath}");
                Process.Start(new ProcessStartInfo
                {
                    FileName = game.ExecutablePath,
                    WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath),
                    UseShellExecute = true,
                });
                FileLogger.Log("[EA] Process.Start(jogo) retornou sem exceção.");
            }
            catch (Exception ex)
            {
                FileLogger.LogException("[EA] Launch", ex);
                LaunchFailed?.Invoke(this, $"Falha ao iniciar '{game.Name}' pela EA: {ex.Message}");
            }
        });
    }
}
