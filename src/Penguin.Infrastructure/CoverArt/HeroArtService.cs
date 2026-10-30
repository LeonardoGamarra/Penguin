using System.Net.Http.Headers;
using System.Text.Json;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;

namespace Penguin.Infrastructure.CoverArt;

/// <summary>
/// Hero (banner largo) do jogo: tenta a SteamGridDB primeiro (tipo "heroes",
/// precisa da API key das Configurações; pra jogos da Steam usa o appid
/// direto, pros demais busca por nome) e, se não achar, cai no
/// library_hero.jpg da CDN pública da Steam (só jogos da Steam). Um arquivo
/// por jogo na pasta de cache, nomeado pelo Id.
/// </summary>
public class HeroArtService : IHeroArtService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    private readonly IAppSettingsStore _settingsStore;
    private readonly string _cacheDirectory;

    public HeroArtService(IAppSettingsStore settingsStore, string cacheDirectory)
    {
        _settingsStore = settingsStore;
        _cacheDirectory = cacheDirectory;
    }

    public async Task<string?> FindHeroImagePathAsync(Game game)
    {
        var cachedPath = CoverArtCache.FindExisting(_cacheDirectory, game.Id);
        if (cachedPath is not null)
            return cachedPath;

        try
        {
            var apiKey = _settingsStore.Load().SteamGridDbApiKey;
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                var url = await FindGridDbHeroUrlAsync(game, apiKey);
                if (url is not null)
                {
                    var bytes = await Http.GetByteArrayAsync(url);
                    return await CoverArtCache.SaveAsync(_cacheDirectory, game.Id, Path.GetExtension(new Uri(url).AbsolutePath), bytes);
                }
            }

            if (game.Platform == Platform.Steam)
            {
                using var response = await Http.GetAsync($"https://cdn.akamai.steamstatic.com/steam/apps/{game.PlatformGameId}/library_hero.jpg");
                if (response.IsSuccessStatusCode)
                    return await CoverArtCache.SaveAsync(_cacheDirectory, game.Id, ".jpg", await response.Content.ReadAsByteArrayAsync());
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or UriFormatException)
        {
        }

        return null;
    }

    private static async Task<string?> FindGridDbHeroUrlAsync(Game game, string apiKey)
    {
        var path = game.Platform == Platform.Steam
            ? $"heroes/steam/{game.PlatformGameId}"
            : await SearchHeroesPathAsync(game.Name, apiKey);
        if (path is null)
            return null;

        return await GetFirstUrlAsync($"https://www.steamgriddb.com/api/v2/{path}", apiKey);
    }

    private static async Task<string?> SearchHeroesPathAsync(string gameName, string apiKey)
    {
        using var request = Authorized($"https://www.steamgriddb.com/api/v2/search/autocomplete/{Uri.EscapeDataString(gameName)}", apiKey);
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            return null;

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0)
            return null;

        return $"heroes/game/{data[0].GetProperty("id").GetInt32()}";
    }

    private static async Task<string?> GetFirstUrlAsync(string url, string apiKey)
    {
        using var request = Authorized(url, apiKey);
        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            return null;

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0)
            return null;

        return data[0].GetProperty("url").GetString();
    }

    private static HttpRequestMessage Authorized(string url, string apiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return request;
    }
}
