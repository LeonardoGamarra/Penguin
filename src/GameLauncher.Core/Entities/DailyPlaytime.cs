namespace GameLauncher.Core.Entities;

/// <summary>
/// Tempo jogado de um jogo específico, dentro de um único dia — a unidade
/// base do calendário de rotina gamer.
/// </summary>
public class DailyPlaytime
{
    public required Guid GameId { get; set; }

    public required TimeSpan Duration { get; set; }
}
