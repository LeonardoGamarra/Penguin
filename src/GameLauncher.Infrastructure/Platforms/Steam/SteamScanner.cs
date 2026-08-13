using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Win32;

namespace GameLauncher.Infrastructure.Platforms.Steam;

/// <summary>
/// Descobre jogos instalados da Steam lendo o registro do Windows
/// (para achar a instalação) e os arquivos appmanifest_*.acf de cada
/// biblioteca configurada (libraryfolders.vdf).
/// </summary>
public class SteamScanner : IPlatformScanner
{
    public Platform Platform => Platform.Steam;

    public IReadOnlyList<Game> ScanInstalledGames()
    {
        var games = new List<Game>();

        var steamPath = FindSteamInstallPath();
        if (steamPath is null)
            return games;

        foreach (var libraryPath in FindLibraryFolders(steamPath))
        {
            var steamAppsDir = Path.Combine(libraryPath, "steamapps");
            if (!Directory.Exists(steamAppsDir))
                continue;

            foreach (var manifestFile in Directory.EnumerateFiles(steamAppsDir, "appmanifest_*.acf"))
            {
                var game = TryParseManifest(manifestFile, steamAppsDir);
                if (game is not null)
                    games.Add(game);
            }
        }

        return games;
    }

    private static string? FindSteamInstallPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        return key?.GetValue("SteamPath") as string;
    }

    /// <summary>
    /// A biblioteca padrão (dentro da própria instalação) mais as
    /// bibliotecas adicionais declaradas em steamapps/libraryfolders.vdf.
    /// </summary>
    private static IEnumerable<string> FindLibraryFolders(string steamPath)
    {
        yield return steamPath;

        var libraryFoldersFile = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(libraryFoldersFile))
            yield break;

        var root = VdfParser.Parse(File.ReadAllText(libraryFoldersFile));
        var librariesNode = root["libraryfolders"];
        if (librariesNode is null)
            yield break;

        foreach (var (_, entry) in librariesNode.Children)
        {
            var path = entry.GetString("path");
            if (!string.IsNullOrWhiteSpace(path))
                yield return path;
        }
    }

    private static Game? TryParseManifest(string manifestFile, string steamAppsDir)
    {
        try
        {
            var root = VdfParser.Parse(File.ReadAllText(manifestFile));
            var appState = root["AppState"];
            if (appState is null)
                return null;

            var appId = appState.GetString("appid");
            var name = appState.GetString("name");
            var installDir = appState.GetString("installdir");

            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDir))
                return null;

            var fullInstallDir = Path.Combine(steamAppsDir, "common", installDir);
            var executablePath = FindLikelyExecutable(fullInstallDir);

            return new Game
            {
                Name = name,
                Platform = Platform.Steam,
                PlatformGameId = appId,
                ExecutablePath = executablePath,
                ProcessName = executablePath is null ? null : Path.GetFileName(executablePath),
            };
        }
        catch (IOException)
        {
            // Manifesto sendo escrito/corrompido nesse instante: ignora e segue.
            return null;
        }
    }

    /// <summary>
    /// Heurística simples: o maior .exe na raiz da pasta de instalação
    /// costuma ser o executável principal do jogo. Não é infalível, mas
    /// cobre a maioria dos casos sem precisar de uma base de dados externa.
    /// </summary>
    private static string? FindLikelyExecutable(string installDir)
    {
        if (!Directory.Exists(installDir))
            return null;

        return Directory.EnumerateFiles(installDir, "*.exe", SearchOption.TopDirectoryOnly)
            .Where(f => !Path.GetFileName(f).Contains("unins", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => new FileInfo(f).Length)
            .FirstOrDefault();
    }
}
