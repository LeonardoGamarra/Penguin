using System.Collections.ObjectModel;
using System.IO;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Penguin.Infrastructure.Diagnostics;
using Penguin.Infrastructure.Screenshots;
using CorePlatform = Penguin.Core.Entities.Platform;

namespace Penguin.App.ViewModels;

/// <summary>Em que ponto o jogador está na campanha do jogo — controla o texto/ação do botão na página de detalhes.</summary>
public enum CampaignState
{
    /// <summary>Nunca começou (ou nunca chegou a ser marcada) — botão oferece "Começo de Campanha".</summary>
    NotStarted,

    /// <summary>Começou e ainda não foi marcada como concluída — botão oferece "Concluir Campanha".</summary>
    InProgress,

    /// <summary>Já foi concluída — botão oferece resetar pra jogar (e zerar) de novo.</summary>
    Completed,
}

/// <summary>
/// Estado da "página do jogo" (aberta ao clicar num card da biblioteca):
/// descrição (Steam, carregada de forma assíncrona), miniaturas das
/// screenshots já capturadas, o progresso de campanha, e os atalhos pra
/// jogar/remover/voltar.
/// </summary>
public class GameDetailViewModel : ObservableObject, IDisposable
{
    // Recuo de parágrafo aplicado no início da descrição: três espaços
    // "em" ( ), mais largos que um espaço normal, pra ficar visível.
    private const string ParagraphIndent = "   ";

    /// <summary>
    /// A descrição cacheada só é reaproveitada por até 1 dia -- depois
    /// disso a página busca de novo sozinha (silenciosamente) na próxima
    /// vez que for aberta. Equilíbrio entre "não bater na Steam toda vez
    /// que o app abre" e "eventualmente se auto-corrigir" (ex.: um jogo
    /// ganhou tradução nova, ou a resposta anterior veio incompleta).
    /// </summary>
    private static readonly TimeSpan DescriptionCacheLifetime = TimeSpan.FromDays(1);

    private readonly ICampaignRepository _campaignRepository;
    private readonly IGameRepository _gameRepository;
    private readonly IScreenshotRepository _screenshotRepository;
    private readonly ISteamDescriptionService _descriptionService;

    /// <summary>Guardados só pra poder cancelar as inscrições em Dispose() — sem isso, cada página de jogo aberta ficaria presa na memória (referenciada por Loc.Instance.LanguageChanged, ou pelo GameViewModel de longa duração no caso do PropertyChanged) pra sempre.</summary>
    private readonly EventHandler _languageChangedHandler;
    private readonly System.ComponentModel.PropertyChangedEventHandler _gamePropertyChangedHandler;

    private readonly TagCatalog _tagCatalog;
    public TagCatalog TagCatalog => _tagCatalog;

    /// <summary>Guardado pra cancelar a inscrição em Dispose() -- o TagCatalog vive o app inteiro, esta página não.</summary>
    private readonly EventHandler _tagsChangedHandler;

    /// <summary>Campanha em andamento (EndedAt nulo) do jogo, ou a última concluída — nulo se nunca começou nenhuma.</summary>
    private CampaignRun? _currentCampaign;

    /// <summary>
    /// Disparado depois de qualquer mudança no estado da campanha (começo,
    /// conclusão ou reset) — o Calendário escuta isso (via MainViewModel)
    /// pra recarregar os marcadores de dia/mês, já que ele não sabe nada
    /// sobre esta página por design (ver ShellViewModel).
    /// </summary>
    public event EventHandler? CampaignChanged;

    public GameViewModel Game { get; }

    public RelayCommand LaunchCommand { get; }
    public RelayCommand ToggleUninstalledCommand { get; }
    public RelayCommand BackCommand { get; }
    public RelayCommand RefreshDescriptionCommand { get; }
    public RelayCommand ToggleAutoScreenshotCommand { get; }
    public RelayCommand DismissAutoScreenshotStaleWarningCommand { get; }

    /// <summary>Comandos do visualizador em tela cheia das screenshots -- mesma ideia da galeria de Memórias (ver MemoriesViewModel), só que restrito às screenshots deste jogo.</summary>
    public RelayCommand<ScreenshotThumbnailViewModel> OpenScreenshotViewerCommand { get; }
    public RelayCommand CloseScreenshotViewerCommand { get; }
    public RelayCommand PreviousScreenshotCommand { get; }
    public RelayCommand NextScreenshotCommand { get; }

