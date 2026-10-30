using Penguin.Core.Entities;

namespace Penguin.Core.Interfaces;

public interface ISessionRepository
{
    void Add(GameSession session);

    void Update(GameSession session);

    IReadOnlyList<GameSession> GetByGame(Guid gameId);

    /// <summary>Todas as sessões que tocam o intervalo [from, to) — base para o calendário.</summary>
    IReadOnlyList<GameSession> GetBetween(DateTime from, DateTime to);

    /// <summary>Tempo total já jogado de um jogo: as sessões registradas aqui MAIS o tempo anterior importado (ver SetImportedPlaytime).</summary>
    TimeSpan GetTotalPlaytime(Guid gameId);

    /// <summary>Só o que o Penguin mediu (soma das sessões), sem o tempo importado.</summary>
    TimeSpan GetTrackedPlaytime(Guid gameId);

    /// <summary>
    /// Tempo jogado ANTES de o Penguin acompanhar o jogo (ex.: horas da Steam). Soma-se ao total mas não vira
    /// sessão: não aparece no Calendário nem tem dia. Zero remove o registro.
    /// </summary>
    void SetImportedPlaytime(Guid gameId, TimeSpan playtime);

    /// <summary>
    /// Quando cada jogo foi jogado pela última vez (UTC): o fim da sessão
    /// mais recente (ou o início, se a sessão ficou sem fim). Jogos que
    /// nunca tiveram sessão não aparecem no resultado. Base da ordenação
    /// "Jogados recentemente".
    /// </summary>
    IReadOnlyDictionary<Guid, DateTime> GetLastPlayedByGame();

    /// <summary>Remove todas as sessões de um jogo (usado ao remover o jogo da biblioteca).</summary>
    void DeleteByGame(Guid gameId);

    /// <summary>Remove TODAS as sessões de TODOS os jogos (usado pelo "Resetar tempos" das Configurações) — zera o tempo total de cada jogo e esvazia o Calendário.</summary>
    void DeleteAll();

    /// <summary>
    /// Tempo jogado por jogo dentro de um único dia (horário local),
    /// ordenado do maior tempo pro menor — a base do calendário de rotina
    /// gamer. Sessões que cruzam a virada do dia são recortadas: só a
    /// parte que caiu dentro do dia pedido entra na soma.
    /// </summary>
    IReadOnlyList<DailyPlaytime> GetPlaytimeByDay(DateTime localDay);
}
