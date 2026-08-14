using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

/// <summary>
/// Busca uma imagem de capa pra jogos que não têm uma fonte própria
/// confiável (ao contrário da Steam, que expõe capa por URL pública).
/// </summary>
public interface ICoverArtService
{
    /// <summary>
    /// Retorna o caminho de um arquivo local já baixado/cacheado, ou null
    /// se não achar nada (sem API key configurada, sem resultado, falha de
    /// rede). Nunca lança exceção — enriquecimento visual não deve quebrar
    /// o resto do app.
    /// </summary>
    Task<string?> FindCoverImagePathAsync(Game game);
}
