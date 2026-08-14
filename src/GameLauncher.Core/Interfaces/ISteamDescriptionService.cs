namespace GameLauncher.Core.Interfaces;

/// <summary>
/// Busca a descrição curta de um jogo na loja da Steam. Só existe pra
/// jogos da Steam — outras plataformas não têm uma fonte pública
/// equivalente, então a UI simplesmente não mostra nada nesse caso.
/// </summary>
public interface ISteamDescriptionService
{
    /// <summary>Retorna null se o jogo não tem descrição disponível, a API falhar, ou a rede estiver fora.</summary>
    Task<string?> GetDescriptionAsync(string steamAppId);

    /// <summary>
    /// Pra jogos que não são da Steam: procura pelo nome na loja da Steam e,
    /// se achar um resultado com nome parecido o suficiente, usa a
    /// descrição dele. Retorna null se não achar nada confiável.
    /// </summary>
    Task<string?> SearchDescriptionByNameAsync(string gameName);
}
