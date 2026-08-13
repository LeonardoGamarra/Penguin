using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Platforms.Shared;

namespace GameLauncher.Infrastructure.Platforms.Ea;

/// <summary>
/// Inicia jogos da EA lançando o executável diretamente. A EA não expõe
/// nenhum jeito confiável de saber "de fora" quando o client dela terminou
/// de inicializar (login, sincronização) — tentamos automatizar isso com
/// tempos de espera fixos, mas mesmo esperando bastante o jogo às vezes
/// falhava com um erro genérico do lado da EA. Em vez de continuar
/// chutando um número, a estratégia agora é: se o client já estiver com
/// uma janela visível, assume que está pronto e lança o jogo direto (é o
/// que comprovadamente funciona); se não estiver, só abre o client e pede
/// pro usuário confirmar quando estiver pronto, clicando em "Jogar" de novo.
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

    public event EventHandler<string>? LaunchStatusChanged;

    public void Launch(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            throw new InvalidOperationException(
                $"Executável de '{game.Name}' não encontrado em '{game.ExecutablePath}'.");

        if (ExternalClientLauncher.HasVisibleWindow(ClientProcessNames))
        {
            FileLogger.Log($"[EA] Client já pronto. Iniciando o jogo: {game.ExecutablePath}");
            Process.Start(new ProcessStartInfo
            {
                FileName = game.ExecutablePath,
                WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath),
                UseShellExecute = true,
            });
            return;
        }

        // Client fechado (ou sem janela visível ainda): só abre e devolve o
        // controle pro usuário — tentar automatizar a espera se provou
        // pouco confiável na prática.
        Task.Run(() =>
        {
            try
            {
                FileLogger.Log("[EA] Client sem janela visível. Localizando executável para abrir...");
                var executablePath = ExternalClientLauncher.FindInstalledExecutable(
                    ClientDisplayNameCandidates,
                    installLocation => ClientExecutableNameCandidates.Select(name => Path.Combine(installLocation, name)),
                    ClientFallbackPaths);

                if (executablePath is null)
                {
                    FileLogger.Log("[EA] Executável do client não encontrado.");
                    LaunchStatusChanged?.Invoke(this, "Não encontrei a EA App instalada. Abra-a manualmente e tente jogar de novo.");
                    return;
                }

                FileLogger.Log($"[EA] Abrindo client: {executablePath}");
                ExternalClientLauncher.StartClient(executablePath);
                LaunchStatusChanged?.Invoke(this, $"Abrindo a EA App... quando ela terminar de carregar, clique em \"Jogar\" de novo em '{game.Name}'.");
            }
            catch (Exception ex)
            {
                FileLogger.LogException("[EA] Launch", ex);
                LaunchStatusChanged?.Invoke(this, $"Falha ao abrir a EA App: {ex.Message}");
            }
        });
    }
}
