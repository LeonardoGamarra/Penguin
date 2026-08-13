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
    Ea
}