    private ScreenshotThumbnailViewModel? _selectedScreenshot;
    public ScreenshotThumbnailViewModel? SelectedScreenshot
    {
        get => _selectedScreenshot;
        private set
        {
            // Solta a full-res da foto que está deixando de ser exibida
            // ANTES de trocar -- ponto único por onde a foto aberta no
            // visualizador muda (seta, trocar de foto, fechar), então
            // cobre os três casos sem precisar duplicar em cada um (ver
            // ScreenshotThumbnailViewModel.UnloadFullImage).
            if (!ReferenceEquals(_selectedScreenshot, value))
                _selectedScreenshot?.UnloadFullImage();

            SetField(ref _selectedScreenshot, value);
            RaisePropertyChanged(nameof(IsScreenshotViewerOpen));
            RaisePropertyChanged(nameof(CanGoToPreviousScreenshot));
            RaisePropertyChanged(nameof(CanGoToNextScreenshot));
            RaisePropertyChanged(nameof(ViewerCurrent));
            RaisePropertyChanged(nameof(ViewerCounterText));
            RaisePropertyChanged(nameof(CanViewerGoPrevious));
            RaisePropertyChanged(nameof(CanViewerGoNext));
        }
    }

    // ---- Contrato do ScreenshotViewer (controle compartilhado por Memórias, Calendário e página do jogo) ----
    public System.Collections.IEnumerable ViewerItems => Screenshots;

    /// <summary>A foto aberta; o setter existe pra faixa de miniaturas (clicar numa miniatura troca a foto).</summary>
    public object? ViewerCurrent
    {
        get => SelectedScreenshot;
        set
        {
            if (value is ScreenshotThumbnailViewModel thumbnail)
                SelectedScreenshot = thumbnail;
        }
    }

    public string ViewerGameName => Game.Name;
    public string ViewerCounterText
    {
        get
        {
            var index = SelectedScreenshot is null ? -1 : IndexOfScreenshot(SelectedScreenshot);
            return index < 0 ? string.Empty : $"{index + 1} / {Screenshots.Count}";
        }
    }

    public RelayCommand ViewerCloseCommand => CloseScreenshotViewerCommand;
    public RelayCommand ViewerPreviousCommand => PreviousScreenshotCommand;
    public RelayCommand ViewerNextCommand => NextScreenshotCommand;
    public bool CanViewerGoPrevious => CanGoToPreviousScreenshot;
    public bool CanViewerGoNext => CanGoToNextScreenshot;

    /// <summary>Quais screenshots um clique direito atinge: todas as marcadas (Ctrl+clique) se a clicada faz parte da seleção; senão só a clicada.</summary>
    public IReadOnlyList<Guid> GetTagTargets(ScreenshotThumbnailViewModel clicked)
    {
        var selected = Screenshots.Where(s => s.IsSelected).ToList();
        var targets = clicked.IsSelected && selected.Count > 0 ? selected : new List<ScreenshotThumbnailViewModel> { clicked };
        return targets.Select(s => s.ScreenshotId).ToList();
    }

    public bool IsScreenshotViewerOpen => SelectedScreenshot is not null;
    public bool CanGoToPreviousScreenshot => SelectedScreenshot is not null && IndexOfScreenshot(SelectedScreenshot) > 0;
    public bool CanGoToNextScreenshot => SelectedScreenshot is not null && IndexOfScreenshot(SelectedScreenshot) < Screenshots.Count - 1;

    /// <summary>Texto explicando por que a captura automática está desativada -- vazio quando está ativada (ver Game.AutoScreenshotDisabledReason).</summary>
    public string AutoScreenshotStatusText => Game.AutoScreenshotEnabled
        ? Loc.Instance["Detail_AutoScreenshotEnabledStatus"]
        : Loc.Instance[Game.Game.AutoScreenshotDisabledReason == "Manual"
            ? "Detail_AutoScreenshotDisabledManual"
            : "Detail_AutoScreenshotDisabledNoWindow"];

    /// <summary>ObservableCollection (não IReadOnlyList) pra DeleteScreenshot poder remover um item e a fileira de miniaturas refletir na hora, sem recarregar a página inteira.</summary>
    public ObservableCollection<ScreenshotThumbnailViewModel> Screenshots { get; }
    public bool HasScreenshots => Screenshots.Count > 0;

    public string PlatformLabel => Loc.Instance.Format("Detail_PlatformFormat", Game.Platform);

    /// <summary>Texto do botão de status da página: o status atual, ou o convite "Definir status" quando não há nenhum.</summary>
    public string StatusPillText => Game.HasStatus ? Game.StatusLabel : Loc.Instance["Detail_SetStatus"];

    private readonly Action<GameStatus> _setStatus;
    private IReadOnlyList<GameStatusItem> _statusOptions;

    /// <summary>Opções dos chips de status da página (a primeira, "sem status", limpa) -- refeitas na troca de idioma, pra os rótulos acompanharem.</summary>
    public IReadOnlyList<GameStatusItem> StatusOptions
    {
        get => _statusOptions;
        private set => SetField(ref _statusOptions, value);
    }

