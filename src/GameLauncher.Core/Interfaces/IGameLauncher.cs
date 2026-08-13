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

    /// <summary>
    /// Disparado quando o lançamento falha em background (ex.: dentro de um
    /// Task.Run) — Launch() em si pode retornar sem erro imediato porque o
    /// trabalho de verificar/abrir o client externo acontece de forma
    /// assíncrona. Sem esse evento, falhas nessa parte ficavam silenciosas.
    /// </summary>
    event EventHandler<string>? LaunchFailed;
}
