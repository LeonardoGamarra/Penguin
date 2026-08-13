using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Win32;

namespace GameLauncher.Infrastructure.Platforms.Gog;

/// <summary>
/// Descobre jogos instalados da GOG lendo o registro do Windows, onde o
/// instalador de cada jogo (com ou sem o GOG Galaxy) grava uma subchave em
/// HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\{gameID}.
/// </summary>
public class GogScanner : IPlatformScanner
{
    private const string GamesRegistryPath = @"SOFTWARE\WOW6432Node\GOG.com\Games";

    public Platform Platform => Platform.Gog;

    public IReadOnlyList<Game> ScanInstalledGames()
    {
        var games = new List<Game>();

        // GOG só registra em 32-bit view (WOW6432Node) em máquinas 64-bit,
        // mas tentamos a view nativa também por segurança em setups atípicos.
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var gamesKey = baseKey.OpenSubKey(GamesRegistryPath);
            if (gamesKey is null)
                continue;

            foreach (var gameId in gamesKey.GetSubKeyNames())
            {
                using var gameKey = gamesKey.OpenSubKey(gameId);
                if (gameKey is null)
                    continue;

                var game = TryBuildGame(
                    gameId,
                    gameKey.GetValue("gameName") as string,
                    gameKey.GetValue("exe") as string,
                    gameKey.GetValue("path") as string);

                if (game is not null && games.All(g => g.PlatformGameId != game.PlatformGameId))
                    games.Add(game);
            }
        }

        return games;
    }

    /// <summary>
    /// Monta o Game a partir dos valores brutos da chave de registro —
    /// separado do acesso ao registro em si para poder ser testado sem
    /// depender do Windows Registry real.
    /// </summary>
    internal static Game? TryBuildGame(string gameId, string? gameName, string? exe, string? installPath)
    {
        if (string.IsNullOrWhiteSpace(gameName) || string.IsNullOrWhiteSpace(exe))
            return null;

        // "exe" já costuma vir como caminho completo, mas alguns instaladores
        // antigos gravam só o nome do arquivo relativo a "path".
        var executablePath = Path.IsPathRooted(exe)
            ? exe
            : !string.IsNullOrWhiteSpace(installPath) ? Path.Combine(installPath, exe) : exe;

        return new Game
        {
            Name = gameName,
            Platform = Platform.Gog,
            PlatformGameId = gameId,
            ExecutablePath = executablePath,
            ProcessName = Path.GetFileName(executablePath),
        };
    }
}