    /// <summary>
    /// Status atual do jogo como item da lista. O setter é só um
    /// repasse pro MainViewModel (que grava e atualiza o mesmo
    /// GameViewModel); quando o status muda por fora (ex.: pelo menu de
    /// contexto da grade), _gamePropertyChangedHandler avisa a lista.
    /// Ignora nulo: o ListBox empurra nulo quando a lista de opções é
    /// trocada (idioma), e isso não é uma escolha do usuário.
    /// </summary>
    public GameStatusItem? SelectedStatus
    {
        get => StatusOptions.FirstOrDefault(o => o.Status == Game.Status);
        set
        {
            if (value is not null)
                _setStatus(value.Status);
        }
    }

    /// <summary>
    /// Texto do botão que liga/desliga "modo desinstalado" -- substitui o
    /// antigo botão "Remover" nesta página (remover de verdade só fica
    /// acessível pelo menu de contexto da biblioteca agora, mais crítico
    /// e com confirmação; ver LibraryView). Atualizado via
    /// _gamePropertyChangedHandler sempre que Game.IsUninstalled muda por
    /// fora (ver MainViewModel.ToggleUninstalled).
    /// </summary>
    private System.Windows.Media.ImageSource? _heroImage;

    /// <summary>
    /// Hero (banner largo da SteamGridDB/Steam) do fundo da página, quando já
    /// chegou; sem ele, o fundo usa a capa borrada. É buscado em segundo plano ao abrir a página
    /// (cacheado em disco) e troca o fundo quando fica pronto.
    /// </summary>
    public System.Windows.Media.ImageSource? HeroImage => _heroImage;
    public bool HasHero => _heroImage is not null;

    private double _heroOpacity = 0.9;

    /// <summary>
    /// Opacidade do hero, calculada da claridade média da imagem (ver MeasureBrightness):
    /// banner escuro fica forte (0.9), banner claro é escurecido (até 0.4) pra o texto por
    /// cima continuar legível. O fundo da janela é escuro, então menos opacidade = mais escuro.
    /// </summary>
    public double HeroOpacity => _heroOpacity;

    public bool HasNoHero => _heroImage is null;

    private System.Windows.Media.ImageSource? _detailCover;

    /// <summary>
    /// Capa grande da página do jogo (o card da biblioteca guarda só uma versão reduzida, ver GameViewModel.CardCoverWidth).
    /// Começa com a do card e troca pela grande quando termina de carregar; some da memória junto com a página.
    /// </summary>
    public System.Windows.Media.ImageSource? DetailCover => _detailCover;

    private async Task LoadDetailCoverAsync()
    {
        var path = Game.Game.CoverImagePath;
        var large = await Task.Run(() => GameViewModel.LoadCover(path, 900));
        if (large is null)
            return;

        _detailCover = large;
        RaisePropertyChanged(nameof(DetailCover));
    }

    private System.Windows.Media.ImageSource? _backdropCover;

    /// <summary>A capa já desfocada (cacheada em disco, ver BackdropLoader), usada como fundo quando o jogo não tem hero.</summary>
    public System.Windows.Media.ImageSource? BackdropCover => _backdropCover;

    private async Task LoadBlurredCoverAsync()
    {
        var cover = await Task.Run(() => BackdropLoader.LoadBlurredCover(Game.Game.CoverImagePath));
        _backdropCover = cover;
        RaisePropertyChanged(nameof(BackdropCover));
    }

    private async Task LoadBackdropAsync(Func<Game, Task<string?>> findHero)
    {
        var path = await findHero(Game.Game);
        if (path is null || !File.Exists(path))
            return;

        // Decodificar, analisar e desfocar (só na primeira vez; depois vem do cache) sai da thread da interface.
        var hero = await Task.Run(() => BackdropLoader.LoadHero(path));
        if (hero is null)
            return; // Arquivo corrompido: fica com a capa de fundo.

        _heroOpacity = hero.Opacity;
        _heroImage = hero.Image;
        RaisePropertyChanged(nameof(HeroOpacity));
        RaisePropertyChanged(nameof(HeroImage));
        RaisePropertyChanged(nameof(HasHero));
        RaisePropertyChanged(nameof(HasNoHero));
    }

    private readonly Action _toggleFavorite;
    private readonly Action _toggleHidden;
    private readonly Action _toggleUninstalled;

    // Interruptores do popup de opções: o getter lê o jogo, o setter só dispara a ação
    // (que muda o jogo e avisa de volta pelo PropertyChanged do GameViewModel).
    public bool IsFavorite
    {
        get => Game.IsFavorite;
        set { if (value != Game.IsFavorite) _toggleFavorite(); }
    }

    public bool IsHidden
    {
        get => Game.IsHidden;
        set { if (value != Game.IsHidden) _toggleHidden(); }
    }

