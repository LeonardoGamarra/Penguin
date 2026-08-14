using System.Text.Json;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.CoverArt;

/// <summary>
/// Busca capa de jogos que não vieram da Steam usando a SteamGridDB —
/// banco de dados comunitário de capas, cobrindo praticamente qualquer
/// jogo por nome. Precisa de uma API key gratuita (steamgriddb.com,
/// criar conta e gerar em Preferences > API), configurada em Configurações.
/// </summary>
public class SteamGridDbCoverArtService : ICoverArtService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly IAppSettingsStore _settingsStore;
    private readonly string _cacheDirectory;

    public SteamGridDbCoverArtService(IAppSettingsStore settingsStore, string cacheDirectory)
    {
        _settingsStore = settingsStore;
        _cacheDirectory = cacheDirectory;
    }

    public async Task<string?> FindCoverImagePathAsync(Game game)
    {
        var apiKey = _settingsStore.Load().SteamGridDbApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            return null;

        // Já tem uma capa cacheada desse jogo? Não bate na API de novo à
        // toa (evita gastar limite de requisição e deixa instantâneo).
        var cachedPath = FindExistingCachedFile(game.Id);
        if (cachedPath is not null)
            return cachedPath;

        try
        {
            var gridDbGameId = await SearchGameIdAsync(game.Name, apiKey);
            if (gridDbGameId is null)
                return null;

            var imageUrl = await FindGridImageUrlAsync(gridDbGameId.Value, apiKey);
            if (imageUrl is null)
                return null;

            return await DownloadAndCacheAsync(game.Id, imageUrl);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException)
        {
            return null;
        }
    }

    private static async Task<int?> SearchGameIdAsync(string gameName, string apiKey)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"https://www.steamgriddb.com/api/v2/search/autocomplete/{Uri.EscapeDataString(gameName)}");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("success", out var success) || !success.GetBoolean())
            return null;
        if (!document.RootElement.TryGetProperty("data", out var data) || data.GetArrayLength() == 0)
            return null;

        return data[0].GetProperty("id").GetInt32();
    }

    private static async Task<string?> FindGridImageUrlAsync(int gridDbGameId, string apiKey)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"https://www.steamgriddb.com/api/v2/grids/game/{gridDbGameId}?dimensions=600x900&limit=1");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            return null;

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("success", out var success) || !success.GetBoolean())
            return null;
        if (!document.RootElement.TryGetProperty("data", out var data) || data.GetArrayLength() == 0)
            return null;

        return data[0].GetProperty("url").GetString();
    }

    private async Task<string> DownloadAndCacheAsync(Guid gameId, string imageUrl)
    {
        Directory.CreateDirectory(_cacheDirectory);

        var extension = Path.GetExtension(new Uri(imageUrl).AbsolutePath);
        if (string.IsNullOrWhiteSpace(extension))
            extension = ".png";

        var filePath = Path.Combine(_cacheDirectory, $"{gameId}{extension}");
        var bytes = await Http.GetByteArrayAsync(imageUrl);
        await File.WriteAllBytesAsync(filePath, bytes);

        return filePath;
    }

    private string? FindExistingCachedFile(Guid gameId)
    {
        if (!Directory.Exists(_cacheDirectory))
            return null;

        return Directory.EnumerateFiles(_cacheDirectory, $"{gameId}.*").FirstOrDefault();
    }
}
