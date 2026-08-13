using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Platforms.Epic;

/// <summary>
/// Inicia jogos da Epic Games Store via protocolo customizado do launcher.
/// PlatformGameId aqui é sempre "namespace:itemId:appName" (ver EpicScanner),
/// que é o formato que a URI de lançamento da Epic espera.
/// </summary>
public class EpicLauncher : IGameLauncher
{
    public Platform Platform => Platform.EpicGames;

    public void Launch(Game game)
    {
        var parts = game.PlatformGameId.Split(':');
        if (parts.Length != 3)
            throw new InvalidOperationException(
                $"PlatformGameId inválido para lançamento via Epic: '{game.PlatformGameId}' (esperado 'namespace:itemId:appName').");

        var (catalogNamespace, catalogItemId, appName) = (parts[0], parts[1], parts[2]);

        var uri = $"com.epicgames.launcher://apps/{catalogNamespace}%3A{catalogItemId}%3A{appName}?action=launch&silent=true";

        Process.Start(new ProcessStartInfo
        {
            FileName = uri,
            UseShellExecute = true,
        });
    }
}
