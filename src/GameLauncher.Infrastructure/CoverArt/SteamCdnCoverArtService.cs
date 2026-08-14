using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.CoverArt;

/// <summary>
/// Capa "grátis" pra jogos da Steam via CDN pública, sem precisar de API
/// key. Diferente da versão anterior (que só montava a URL e deixava o
/// <see cref="System.Windows.Media.Imaging.BitmapImage"/> tentar carregar
/// remotamente), aqui a imagem é baixada e verificada de verdade — alguns
/// jogos não têm essa capa específica no CDN (404), e antes isso resultava
/// numa imagem quebrada em silêncio em vez de cair pro placeholder.
/// </summary>
public class SteamCdnCoverArtService : ICoverArtService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    private readonly string _cacheDirectory;

    public SteamCdnCoverArtService(string cacheDirectory)
    {
        _cacheDirectory = cacheDirectory;
    }

    public async Task<string?> FindCoverImagePathAsync(Game game)
    {
        if (game.Platform != Platform.Steam)
            return null;

        var cachedPath = CoverArtCache.FindExisting(_cacheDirectory, game.Id);
        if (cachedPath is not null)
            return cachedPath;

        try
        {
            var url = $"https://cdn.akamai.steamstatic.com/steam/apps/{game.PlatformGameId}/library_600x900.jpg";
            using var response = await Http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
                return null;

            var bytes = await response.Content.ReadAsByteArrayAsync();
            return await CoverArtCache.SaveAsync(_cacheDirectory, game.Id, ".jpg", bytes);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            return null;
        }
    }
}
