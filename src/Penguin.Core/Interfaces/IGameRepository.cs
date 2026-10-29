using Penguin.Core.Entities;

namespace Penguin.Core.Interfaces;

public interface IGameRepository
{
    /// <summary>Insere o jogo se não existir (por Platform + PlatformGameId), ou atualiza os dados se já existir.</summary>
    void Upsert(Game game);

    IReadOnlyList<Game> GetAll();

    Game? GetById(Guid id);

    /// <summary>Remove o jogo da biblioteca (não afeta a instalação real do jogo, só o registro no launcher).</summary>
    void Delete(Guid id);

    /// <summary>
    /// Oculta/desoculta o jogo — diferente de Upsert, que nunca toca em
    /// IsHidden (pra um rescan das plataformas não desfazer a ocultação
    /// sozinho ao reencontrar o jogo instalado).
    /// </summary>
    void SetHidden(Guid id, bool isHidden);

    /// <summary>
    /// Marca/desmarca o jogo como "não está mais instalado" -- diferente
    /// de SetHidden, Upsert TOCA em IsUninstalled (zera pra false sempre
    /// que o rescan reencontra o jogo, já que "instalado" é um fato
    /// observável, não preferência do usuário como "oculto"). Ver
    /// Game.IsUninstalled.
    /// </summary>
    void SetUninstalled(Guid id, bool isUninstalled);

    /// <summary>Marca/desmarca o jogo como favorito — diferente de SetUninstalled, Upsert nunca toca em IsFavorite (preferência do usuário, como IsHidden).</summary>
    void SetFavorite(Guid id, bool isFavorite);

    /// <summary>Define o status do jogo (GameStatus.None limpa) — Upsert nunca toca em Status (preferência do usuário).</summary>
    void SetStatus(Guid id, GameStatus status);

    /// <summary>Salva a descrição buscada da Steam (ou null, se a busca não achou nada), em que idioma e quando foi buscada — cache local, ver Game.DescriptionFetchedAt/DescriptionLanguage.</summary>
    void SaveDescription(Guid id, string? description, string language, DateTime fetchedAtUtc);

    /// <summary>Marca quando a busca automática de capa tentou esse jogo pela última vez — ver Game.CoverArtCheckedAt.</summary>
    void SetCoverArtCheckedAt(Guid id, DateTime checkedAtUtc);

    /// <summary>
    /// Corrige manualmente o executável de um jogo (e o processo derivado
    /// dele) e marca ExecutablePathOverridden -- dali em diante, um rescan
    /// da plataforma de origem (Upsert) não sobrescreve mais esses dois
    /// campos com o que a heurística automática encontrar.
    /// </summary>
    void SetExecutablePath(Guid id, string executablePath);

    /// <summary>
    /// Mesma ideia de SetExecutablePath (marca ExecutablePathOverridden,
    /// protegido de rescan), mas sem caminho nenhum -- fallback pra quando
    /// o usuário identificou o processo certo (ver SelectProcessWindow),
    /// mas não dá pra confirmar o caminho do executável (processo rodando
    /// elevado/como administrador nega acesso ao MainModule pra um Penguin
    /// não-elevado). ProcessWatcher já sabe detectar sessão só pelo nome
    /// quando ExecutablePath é null -- menos preciso (pode confundir com
    /// outro processo de mesmo nome), mas é a única opção quando o caminho
    /// não é legível.
    /// </summary>
    void SetProcessNameOnly(Guid id, string processName);

    /// <summary>Liga/desliga a captura automática de um jogo e registra o motivo (null quando enabled=true) — ver Game.AutoScreenshotEnabled/AutoScreenshotDisabledReason.</summary>
    void SetAutoScreenshotEnabled(Guid id, bool enabled, string? reason);

    /// <summary>Marca/desmarca o aviso de "captura possivelmente travada no mesmo frame" — ver Game.AutoScreenshotStaleWarning.</summary>
    void SetAutoScreenshotStaleWarning(Guid id, bool warning);

    /// <summary>Cacheia (ou corrige manualmente) a subpasta de Vídeos\NVIDIA\ usada pela captura via NVIDIA Overlay — ver Game.NvidiaScreenshotFolderName.</summary>
    void SetNvidiaScreenshotFolderName(Guid id, string? folderName);
}
