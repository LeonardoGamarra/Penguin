using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

/// <summary>
/// Monitora, em background, quais jogos da biblioteca estão com o processo
/// rodando, disparando eventos de início/fim de sessão. É a peça que
/// alimenta o tempo total de gameplay e o calendário.
/// </summary>
public interface IProcessWatcher
{
    event EventHandler<Game>? GameStarted;
    event EventHandler<GameSession>? GameStopped;

    /// <summary>Define a lista de jogos observados (chamar de novo para atualizar).</summary>
    void SetWatchedLibrary(IReadOnlyList<Game> library);

    void Start();
    void Stop();
}