    public bool IsUninstalled
    {
        get => Game.IsUninstalled;
        set { if (value != Game.IsUninstalled) _toggleUninstalled(); }
    }

    public bool AutoScreenshotsOn
    {
        get => Game.AutoScreenshotEnabled;
        set { if (value != Game.AutoScreenshotEnabled) ToggleAutoScreenshot(); }
    }

    public string ToggleUninstalledButtonText => Loc.Instance[Game.IsUninstalled
        ? "Detail_DeactivateUninstalledMode"
        : "Detail_ActivateUninstalledMode"];

    private string _playtimeLabel = string.Empty;
    /// <summary>
    /// Formatado aqui (não com StringFormat fixo no XAML) pra poder trocar
    /// de idioma sozinho -- por isso também precisa ficar de olho em
    /// Game.TotalPlaytimeFormatted (ver construtor), que muda ao vivo se
    /// uma sessão terminar com a página do jogo ainda aberta.
    /// </summary>
    public string PlaytimeLabel
    {
        get => _playtimeLabel;
        private set => SetField(ref _playtimeLabel, value);
    }

    private string? _description;
    public string? Description
    {
        get => _description;
        private set
        {
            SetField(ref _description, value);
            RaisePropertyChanged(nameof(HasDescription));
        }
    }

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    private bool _isRefreshingDescription;
    public bool IsRefreshingDescription
    {
        get => _isRefreshingDescription;
        private set => SetField(ref _isRefreshingDescription, value);
    }

    private CampaignState _campaignState;
    public CampaignState CampaignState
    {
        get => _campaignState;
        private set
        {
            SetField(ref _campaignState, value);
            RaisePropertyChanged(nameof(CampaignButtonText));
            RaisePropertyChanged(nameof(HasCampaignDates));
            RaisePropertyChanged(nameof(IsCampaignCompleted));
        }
    }

    public string CampaignButtonText => CampaignState switch
    {
        CampaignState.InProgress => Loc.Instance["Detail_CampaignComplete"],
        CampaignState.Completed => Loc.Instance["Detail_CampaignCompletedReset"],
        _ => Loc.Instance["Detail_CampaignStart"],
    };

    /// <summary>Mostra o bloco de datas (início/fim) sempre que já existe alguma campanha registrada, em andamento ou não.</summary>
    public bool HasCampaignDates => CampaignState != CampaignState.NotStarted;
    public bool IsCampaignCompleted => CampaignState == CampaignState.Completed;

    private string _campaignStartedAtFormatted = string.Empty;
    public string CampaignStartedAtFormatted
    {
        get => _campaignStartedAtFormatted;
        private set
        {
            SetField(ref _campaignStartedAtFormatted, value);
            RaisePropertyChanged(nameof(CampaignStartedAtLabel));
        }
    }

    /// <summary>Texto pronto ("Início da campanha: 14 de agosto de 2026") — evita StringFormat fixo em XAML, que não pode trocar de idioma sozinho.</summary>
    public string CampaignStartedAtLabel => Loc.Instance.Format("Detail_CampaignStartedAtFormat", CampaignStartedAtFormatted);

    private string _campaignEndedAtFormatted = string.Empty;
    public string CampaignEndedAtFormatted
    {
        get => _campaignEndedAtFormatted;
        private set
        {
            SetField(ref _campaignEndedAtFormatted, value);
            RaisePropertyChanged(nameof(CampaignEndedAtLabel));
        }
    }

    public string CampaignEndedAtLabel => Loc.Instance.Format("Detail_CampaignEndedAtFormat", CampaignEndedAtFormatted);

    private string _campaignPlaytimeFormatted = string.Empty;
    public string CampaignPlaytimeFormatted
    {
        get => _campaignPlaytimeFormatted;
        private set
        {
            SetField(ref _campaignPlaytimeFormatted, value);
            RaisePropertyChanged(nameof(CampaignPlaytimeLabel));
        }
    }

    public string CampaignPlaytimeLabel => Loc.Instance.Format("Detail_CampaignPlaytimeFormat", CampaignPlaytimeFormatted);

