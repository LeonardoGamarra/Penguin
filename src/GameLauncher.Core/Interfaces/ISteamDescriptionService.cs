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
}
