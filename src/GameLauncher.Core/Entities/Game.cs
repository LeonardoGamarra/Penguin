namespace GameLauncher.Core.Entities;

/// <summary>
/// Representa um jogo instalado, independente da plataforma de origem.
/// </summary>
public class Game
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required string Name { get; set; }

    public required Platform Platform { get; set; }

    /// <summary>Identificador do jogo dentro da plataforma de origem (ex.: AppId da Steam).</summary>
    public required string PlatformGameId { get; set; }

    /// <summary>Caminho completo do executável, usado para localizar o jogo e montar a capa/ícone.</summary>
    public string? ExecutablePath { get; set; }

    /// <summary>Nome do processo (sem caminho, ex.: "csgo.exe") usado pelo ProcessWatcher para detectar sessões.</summary>
    public string? ProcessName { get; set; }

    public string? CoverImagePath { get; set; }

    public DateTime InstalledAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Ocultado pelo usuário — some da biblioteca por padrão e para de ser
    /// rastreado pelo ProcessWatcher, mas continua instalado e cadastrado
    /// (diferente de remover). Precisa sobreviver a um novo escaneamento:
    /// os scanners de plataforma reencontram o jogo e chamam Upsert de
    /// novo, mas isso não deve desfazer a ocultação — ver GameRepository.
    /// </summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// Descrição da Steam Store, cacheada localmente na primeira busca —
    /// null quando nunca foi buscada OU quando foi buscada e não achou
    /// nada (ver DescriptionFetchedAt pra diferenciar os dois casos).
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Quando a descrição foi buscada pela última vez — null significa
    /// "nunca buscada ainda". Existe pra diferenciar "não tentamos" de
    /// "tentamos e não achou nada", e pra decidir se vale a pena buscar
    /// de novo (ver GameDetailViewModel) sem bater na API toda vez que a
    /// página do jogo abre.
    /// </summary>
    public DateTime? DescriptionFetchedAt { get; set; }

    /// <summary>
    /// Quando a busca automática de capa (ver MainViewModel.FetchMissingCoverArt)
    /// tentou esse jogo pela última vez, mesmo sem sucesso — evita ficar
    /// batendo na SteamGridDB/CDN toda vez que o app abre pra jogos que já
    /// tentamos e não achamos capa nenhuma. Um clique manual em "Buscar
    /// capas faltando" ignora essa marca e tenta de novo mesmo assim.
    /// </summary>
    public DateTime? CoverArtCheckedAt { get; set; }
}
