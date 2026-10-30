using Penguin.Core.Entities;

namespace Penguin.Core.Interfaces;

/// <summary>
/// Busca a imagem "hero" (faixa larga, tipo banner) de um jogo, usada como
/// fundo da página de detalhes. Retorna o caminho de um arquivo local
/// cacheado, ou null se não achar nada. Nunca lança exceção -- enfeite
/// visual não pode quebrar o resto do app.
/// </summary>
public interface IHeroArtService
{
    Task<string?> FindHeroImagePathAsync(Game game);
}
