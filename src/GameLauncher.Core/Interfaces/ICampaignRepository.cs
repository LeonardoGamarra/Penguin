using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

public interface ICampaignRepository
{
    void Add(CampaignRun run);

    void Update(CampaignRun run);

    /// <summary>A campanha em andamento do jogo (EndedAt nulo), ou null se não há nenhuma ativa.</summary>
    CampaignRun? GetActiveByGame(Guid gameId);

    /// <summary>Todas as campanhas (concluídas ou não) de um jogo, mais recente primeiro.</summary>
    IReadOnlyList<CampaignRun> GetByGame(Guid gameId);

    /// <summary>Campanhas concluídas com EndedAt dentro de [from, to) — base das estatísticas de "jogos zerados" do calendário.</summary>
    IReadOnlyList<CampaignRun> GetCompletedBetween(DateTime from, DateTime to);

    /// <summary>Campanhas iniciadas com StartedAt dentro de [from, to) — usado pra marcar o dia de início no calendário.</summary>
    IReadOnlyList<CampaignRun> GetStartedBetween(DateTime from, DateTime to);

    /// <summary>Remove uma campanha específica (usado ao "resetar" — a campanha concluída anterior é apagada, não só ocultada).</summary>
    void Delete(Guid id);

    /// <summary>Remove todas as campanhas de um jogo (usado ao remover o jogo da biblioteca).</summary>
    void DeleteByGame(Guid gameId);
}
