using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Platforms.Shared;

namespace GameLauncher.Infrastructure.Platforms.Ea;

/// <summary>
/// Inicia jogos da EA lançando o executável diretamente. Comprovadamente
/// só funciona quando a EA App já está aberta e pronta *por conta própria*
/// do usuário — tentamos abri-la programaticamente (com e sem espera, com
/// e sem WorkingDirectory correto) e o jogo falhava de qualquer forma,
/// mesmo com a janela da EA já visível depois de aberta por nós. Por algum
/// motivo não identificado, abrir a EA a partir do nosso processo deixa
/// algo nela quebrado que só um início manual evita.
///
/// Por isso o app não tenta mais abrir a EA sozinho: só verifica se ela já
/// está pronta e, se não estiver, pede pro usuário abrir manualmente.
/// </summary>
public class EaLauncher : IGameLauncher
{
    private static readonly string[] ClientProcessNames = { "EADesktop", "Origin" };

    public Platform Platform => Platform.Ea;

    public event EventHandler<string>? LaunchStatusChanged;

    public void Launch(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            throw new InvalidOperationException(
                $"Executável de '{game.Name}' não encontrado em '{game.ExecutablePath}'.");

        if (!ExternalClientLauncher.HasVisibleWindow(ClientProcessNames))
        {
            FileLogger.Log($"[EA] Client não está pronto. Pedindo para o usuário abrir manualmente antes de jogar '{game.Name}'.");
            // Decisão síncrona (não background) — vira exceção, igual ao caso
            // de executável não encontrado, pra MainViewModel exibir de forma
            // consistente sem risco de outra mensagem sobrescrever esta.
            throw new InvalidOperationException(
                "Abra a EA App manualmente primeiro (nosso app não consegue abri-la de forma confiável) e clique em \"Jogar\" de novo.");
        }

        FileLogger.Log($"[EA] Client pronto. Iniciando o jogo: {game.ExecutablePath}");
        Process.Start(new ProcessStartInfo
        {
            FileName = game.ExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath),
            UseShellExecute = true,
        });
    }
}
