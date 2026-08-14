namespace GameLauncher.Core.Entities;

/// <summary>
/// Plataformas de distribuição de jogos suportadas.
/// Adicionar uma nova plataforma aqui é o único lugar "central" a tocar
/// além de implementar os scanners/launchers específicos em Infrastructure.
/// </summary>
public enum Platform
{
    Steam,
    EpicGames,
    Gog,
    Ea,

    /// <summary>
    /// Jogo adicionado manualmente pelo usuário, fora de qualquer scanner
    /// automático (ex.: instalado via disco/instalador próprio, sem
    /// registro em nenhuma das outras plataformas).
    /// </summary>
    Manual
}
