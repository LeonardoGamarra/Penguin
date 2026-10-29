namespace Penguin.Core.Entities;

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

    /// <summary>
    /// True quando o usuário corrigiu manualmente o executável (ver
    /// MainViewModel.EditExecutablePath) -- em vários jogos o scanner
    /// automático acha um executável "auxiliar" em vez do jogo de verdade
    /// (launcher que fica de pé, crash handler, etc.). Uma vez corrigido,
    /// um novo escaneamento (Upsert) não pode mais sobrescrever
    /// ExecutablePath/ProcessName com a heurística automática -- mesma
    /// ideia de IsHidden, que também sobrevive a um rescan.
    /// </summary>
    public bool ExecutablePathOverridden { get; set; }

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
    /// Marcado pelo usuário como "não está mais instalado" — não pode ser
    /// lançado (LaunchGame recusa) e para de ser rastreado pelo
    /// ProcessWatcher, mas o jogo continua cadastrado com todo o
    /// histórico (screenshots, tempo de jogo, campanhas) intacto e
    /// visível — diferente de remover, que apaga tudo. Some da biblioteca
    /// por padrão, igual IsHidden (mesmo padrão de "Mostrar ocultos" /
    /// "Mostrar desinstalados"). Ao contrário de IsHidden, um rescan que
    /// reencontra o jogo instalado desmarca isso sozinho (ver
    /// GameRepository.Upsert) — diferente de "oculto", que é preferência
    /// pura do usuário, "instalado" é um fato que o scanner pode observar
    /// diretamente.
    /// </summary>
    public bool IsUninstalled { get; set; }

    /// <summary>
    /// Marcado pelo usuário como favorito -- selo de estrela no card e
    /// filtro "só favoritos". Preferência pura, igual IsHidden: um rescan
    /// das plataformas (Upsert) nunca desfaz.
    /// </summary>
    public bool IsFavorite { get; set; }

    /// <summary>
    /// Status marcado pelo usuário (jogando, backlog, zerado...) --
    /// preferência pura, como IsFavorite: um rescan nunca desfaz.
    /// </summary>
    public GameStatus Status { get; set; }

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
    /// Em que idioma a Description atual foi buscada ("pt-BR"/"en-US") —
    /// null pra descrições salvas antes desse campo existir (tratadas como
    /// pt-BR, idioma padrão de então). Se o idioma do app mudar, esse
    /// campo não bate mais com o idioma atual e a descrição é rebuscada
    /// mesmo que o cache de 1 dia ainda esteja "fresco" (ver
    /// GameDetailViewModel) — senão o usuário trocaria pra inglês e
    /// continuaria vendo texto em português até o cache expirar sozinho.
    /// </summary>
    public string? DescriptionLanguage { get; set; }

    /// <summary>
    /// Quando a busca automática de capa (ver MainViewModel.FetchMissingCoverArt)
    /// tentou esse jogo pela última vez, mesmo sem sucesso — evita ficar
    /// batendo na SteamGridDB/CDN toda vez que o app abre pra jogos que já
    /// tentamos e não achamos capa nenhuma. Um clique manual em "Buscar
    /// capas faltando" ignora essa marca e tenta de novo mesmo assim.
    /// </summary>
    public DateTime? CoverArtCheckedAt { get; set; }

    /// <summary>
    /// Se falso, a captura automática (por intervalo) pula esse jogo — a
    /// manual (F9) continua funcionando normalmente. Começa true pra todo
    /// jogo; vira false sozinho quando o AutoScreenshotScheduler detecta
    /// falhas seguidas ao tentar capturar (ver AutoScreenshotDisabledReason),
    /// ou quando o usuário desativa manualmente na página do jogo.
    /// </summary>
    public bool AutoScreenshotEnabled { get; set; } = true;

    /// <summary>
    /// Motivo de AutoScreenshotEnabled ter virado false — null quando está
    /// ativado. "NoWindow" quando foi o próprio app que desativou sozinho
    /// (não conseguiu achar a janela do jogo em tentativas seguidas);
    /// "Manual" quando foi o usuário que desativou pela página do jogo.
    /// Só serve pra exibir o motivo certo na UI.
    /// </summary>
    public string? AutoScreenshotDisabledReason { get; set; }

    /// <summary>
    /// True quando as últimas capturas automáticas desse jogo saíram
    /// idênticas entre si — sinal de que a captura pode estar "presa" no
    /// mesmo frame (limitação conhecida em fullscreen exclusivo, ver
    /// README). Diferente de AutoScreenshotEnabled: é só um aviso, a
    /// captura continua tentando — o usuário decide se quer desativar.
    /// Some sozinho assim que uma captura sair diferente da anterior.
    /// </summary>
    public bool AutoScreenshotStaleWarning { get; set; }

    /// <summary>
    /// Nome da subpasta dentro de Vídeos\NVIDIA\ onde o NVIDIA Overlay
    /// salva os screenshots desse jogo -- cacheado depois da primeira
    /// captura bem-sucedida (ver NvidiaOverlayScreenshotCapturer) pra não
    /// precisar testar os candidatos de novo (nome do jogo, nome do
    /// executável) a cada captura seguinte. Também pode ser corrigido
    /// manualmente pelo usuário (ver MainViewModel.EditNvidiaScreenshotFolder)
    /// quando nenhum candidato bate com o nome de verdade que a NVIDIA usa
    /// (ex.: GTA V salva em "Grand Theft Auto V Enhanced", não no nome do
    /// executável nem sempre igual ao nome cadastrado do jogo). Só
    /// relevante quando ScreenshotCaptureMode.Nvidia está selecionado;
    /// null enquanto nunca resolvido ainda.
    /// </summary>
    public string? NvidiaScreenshotFolderName { get; set; }
}
