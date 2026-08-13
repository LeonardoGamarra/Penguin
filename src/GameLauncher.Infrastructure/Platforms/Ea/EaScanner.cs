using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Win32;

namespace GameLauncher.Infrastructure.Platforms.Ea;

/// <summary>
/// Descobre jogos instalados da EA (EA App, antigo Origin) lendo o registro
/// do Windows em HKLM\SOFTWARE\WOW6432Node\Origin Games\{offerId}.
///
/// Esse é o scanner mais "frágil" dos quatro: diferente da Steam (.acf) e
/// da Epic (.item em JSON), a EA não expõe um manifest limpo e documentado
/// — o registro só garante de forma confiável o diretório de instalação
/// ("Install Dir"), então o nome de exibição e o executável são inferidos.
/// Se algum jogo não for detectado corretamente, é aqui que se ajusta.
/// </summary>
public class EaScanner : IPlatformScanner
{
    private const string GamesRegistryPath = @"SOFTWARE\WOW6432Node\Origin Games";

    private static readonly string[] ExcludedExecutableKeywords =
    {
        "unins", "eacore", "easyanticheat", "vc_redist", "dxsetup", "directx", "crashreport", "battlelog"
    };

    public Platform Platform => Platform.Ea;

    public IReadOnlyList<Game> ScanInstalledGames()
    {
        var games = new List<Game>();

        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var gamesKey = baseKey.OpenSubKey(GamesRegistryPath);
        if (gamesKey is null)
            return games;

        foreach (var offerId in gamesKey.GetSubKeyNames())
        {
            using var gameKey = gamesKey.OpenSubKey(offerId);
            var installDir = gameKey?.GetValue("Install Dir") as string;

            var game = TryBuildGame(offerId, installDir, FindLikelyExecutable);
            if (game is not null)
                games.Add(game);
        }

        return games;
    }

    /// <summary>
    /// Monta o Game a partir do offerId e do diretório de instalação —
    /// recebe a busca do executável como delegate para poder ser testado
    /// sem precisar de um diretório real no disco.
    /// </summary>
    internal static Game? TryBuildGame(string offerId, string? installDir, Func<string, string?> findExecutable)
    {
        if (string.IsNullOrWhiteSpace(installDir))
            return null;

        var executablePath = findExecutable(installDir);

        return new Game
        {
            Name = DeriveDisplayName(installDir),
            Platform = Platform.Ea,
            PlatformGameId = offerId,
            ExecutablePath = executablePath,
            ProcessName = executablePath is null ? null : Path.GetFileName(executablePath),
        };
    }

    /// <summary>
    /// Sem um nome de exibição confiável no registro, usa o nome da pasta
    /// de instalação como aproximação (é o que a própria EA usa na maioria
    /// dos casos, ex.: "Battlefield 4", "Star Wars Squadrons").
    /// </summary>
    internal static string DeriveDisplayName(string installDir)
    {
        var folderName = new DirectoryInfo(installDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Name;
        return folderName.Replace('_', ' ').Trim();
    }

    private static string? FindLikelyExecutable(string installDir)
    {
        if (!Directory.Exists(installDir))
            return null;

        return Directory.EnumerateFiles(installDir, "*.exe", SearchOption.TopDirectoryOnly)
            .Where(f => !ExcludedExecutableKeywords.Any(keyword =>
                Path.GetFileName(f).Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(f => new FileInfo(f).Length)
            .FirstOrDefault();
    }
}
