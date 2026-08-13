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
    /// Disparado com uma mensagem de status vinda de trabalho em background
    /// (ex.: dentro de um Task.Run) — tanto falhas quanto avisos ("abri o
    /// client, tente jogar de novo quando ele carregar"). Launch() em si
    /// pode retornar sem erro imediato porque esse trabalho é assíncrono;
    /// sem esse evento, essas mensagens ficavam silenciosas.
    /// </summary>
    event EventHandler<string>? LaunchStatusChanged;
}
