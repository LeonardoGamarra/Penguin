using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Platforms.Steam;

/// <summary>
/// Inicia jogos da Steam via protocolo "steam://run/{appid}", que abre
/// a Steam (se necessário) e lança o jogo sem precisar navegar pela UI dela.
/// </summary>
public class SteamLauncher : IGameLauncher
{
    public Platform Platform => Platform.Steam;

    public void Launch(Game game)
    {
        var uri = $"steam://run/{game.PlatformGameId}";

        Process.Start(new ProcessStartInfo
        {
            FileName = uri,
            UseShellExecute = true,
        });
    }
}
