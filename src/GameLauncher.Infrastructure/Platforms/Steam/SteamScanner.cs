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
    /// Executáveis auxiliares comuns que às vezes ficam maiores (em bytes)
    /// que o jogo de verdade -- ex.: o crash handler do Unity já foi visto
    /// maior que o .exe de um demo pequeno, fazendo a heurística de "maior
    /// arquivo" escolher errado (o jogo aí não tem janela pra rastrear/
    /// tirar screenshot, mesmo rodando de verdade).
    /// </summary>
    private static readonly string[] NonGameExecutableNameFragments =
    [
        "unins",                // instalador/desinstalador
        "unitycrashhandler",    // crash handler do Unity (UnityCrashHandler32/64.exe)
        "crashreportclient",    // crash handler do Unreal Engine
        "crashpad_handler",     // crash handler do Chromium Embedded Framework (comum em launchers in-game)
        "vcredist", "vc_redist", "dxsetup", "dotnetfx", // instaladores de runtime redistribuídos junto do jogo
    ];

    /// <summary>
    /// Heurística simples: o maior .exe na raiz da pasta de instalação
    /// (que não seja um instalador/crash handler/redist conhecido)
    /// costuma ser o executável principal do jogo. Não é infalível, mas
    /// cobre a maioria dos casos sem precisar de uma base de dados externa.
    /// </summary>
    internal static string? FindLikelyExecutable(string installDir)
    {
        if (!Directory.Exists(installDir))
            return null;

        return Directory.EnumerateFiles(installDir, "*.exe", SearchOption.TopDirectoryOnly)
            .Where(f => !NonGameExecutableNameFragments.Any(fragment =>
                Path.GetFileName(f).Contains(fragment, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(f => new FileInfo(f).Length)
            .FirstOrDefault();
    }
}
