using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Platforms.Ea;

/// <summary>
/// Inicia jogos da EA diretamente pelo executável. Sem um identificador de
/// oferta (offerId) confiável vindo do EaScanner (ver comentário lá), o
/// protocolo origin2://game/launch não dá pra ser montado com segurança —
/// e como boa parte dos jogos da EA roda normalmente sem o EA App aberto,
/// lançar o .exe direto é a opção mais simples e confiável.
/// </summary>
public class EaLauncher : IGameLauncher
{
    public Platform Platform => Platform.Ea;

    public void Launch(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            throw new InvalidOperationException(
                $"Executável de '{game.Name}' não encontrado em '{game.ExecutablePath}'.");

        Process.Start(new ProcessStartInfo
        {
            FileName = game.ExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath),
            UseShellExecute = true,
        });
    }
}
