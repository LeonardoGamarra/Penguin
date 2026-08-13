using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Platforms.Gog;

/// <summary>
/// Inicia jogos da GOG. Diferente da Steam e da Epic, jogos da GOG são
/// DRM-free — não existe um protocolo de deep link confiável para "tocar"
/// um jogo específico (o goggalaxy:// só abre a ficha do jogo na loja), e
/// nem é necessário o cliente GOG Galaxy estar aberto. Por isso lançamos o
/// executável diretamente, como qualquer programa do Windows.
/// </summary>
public class GogLauncher : IGameLauncher
{
    public Platform Platform => Platform.Gog;

    /// <summary>GOG lança de forma síncrona; falhas (ex.: exe não encontrado) viram exceção direto no Launch(), não este evento.</summary>
    public event EventHandler<string>? LaunchStatusChanged;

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
