using Microsoft.Win32;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;

namespace Penguin.Infrastructure.Platforms.Steam;

/// <summary>
/// Lê as horas de cada jogo do localconfig.vdf que a própria Steam mantém em
/// userdata\&lt;id&gt;\config (campo Playtime, em minutos) -- sem API key nem internet.
/// Com mais de uma conta no PC, vale o maior valor de cada jogo.
/// </summary>
public class SteamPlaytimeImporter : ISteamPlaytimeImporter
{
    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly string? _steamPathOverride;

    /// <param name="steamPathOverride">Pasta da Steam; null = descobre pelo registro (os testes passam uma pasta falsa).</param>
    public SteamPlaytimeImporter(IGameRepository gameRepository, ISessionRepository sessionRepository, string? steamPathOverride = null)
    {
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;
        _steamPathOverride = steamPathOverride;
    }

    public SteamPlaytimeImportResult Import()
    {
        var steamPath = _steamPathOverride ?? FindSteamInstallPath();
        var minutesByApp = steamPath is null ? null : ReadPlaytimeMinutes(steamPath);
        if (minutesByApp is null)
            return new SteamPlaytimeImportResult(false, 0, TimeSpan.Zero);

        var updated = 0;
        var imported = TimeSpan.Zero;
        foreach (var game in _gameRepository.GetAll().Where(g => g.Platform == Platform.Steam))
        {
            if (!minutesByApp.TryGetValue(game.PlatformGameId, out var minutes))
                continue;

            var tracked = _sessionRepository.GetTrackedPlaytime(game.Id);
            var previous = _sessionRepository.GetTotalPlaytime(game.Id) - tracked;
            var missing = TimeSpan.FromMinutes(minutes) - tracked;
            var prior = missing > TimeSpan.Zero ? missing : TimeSpan.Zero;

            _sessionRepository.SetImportedPlaytime(game.Id, prior);
            imported += prior;
            if (prior != previous)
                updated++;
        }

        return new SteamPlaytimeImportResult(true, updated, imported);
    }

    private static string? FindSteamInstallPath()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        return key?.GetValue("SteamPath") as string;
    }

    /// <summary>appid -> minutos (maior entre as contas); null se não existe nenhum localconfig.vdf.</summary>
    private static Dictionary<string, long>? ReadPlaytimeMinutes(string steamPath)
    {
        var userdata = Path.Combine(steamPath, "userdata");
        if (!Directory.Exists(userdata))
            return null;

        Dictionary<string, long>? result = null;
        foreach (var userDir in Directory.EnumerateDirectories(userdata))
        {
            var file = Path.Combine(userDir, "config", "localconfig.vdf");
            if (!File.Exists(file))
                continue;

            try
            {
                var apps = VdfParser.Parse(File.ReadAllText(file))["UserLocalConfigStore"]?["Software"]?["Valve"]?["Steam"]?["apps"];
                result ??= new Dictionary<string, long>();
                if (apps is null)
                    continue;

                foreach (var (appId, node) in apps.Children)
                {
                    if (long.TryParse(node.GetString("Playtime"), out var minutes) && minutes > 0
                        && (!result.TryGetValue(appId, out var known) || minutes > known))
                        result[appId] = minutes;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
            {
                // Arquivo ilegível de uma conta: ignora e segue com as outras.
            }
        }

        return result;
    }
}