    public GameDetailViewModel(
        GameViewModel game,
        IScreenshotRepository screenshotRepository,
        ISteamDescriptionService descriptionService,
        ICampaignRepository campaignRepository,
        IGameRepository gameRepository,
        TagCatalog tagCatalog,
        Action launch,
        Action toggleUninstalled,
        Action toggleFavorite,
        Func<Game, Task<string?>>? findHero,
        Action toggleHidden,
        Action<GameStatus> setStatus,
        Action back)
    {
        Game = game;
        _campaignRepository = campaignRepository;
        _gameRepository = gameRepository;
        _screenshotRepository = screenshotRepository;
        _descriptionService = descriptionService;

        PlaytimeLabel = Loc.Instance.Format("Detail_PlaytimeFormat", game.TotalPlaytimeFormatted);
        _gamePropertyChangedHandler = (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(GameViewModel.IsFavorite): RaisePropertyChanged(nameof(IsFavorite)); break;
                case nameof(GameViewModel.IsHidden): RaisePropertyChanged(nameof(IsHidden)); break;
                case nameof(GameViewModel.IsUninstalled): RaisePropertyChanged(nameof(IsUninstalled)); break;
                case nameof(GameViewModel.AutoScreenshotEnabled): RaisePropertyChanged(nameof(AutoScreenshotsOn)); break;
            }

            if (e.PropertyName == nameof(GameViewModel.TotalPlaytimeFormatted))
                PlaytimeLabel = Loc.Instance.Format("Detail_PlaytimeFormat", Game.TotalPlaytimeFormatted);
            else if (e.PropertyName is nameof(GameViewModel.AutoScreenshotEnabled) or nameof(GameViewModel.AutoScreenshotDisabledReason) or nameof(GameViewModel.AutoScreenshotStaleWarning))
                RaisePropertyChanged(nameof(AutoScreenshotStatusText));
            else if (e.PropertyName == nameof(GameViewModel.IsUninstalled))
                RaisePropertyChanged(nameof(ToggleUninstalledButtonText));
            else if (e.PropertyName == nameof(GameViewModel.Status))
            {
                RaisePropertyChanged(nameof(StatusPillText));
                RaisePropertyChanged(nameof(SelectedStatus));
            }
        };
        Game.PropertyChanged += _gamePropertyChangedHandler;

        _tagCatalog = tagCatalog;
        _tagsChangedHandler = (_, _) =>
        {
            foreach (var screenshot in Screenshots)
                _tagCatalog.ApplyTo(screenshot.ScreenshotId, screenshot.Tags);
        };
        _tagCatalog.Changed += _tagsChangedHandler;

        // A checagem de órfãos (arquivo apagado manualmente do disco) fica
        // pra depois, em background (ver CleanupOrphanScreenshotsAsync) --
        // rodar File.Exists síncrono pra cada screenshot aqui (um jogo com
        // uma campanha longa pode ter centenas) travava a UI por um
        // instante toda vez que a página abria, mesmo com as miniaturas
        // já cacheadas.
        var allScreenshots = screenshotRepository.GetByGame(game.Game.Id);

        // A fileira usa WrapPanel (não virtualiza) -- popular tudo de uma
        // vez força o WPF a montar/organizar centenas de elementos visuais
        // numa única passada síncrona, travando a UI (ver
        // ObservableCollectionBatcher). Adicionar em lotes deixa a fileira
        // crescer visivelmente em vez de congelar até o fim.
        Screenshots = new ObservableCollection<ScreenshotThumbnailViewModel>();
        var thumbnailViewModels = allScreenshots.Select(s =>
        {
            var thumbnail = new ScreenshotThumbnailViewModel(s);
            tagCatalog.ApplyTo(thumbnail.ScreenshotId, thumbnail.Tags);
            thumbnail.FavoriteToggleRequested += (_, _) => ToggleScreenshotFavorite(thumbnail);
            return thumbnail;
        }).ToList();
        _ = ObservableCollectionBatcher.AddRangeStaggered(Screenshots, thumbnailViewModels);

        _ = CleanupOrphanScreenshotsAsync(allScreenshots);

        LaunchCommand = new RelayCommand(launch);
        ToggleUninstalledCommand = new RelayCommand(toggleUninstalled);
        _setStatus = setStatus;
        _toggleFavorite = toggleFavorite;
        _detailCover = game.CoverImage;
        _ = LoadDetailCoverAsync();
        _ = LoadBlurredCoverAsync();
        if (findHero is not null)
            _ = LoadBackdropAsync(findHero);
        _toggleHidden = toggleHidden;
        _toggleUninstalled = toggleUninstalled;
        _statusOptions = GameStatusDisplay.BuildOptions();
        BackCommand = new RelayCommand(back);
        RefreshDescriptionCommand = new RelayCommand(() => _ = FetchAndSaveDescriptionAsync());
        ToggleAutoScreenshotCommand = new RelayCommand(ToggleAutoScreenshot);
        DismissAutoScreenshotStaleWarningCommand = new RelayCommand(DismissAutoScreenshotStaleWarning);
        OpenScreenshotViewerCommand = new RelayCommand<ScreenshotThumbnailViewModel>(s => SelectedScreenshot = s);
        CloseScreenshotViewerCommand = new RelayCommand(() => SelectedScreenshot = null);
        PreviousScreenshotCommand = new RelayCommand(() => NavigateScreenshot(-1));
        NextScreenshotCommand = new RelayCommand(() => NavigateScreenshot(1));

