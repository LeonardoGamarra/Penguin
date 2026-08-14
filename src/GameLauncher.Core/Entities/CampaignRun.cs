namespace GameLauncher.Core.Entities;

/// <summary>
/// Uma "tentativa" de campanha de um jogo: do clique em "Começo de
/// Campanha" até "Campanha Concluída". Um jogo pode ter várias ao longo
/// do tempo (zerou, resetou pra jogar de novo) — cada reset cria uma nova
/// linha; a anterior fica guardada como histórico (é o que alimenta as
/// estatísticas de "jogos zerados" do calendário).
/// </summary>
public class CampaignRun
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required Guid GameId { get; set; }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Nulo enquanto a campanha ainda está em andamento.</summary>
    public DateTime? EndedAt { get; set; }

    /// <summary>Tempo total já jogado do jogo (soma de todas as sessões) no momento em que a campanha começou.</summary>
    public required TimeSpan PlaytimeAtStart { get; set; }

    /// <summary>Tempo total já jogado no momento em que a campanha foi concluída — nulo até lá.</summary>
    public TimeSpan? PlaytimeAtEnd { get; set; }

    public bool IsCompleted => EndedAt is not null;

    /// <summary>
    /// Tempo jogado especificamente durante essa campanha (tempo total no
    /// fim menos tempo total no início) — só existe depois de concluída.
    /// </summary>
    public TimeSpan? CampaignPlaytime => PlaytimeAtEnd is { } end ? end - PlaytimeAtStart : null;
}
