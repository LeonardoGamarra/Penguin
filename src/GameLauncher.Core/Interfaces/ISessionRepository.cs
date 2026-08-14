using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

public interface ISessionRepository
{
    void Add(GameSession session);

    void Update(GameSession session);

    IReadOnlyList<GameSession> GetByGame(Guid gameId);

    /// <summary>Todas as sessões que tocam o intervalo [from, to) — base para o calendário.</summary>
    IReadOnlyList<GameSession> GetBetween(DateTime from, DateTime to);

    /// <summary>Tempo total (somado) já jogado de um jogo específico.</summary>
    TimeSpan GetTotalPlaytime(Guid gameId);

    /// <summary>Remove todas as sessões de um jogo (usado ao remover o jogo da biblioteca).</summary>
    void DeleteByGame(Guid gameId);
}
