using System.Text.Json;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Platforms.Epic;

/// <summary>
/// Descobre jogos instalados da Epic Games Store lendo os manifests
/// (.item, formato JSON) que o launcher deixa em
/// %ProgramData%\Epic\EpicGamesLauncher\Data\Manifests para cada jogo instalado.
/// Bem mais simples que o parser VDF da Steam, já que é JSON de verdade.
/// </summary>
public class EpicScanner : IPlatformScanner
{
    public Platform Platform => Platform.EpicGames;

    public IReadOnlyList<Game> ScanInstalledGames()
    {
        var games = new List<Game>();

        var manifestsDir = GetManifestsDirectory();
        if (!Directory.Exists(manifestsDir))
            return games;

        foreach (var manifestFile in Directory.EnumerateFiles(manifestsDir, "*.item"))
        {
            var game = TryParseManifest(manifestFile);
            if (game is not null)
                games.Add(game);
        }

        return games;
    }

    private static string GetManifestsDirectory()
    {
        var commonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return Path.Combine(commonAppData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
    }

    private static Game? TryParseManifest(string manifestFile)
    {
        try
        {
            var json = File.ReadAllText(manifestFile);
            return ParseManifestJson(json);
        }
        catch (JsonException)
        {
            // Manifesto corrompido/incompleto: ignora e segue para o próximo.
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Parsing puro do conteúdo de um manifest .item — separado do acesso a
    /// disco para poder ser testado sem precisar de um Epic Games Launcher instalado.
    /// </summary>
    internal static Game? ParseManifestJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        // Instalação incompleta/cancelada: não conta como jogo instalado.
        if (root.TryGetProperty("bIsIncompleteInstall", out var incomplete) && incomplete.GetBoolean())
            return null;

        var displayName = GetString(root, "DisplayName");
        var appName = GetString(root, "AppName");
        var installLocation = GetString(root, "InstallLocation");
        var launchExecutable = GetString(root, "LaunchExecutable");
        var catalogNamespace = GetString(root, "CatalogNamespace");
        var catalogItemId = GetString(root, "CatalogItemId");

        if (string.IsNullOrWhiteSpace(displayName) || string.IsNullOrWhiteSpace(appName))
            return null;

        string? executablePath = null;
        if (!string.IsNullOrWhiteSpace(installLocation) && !string.IsNullOrWhiteSpace(launchExecutable))
            executablePath = Path.Combine(installLocation, launchExecutable);

        // O identificador usado pra lançar o jogo é "namespace:itemId:appName" —
        // guardamos os três juntos aqui porque IGameLauncher só recebe PlatformGameId.
        var launchId = $"{catalogNamespace}:{catalogItemId}:{appName}";

        return new Game
        {
            Name = displayName,
            Platform = Platform.EpicGames,
            PlatformGameId = launchId,
            ExecutablePath = executablePath,
            ProcessName = executablePath is null ? null : Path.GetFileName(executablePath),
        };
    }

    private static string? GetString(JsonElement root, string propertyName) =>
        root.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
