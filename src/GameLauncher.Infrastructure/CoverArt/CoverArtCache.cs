namespace GameLauncher.Infrastructure.CoverArt;

/// <summary>
/// Lógica de cache em disco compartilhada entre as fontes de capa
/// (Steam CDN, SteamGridDB): um arquivo por jogo, nomeado pelo Id.
/// </summary>
internal static class CoverArtCache
{
    public static string? FindExisting(string cacheDirectory, Guid gameId)
    {
        if (!Directory.Exists(cacheDirectory))
            return null;

        return Directory.EnumerateFiles(cacheDirectory, $"{gameId}.*").FirstOrDefault();
    }

    public static async Task<string> SaveAsync(string cacheDirectory, Guid gameId, string extension, byte[] bytes)
    {
        Directory.CreateDirectory(cacheDirectory);

        if (string.IsNullOrWhiteSpace(extension))
            extension = ".jpg";

        var filePath = Path.Combine(cacheDirectory, $"{gameId}{extension}");
        await File.WriteAllBytesAsync(filePath, bytes);
        return filePath;
    }
}
