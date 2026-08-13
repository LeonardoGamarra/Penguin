using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Win32;

namespace GameLauncher.Infrastructure.Platforms.Ea;

/// <summary>
/// Descobre jogos instalados da EA. Diferente do que a documentação da
/// comunidade sugeria, a chave HKLM\...\Origin Games só lista jogos que o
/// usuário *possui* (entitlements), não os que estão *instalados* — e o
/// EA App atual não deixa mais manifests .mfst como o Origin antigo.
///
/// A fonte confiável de verdade é o registro padrão de "Programas
/// Instalados" do Windows (Uninstall), onde jogos instalados via EA App
/// se registram com Publisher = "Electronic Arts", InstallLocation, e
/// DisplayIcon apontando pro executável do jogo.
/// </summary>
public class EaScanner : IPlatformScanner
{
    private const string UninstallRegistryPath = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string EaPublisher = "Electronic Arts";

    private static readonly string[] ExcludedExecutableKeywords =
    {
        "unins", "eacore", "easyanticheat", "vc_redist", "dxsetup", "directx", "crashreport", "cleanup"
    };

    public Platform Platform => Platform.Ea;

    public IReadOnlyList<Game> ScanInstalledGames()
    {
        var games = new List<Game>();
        var seenIds = new HashSet<string>();

        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var uninstallKey = baseKey.OpenSubKey(UninstallRegistryPath);
            if (uninstallKey is null)
                continue;

            foreach (var entryId in uninstallKey.GetSubKeyNames())
            {
                using var entryKey = uninstallKey.OpenSubKey(entryId);
                if (entryKey is null || !seenIds.Add(entryId))
                    continue;

                var game = TryBuildGame(
                    entryId,
                    entryKey.GetValue("Publisher") as string,
                    entryKey.GetValue("DisplayName") as string,
                    entryKey.GetValue("InstallLocation") as string,
                    entryKey.GetValue("DisplayIcon") as string,
                    FindLikelyExecutable);

                if (game is not null)
                    games.Add(game);
            }
        }

        return games;
    }

    /// <summary>
    /// Monta o Game a partir dos valores da entrada de "Programas
    /// Instalados" — separado do acesso ao registro para ser testável.
    /// </summary>
    internal static Game? TryBuildGame(
        string entryId,
        string? publisher,
        string? displayName,
        string? installLocation,
        string? displayIcon,
        Func<string, string?> findExecutable)
    {
        if (publisher is null || !publisher.Contains(EaPublisher, StringComparison.OrdinalIgnoreCase))
            return null;

        if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(installLocation))
            return null;

        var executablePath = TryGetExecutableFromDisplayIcon(displayIcon) ?? findExecutable(installLocation);

        return new Game
        {
            Name = displayName,
            Platform = Platform.Ea,
            PlatformGameId = entryId,
            ExecutablePath = executablePath,
            ProcessName = executablePath is null ? null : Path.GetFileName(executablePath),
        };
    }

    /// <summary>
    /// DisplayIcon costuma ser o próprio executável do jogo (às vezes entre
    /// aspas, às vezes com ",0" de índice de ícone no final) — mas pode
    /// apontar para um .ico separado, caso em que ignoramos e caímos na
    /// heurística de busca no diretório de instalação.
    /// </summary>
    internal static string? TryGetExecutableFromDisplayIcon(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon))
            return null;

        var path = displayIcon.Trim('"');

        var lastComma = path.LastIndexOf(',');
        if (lastComma > 0 && int.TryParse(path[(lastComma + 1)..], out _))
            path = path[..lastComma];

        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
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