        // Cacheada localmente desde a primeira busca (ver
        // Game.DescriptionFetchedAt): se já foi buscada há menos de 1 dia
        // NO IDIOMA ATUAL DO APP (mesmo que o resultado tenha sido "nada
        // encontrado"), usa o valor salvo sem bater na Steam de novo.
        // Passado esse prazo -- ou se o idioma do app mudou desde a última
        // busca -- busca de novo sozinha (silenciosa): o usuário não
        // precisa lembrar de clicar em "Atualizar" pra eventualmente pegar
        // uma tradução nova, corrigir uma resposta ruim de antes, ou ver a
        // descrição no idioma que acabou de escolher nas Configurações.
        var isCacheFresh = game.Game.DescriptionFetchedAt is { } fetchedAt
            && DateTime.UtcNow - fetchedAt < DescriptionCacheLifetime
            && game.Game.DescriptionLanguage == Loc.Instance.SteamLanguageCode;

        if (isCacheFresh)
            Description = FormatForDisplay(game.Game.Description);
        else
            _ = FetchAndSaveDescriptionAsync();

        LoadCampaignState();

        // Enquanto essa página estiver aberta, uma troca de idioma nas
        // Configurações precisa: rebuscar a descrição (idioma mudou),
        // reformatar as datas de campanha (nome do mês) e retraduzir o
        // texto do botão de campanha.
        _languageChangedHandler = (_, _) =>
        {
            _ = FetchAndSaveDescriptionAsync();
            LoadCampaignState();
            RaisePropertyChanged(nameof(CampaignButtonText));
            RaisePropertyChanged(nameof(PlatformLabel));
            PlaytimeLabel = Loc.Instance.Format("Detail_PlaytimeFormat", Game.TotalPlaytimeFormatted);
            StatusOptions = GameStatusDisplay.BuildOptions();
            RaisePropertyChanged(nameof(SelectedStatus));
            RaisePropertyChanged(nameof(StatusPillText));
        };
        Loc.Instance.LanguageChanged += _languageChangedHandler;
    }

    /// <summary>Chamado ao sair da página de detalhes (ver MainViewModel.CloseGameDetail/ShowGameDetail) — sem isso, essa instância ficaria presa na memória pra sempre.</summary>
    public void Dispose()
    {
        Loc.Instance.LanguageChanged -= _languageChangedHandler;
        Game.PropertyChanged -= _gamePropertyChangedHandler;
        _tagCatalog.Changed -= _tagsChangedHandler;
    }

    /// <summary>Busca a descrição na Steam (no idioma atual do app), salva no banco (mesmo se não achar nada — isso também é cacheado) e atualiza a exibição.</summary>
    private async Task FetchAndSaveDescriptionAsync()
    {
        IsRefreshingDescription = true;
        try
        {
            var languageCode = Loc.Instance.SteamLanguageCode;
            var descriptionTask = Game.Game.Platform == CorePlatform.Steam
                ? _descriptionService.GetDescriptionAsync(Game.Game.PlatformGameId, languageCode)
                : _descriptionService.SearchDescriptionByNameAsync(Game.Game.Name, languageCode);
            var description = await descriptionTask;

            var fetchedAt = DateTime.UtcNow;
            Game.Game.Description = description;
            Game.Game.DescriptionFetchedAt = fetchedAt;
            Game.Game.DescriptionLanguage = languageCode;
            _gameRepository.SaveDescription(Game.Game.Id, description, languageCode, fetchedAt);

            Description = FormatForDisplay(description);
        }
        finally
        {
            IsRefreshingDescription = false;
        }
    }

    // TextBlock preserva espaços quando o texto vem de binding (só o XAML
    // literal é que é aparado), então dá pra simular um recuo de parágrafo
    // assim, sem precisar de FlowDocument.
    private static string? FormatForDisplay(string? description) =>
        string.IsNullOrWhiteSpace(description) ? description : ParagraphIndent + description;

    private void LoadCampaignState()
    {
        var active = _campaignRepository.GetActiveByGame(Game.Game.Id);
        _currentCampaign = active ?? _campaignRepository.GetByGame(Game.Game.Id).FirstOrDefault(r => r.IsCompleted);

        CampaignState = active is not null
            ? CampaignState.InProgress
            : _currentCampaign is not null
                ? CampaignState.Completed
                : CampaignState.NotStarted;

        CampaignStartedAtFormatted = _currentCampaign is not null ? FormatDate(_currentCampaign.StartedAt) : string.Empty;
        CampaignEndedAtFormatted = _currentCampaign?.EndedAt is { } endedAt ? FormatDate(endedAt) : string.Empty;
        CampaignPlaytimeFormatted = _currentCampaign?.CampaignPlaytime is { } duration ? CalendarViewModel.FormatDuration(duration) : string.Empty;
    }

    private static string FormatDate(DateTime utcDate)
    {
        var culture = Loc.Instance.Culture;
        var pattern = Loc.Instance.Language == AppLanguage.En ? "MMMM d, yyyy" : "dd 'de' MMMM 'de' yyyy";
        return utcDate.ToLocalTime().ToString(pattern, culture);
    }

    /// <summary>Registra o início de uma nova campanha, guardando o tempo total já jogado até agora como ponto de partida.</summary>
    public void StartCampaign()
    {
        var run = new CampaignRun { GameId = Game.Game.Id, PlaytimeAtStart = Game.TotalPlaytime };
        _campaignRepository.Add(run);
        LoadCampaignState();
        CampaignChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Marca a campanha em andamento como concluída — a confirmação com o
    /// usuário é responsabilidade da UI (code-behind), antes de chamar
    /// este método.
    /// </summary>
    public void CompleteCampaign()
    {
        if (_currentCampaign is not { IsCompleted: false } run)
            return;

        run.EndedAt = DateTime.UtcNow;
        run.PlaytimeAtEnd = Game.TotalPlaytime;
        _campaignRepository.Update(run);
        LoadCampaignState();
        CampaignChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// "Reseta" a contagem pra permitir uma nova campanha — diferente do
    /// que se poderia imaginar, a campanha concluída anterior NÃO fica
    /// guardada: TODO o histórico de campanhas desse jogo é apagado (não só
    /// a mais recente — senão uma campanha antiga, de antes de um reset já
    /// ter acontecido, ficaria órfã no banco pra sempre), então deixa de
    /// contar nas estatísticas de "jogos zerados" e some dos marcadores
    /// 🚩/🏆 do calendário. A confirmação com o usuário é responsabilidade
    /// da UI (code-behind), antes de chamar este método.
    /// </summary>
    public void ResetCampaign()
    {
        _campaignRepository.DeleteByGame(Game.Game.Id);
        _currentCampaign = null;
        CampaignState = CampaignState.NotStarted;
        CampaignStartedAtFormatted = string.Empty;
        CampaignEndedAtFormatted = string.Empty;
        CampaignPlaytimeFormatted = string.Empty;
        CampaignChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Liga/desliga a captura automática deste jogo pela página de
    /// detalhes -- diferente de uma desativação sozinha pelo scheduler
    /// (motivo "NoWindow"), essa fica marcada como "Manual". Reativar
    /// também limpa o aviso de frame travado (ver AutoScreenshotStaleWarning):
    /// o usuário está decidindo de novo, não faz sentido o aviso antigo
    /// continuar pendurado.
    /// </summary>
    private void ToggleAutoScreenshot()
    {
        var enable = !Game.Game.AutoScreenshotEnabled;
        Game.Game.AutoScreenshotEnabled = enable;
        Game.Game.AutoScreenshotDisabledReason = enable ? null : "Manual";
        _gameRepository.SetAutoScreenshotEnabled(Game.Game.Id, enable, enable ? null : "Manual");

        if (enable && Game.Game.AutoScreenshotStaleWarning)
        {
            Game.Game.AutoScreenshotStaleWarning = false;
            _gameRepository.SetAutoScreenshotStaleWarning(Game.Game.Id, warning: false);
        }

        Game.RefreshAutoScreenshotState();
    }

    /// <summary>Descarta o aviso de "frame possivelmente travado" sem mexer em AutoScreenshotEnabled -- a captura automática continua tentando normalmente.</summary>
    private void DismissAutoScreenshotStaleWarning()
    {
        if (!Game.Game.AutoScreenshotStaleWarning)
            return;

        Game.Game.AutoScreenshotStaleWarning = false;
        _gameRepository.SetAutoScreenshotStaleWarning(Game.Game.Id, warning: false);
        Game.RefreshAutoScreenshotState();
    }

    private int IndexOfScreenshot(ScreenshotThumbnailViewModel screenshot)
    {
        for (var i = 0; i < Screenshots.Count; i++)
        {
            if (ReferenceEquals(Screenshots[i], screenshot))
                return i;
        }
        return -1;
    }

    private void NavigateScreenshot(int direction)
    {
        if (SelectedScreenshot is null)
            return;

        var index = IndexOfScreenshot(SelectedScreenshot);
        var newIndex = index + direction;
        if (index >= 0 && newIndex >= 0 && newIndex < Screenshots.Count)
            SelectedScreenshot = Screenshots[newIndex];
    }

    /// <summary>
    /// Persiste a legenda (ou remove, se null/vazio) e atualiza a miniatura
    /// no lugar -- sem recarregar a lista inteira, pra não perder o estado
    /// do visualizador se estiver aberto nessa mesma foto.
    /// </summary>
    public void SetScreenshotCaption(ScreenshotThumbnailViewModel screenshot, string? caption)
    {
        _screenshotRepository.SetCaption(screenshot.ScreenshotId, caption);
        screenshot.Caption = caption;
    }

    /// <summary>Estrela / menu de contexto: vale pra todas as marcadas (Ctrl+clique) se a clicada faz parte da seleção; o novo valor é o oposto do da clicada.</summary>
    public void ToggleScreenshotFavorite(ScreenshotThumbnailViewModel clicked)
    {
        var favorite = !clicked.IsFavorite;
        var selected = Screenshots.Where(s => s.IsSelected).ToList();
        var targets = clicked.IsSelected && selected.Count > 0 ? selected : new List<ScreenshotThumbnailViewModel> { clicked };

        _screenshotRepository.SetFavorite(targets.Select(s => s.ScreenshotId), favorite);
        foreach (var target in targets)
            target.IsFavorite = favorite;
    }

    /// <summary>
    /// Apaga o arquivo do disco (best-effort -- se já não existir ou der
    /// erro de I/O, segue removendo o registro mesmo assim, igual à
    /// limpeza de órfãos no construtor) e o registro do banco. Se a
    /// screenshot apagada era a que estava aberta no visualizador, avança
    /// pra próxima (ou a anterior, se era a última) em vez de simplesmente
    /// fechar -- deixa dar pra continuar revisando/limpando em sequência
    /// sem reabrir a cada uma. A confirmação com o usuário é
    /// responsabilidade da UI (code-behind), antes de chamar este método.
    /// </summary>
    public void DeleteScreenshot(ScreenshotThumbnailViewModel screenshot)
    {
        var wasSelected = ReferenceEquals(SelectedScreenshot, screenshot);
        var index = IndexOfScreenshot(screenshot);

        TryDeleteFile(screenshot.FilePath);
        _screenshotRepository.Delete(screenshot.ScreenshotId);
        _tagCatalog.ForgetScreenshots(new[] { screenshot.ScreenshotId });
        Screenshots.Remove(screenshot);
        RaisePropertyChanged(nameof(HasScreenshots));

        if (wasSelected)
        {
            SelectedScreenshot = Screenshots.Count == 0
                ? null
                : Screenshots[Math.Min(index, Screenshots.Count - 1)];
        }
    }

    /// <summary>
    /// Verifica em background se o arquivo de cada screenshot ainda
    /// existe no disco e remove da tela (e do banco) as que sumiram --
    /// separado do construtor de propósito, pra não bloquear a UI com
    /// dezenas/centenas de checagens de disco síncronas antes da página
    /// aparecer (ver construtor).
    /// </summary>
    private async Task CleanupOrphanScreenshotsAsync(IReadOnlyList<Screenshot> screenshots)
    {
        var orphanIds = await Task.Run(() => screenshots.Where(s => !File.Exists(s.FilePath)).Select(s => s.Id).ToHashSet());
        if (orphanIds.Count == 0)
            return;

        RunOnUiThread(() =>
        {
            foreach (var id in orphanIds)
            {
                _screenshotRepository.Delete(id);
                _tagCatalog.ForgetScreenshots(new[] { id });
            }

            foreach (var vm in Screenshots.Where(s => orphanIds.Contains(s.ScreenshotId)).ToList())
                Screenshots.Remove(vm);

            RaisePropertyChanged(nameof(HasScreenshots));
        });
    }

    /// <summary>
    /// Apaga todas as screenshots marcadas via Ctrl+clique (ver
    /// ScreenshotThumbnailViewModel.IsSelected) de uma vez -- chamado ao
    /// apertar Delete com pelo menos uma selecionada (ver LibraryView). A
    /// confirmação com o usuário é responsabilidade da UI (code-behind),
    /// antes de chamar este método.
    /// </summary>
    public void DeleteSelectedScreenshots()
    {
        foreach (var screenshot in Screenshots.Where(s => s.IsSelected).ToList())
            DeleteScreenshot(screenshot);
    }

    private static void TryDeleteFile(string filePath)
    {
        try
        {
            // Precisa vir ANTES de apagar o original: o nome do arquivo
            // cacheado é derivado da data de modificação dele (ver
            // ScreenshotThumbnailCache), então depois de apagado não daria
            // pra recalcular o mesmo nome e a miniatura ficaria órfã.
            if (File.Exists(filePath))
                ScreenshotThumbnailCache.Remove(ScreenshotThumbnailCache.GetDefaultCacheDirectory(), filePath);

            if (File.Exists(filePath))
                File.Delete(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLogger.LogException($"[GameDetailViewModel] Falha ao apagar arquivo '{filePath}'", ex);
        }
    }
}
