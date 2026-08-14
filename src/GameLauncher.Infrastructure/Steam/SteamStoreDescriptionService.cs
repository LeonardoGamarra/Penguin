using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Steam;

/// <summary>
/// Busca a descrição curta de um jogo pela API pública da loja da Steam
/// (não precisa de API key). Qualquer falha (rede fora, timeout, jogo sem
/// ficha na loja) vira "sem descrição" em vez de propagar erro — é
/// conteúdo de enriquecimento, não deve quebrar a tela de detalhes.
/// </summary>
public class SteamStoreDescriptionService : ISteamDescriptionService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    public async Task<string?> GetDescriptionAsync(string steamAppId)
    {
        try
        {
            var url = $"https://store.steampowered.com/api/appdetails?appids={steamAppId}&l=portuguese";
            var json = await Http.GetStringAsync(url);

            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty(steamAppId, out var entry))
                return null;

            if (!entry.TryGetProperty("success", out var success) || !success.GetBoolean())
                return null;

            if (!entry.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("short_description", out var descriptionElement))
                return null;

            var rawDescription = descriptionElement.GetString();
            if (string.IsNullOrWhiteSpace(rawDescription))
                return null;

            return WebUtility.HtmlDecode(StripHtmlTags(rawDescription)).Trim();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private static string StripHtmlTags(string html) => Regex.Replace(html, "<[^>]+>", " ");
}
