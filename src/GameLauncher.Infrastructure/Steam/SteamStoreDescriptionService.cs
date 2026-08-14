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

    // A API da Steam trata "portuguese" (Portugal) e "brazilian" (Brasil)
    // como idiomas totalmente separados -- muitos jogos só têm ficha
    // traduzida num dos dois (ou só no brazilian, que é o mercado maior).
    // Testado na prática: Euro Truck Simulator 2 e GTA V Enhanced voltam
    // em inglês com l=portuguese (sem ficha em PT-PT) mas em português
    // correto com l=brazilian. Como o app é todo pt-BR (ver CultureInfo
    // "pt-BR" no Calendário/detalhes), o código certo é "brazilian".
    private const string SteamLanguageCode = "brazilian";

    public async Task<string?> GetDescriptionAsync(string steamAppId)
    {
        try
        {
            var url = $"https://store.steampowered.com/api/appdetails?appids={steamAppId}&l={SteamLanguageCode}";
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

    public async Task<string?> SearchDescriptionByNameAsync(string gameName)
    {
        try
        {
            var searchUrl = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(gameName)}&l={SteamLanguageCode}&cc=us";
            var json = await Http.GetStringAsync(searchUrl);

            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("items", out var items) || items.GetArrayLength() == 0)
                return null;

            var firstResult = items[0];
            if (!firstResult.TryGetProperty("id", out var idElement))
                return null;

            var resultName = firstResult.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            if (resultName is null || !NamesLooselyMatch(gameName, resultName))
                return null; // Provavelmente o jogo errado -- melhor não mostrar nada do que mostrar a descrição de outro jogo.

            var appId = idElement.GetInt32().ToString();
            return await GetDescriptionAsync(appId);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Compara nomes ignorando espaços/pontuação/maiúsculas — "A Short Hike" e "A Short Hike: Definitive Edition" batem, "A Short Hike" e "Baba Is You" não.</summary>
    private static bool NamesLooselyMatch(string a, string b)
    {
        var normalizedA = Normalize(a);
        var normalizedB = Normalize(b);
        return normalizedA.Contains(normalizedB, StringComparison.OrdinalIgnoreCase)
            || normalizedB.Contains(normalizedA, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string text) => Regex.Replace(text, "[^a-zA-Z0-9]", "");

    private static string StripHtmlTags(string html) => Regex.Replace(html, "<[^>]+>", " ");
}
