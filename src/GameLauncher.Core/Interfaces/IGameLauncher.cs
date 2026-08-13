using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

/// <summary>
/// Sabe como iniciar um jogo de uma plataforma específica
/// (normalmente via protocolo customizado, ex.: steam://run/{appid}).
/// </summary>
public interface IGameLauncher
{
    Platform Platform { get; }

    void Launch(Game game);
}
