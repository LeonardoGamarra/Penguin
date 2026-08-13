namespace GameLauncher.Core.Entities;

/// <summary>
/// Uma sessão de jogo: do momento em que o processo foi detectado rodando
/// até o momento em que ele foi encerrado. É a unidade base para o
/// tempo total de gameplay e para o calendário de rotina gamer.
/// </summary>
public class GameSession
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required Guid GameId { get; set; }

    public required DateTime StartedAt { get; set; }

    /// <summary>Nulo enquanto a sessão está em andamento.</summary>
    public DateTime? EndedAt { get; set; }

    public bool IsActive => EndedAt is null;

    public TimeSpan Duration => (EndedAt ?? DateTime.UtcNow) - StartedAt;
}
