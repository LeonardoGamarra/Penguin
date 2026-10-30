using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Penguin.Infrastructure.Diagnostics;
using Penguin.Infrastructure.Screenshots;

namespace Penguin.App.ViewModels;

public class MainViewModel : ObservableObject
{
    /// <summary>
    /// Um jogo sem capa só é tentado de novo automaticamente (busca
    /// silenciosa, ao abrir o app/atualizar biblioteca) depois desse
    /// tempo desde a última tentativa -- evita bater na SteamGridDB/CDN
    /// toda vez à toa, mas sem deixar a falha "presa" pra sempre sem um
    /// clique manual em "Buscar capas faltando".
    /// </summary>
    private static readonly TimeSpan CoverArtRecheckInterval = TimeSpan.FromDays(1);

    private readonly IReadOnlyList<IPlatformScanner> _scanners;
    private readonly IReadOnlyDictionary<Platform, IGameLauncher> _launchersByPlatform;
    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly IProcessWatcher _processWatcher;
    private readonly IScreenshotRepository _screenshotRepository;
    private readonly ICampaignRepository _campaignRepository;
    private readonly GameScreenshotService _screenshotService;
    private readonly AutoScreenshotScheduler _autoScreenshotScheduler;
    private readonly ISteamDescriptionService _descriptionService;
    private readonly ICoverArtService _coverArtService;
    private readonly ICoverArtService _steamCdnCoverArtService;
    private readonly IHeroArtService? _heroArtService;
    private readonly IHistoryTransferService? _historyTransferService;
    private readonly ISteamPlaytimeImporter? _steamPlaytimeImporter;
    private readonly IAppSettingsStore _settingsStore;
    private readonly TagCatalog _tagCatalog;

    /// <summary>Catálogo de tags compartilhado -- a página do jogo e o menu de contexto das miniaturas dela usam o mesmo das outras telas.</summary>
    public TagCatalog TagCatalog => _tagCatalog;

    public ObservableCollection<GameViewModel> Games { get; } = new();

    /// <summary>
    /// View filtrada/ordenada sobre Games — é o que a grade da biblioteca
    /// deve exibir. Continua sendo a mesma coleção por baixo, então o
    /// código que atualiza um jogo específico (tempo jogado, status de
    /// execução) não precisa saber nada sobre filtro/ordenação.
    /// </summary>
    public ICollectionView GamesView { get; }

    public RelayCommand RefreshLibraryCommand { get; }
    public RelayCommand ClearFiltersCommand { get; }
    public RelayCommand<GameViewModel> LaunchGameCommand { get; }
    public RelayCommand<GameViewModel> OpenScreenshotsFolderCommand { get; }
    public RelayCommand<GameViewModel> ShowGameDetailCommand { get; }
    public RelayCommand SaveSteamGridDbApiKeyCommand { get; }
    public RelayCommand FetchMissingCoverArtCommand { get; }
    public RelayCommand<GameViewModel> ToggleHiddenCommand { get; }
    public RelayCommand<GameViewModel> ToggleUninstalledCommand { get; }
    public RelayCommand<GameViewModel> ToggleFavoriteCommand { get; }

    /// <summary>
    /// Repassado do GameDetailViewModel aberto no momento — o Calendário
    /// escuta isso (via ShellViewModel) pra recarregar seus marcadores de
    /// campanha, já que Biblioteca e Calendário não se conhecem por design.
    /// </summary>
    public event EventHandler? CampaignChanged;

    /// <summary>
    /// Disparado sempre que uma sessão de jogo termina e é persistida (ver
    /// OnGameStopped) — o Calendário escuta isso (via ShellViewModel) pra
    /// recarregar o período exibido, senão o tempo jogado só aparecia lá
    /// depois de reiniciar o app (a grade/estatísticas do Calendário só
    /// recarregam ao navegar ou selecionar algo, nunca sozinhas).
    /// </summary>
    public event EventHandler? PlaytimeChanged;

    /// <summary>Algum jogo começou a rodar (true) ou o último que rodava fechou (false) -- a janela usa isso pra se esconder durante o jogo (ver MainWindow).</summary>
    public event EventHandler<bool>? GameplayChanged;

    /// <summary>
    /// Pede uma notificação de verdade do Windows (não só a mensagem
    /// discreta da barra de status) -- disparado quando a captura
    /// automática de um jogo é desativada sozinha ou quando o aviso de
    /// frame travado é levantado (ver OnAutoScreenshotStateChanged).
    /// Quem realmente mostra a notificação é o code-behind da janela (ver
    /// MainWindow.xaml.cs), que é dono do ícone da bandeja -- o ViewModel
    /// não conhece NotifyIcon/WinForms.
    /// </summary>
    public event EventHandler<(string Title, string Message)>? NotificationRequested;

    private string _steamGridDbApiKey = string.Empty;
    public string SteamGridDbApiKey
    {
        get => _steamGridDbApiKey;
        set => SetField(ref _steamGridDbApiKey, value);
    }

    private GameDetailViewModel? _selectedGameDetail;
    public GameDetailViewModel? SelectedGameDetail
    {
        get => _selectedGameDetail;
        private set
        {
            SetField(ref _selectedGameDetail, value);
            RaisePropertyChanged(nameof(IsShowingDetail));
        }
    }

    public bool IsShowingDetail => SelectedGameDetail is not null;

    /// <summary>
    /// Opções de intervalo pro screenshot automático. A última ("5s
    /// (debug)") é só pra testar rápido sem esperar minutos -- fica
    /// sempre visível (não é escondida por trás de nenhuma flag), mas o
    /// rótulo já deixa claro que não é uma opção "de verdade" pro dia a
    /// dia.
    /// </summary>
    public IReadOnlyList<AutoScreenshotIntervalOption> AutoScreenshotIntervalOptions { get; } = new[]
    {
        new AutoScreenshotIntervalOption("5 min", TimeSpan.FromMinutes(5)),
        new AutoScreenshotIntervalOption("10 min", TimeSpan.FromMinutes(10)),
        new AutoScreenshotIntervalOption("15 min", TimeSpan.FromMinutes(15)),
        new AutoScreenshotIntervalOption("30 min", TimeSpan.FromMinutes(30)),
        new AutoScreenshotIntervalOption("60 min", TimeSpan.FromMinutes(60)),
        new AutoScreenshotIntervalOption("5s (debug)", TimeSpan.FromSeconds(5)),
    };

    // Reconstruídas a cada troca de idioma (ver ReloadLocalizedOptions) --
    // o Label de cada item vem do Loc, então não pode ser fixado uma vez
    // só no inicializador de campo.
    private IReadOnlyList<SortOptionItem> _sortOptions = null!;
    public IReadOnlyList<SortOptionItem> SortOptions
    {
        get => _sortOptions;
        private set => SetField(ref _sortOptions, value);
    }

    private IReadOnlyList<PlatformFilterItem> _platformFilterOptions = null!;
    public IReadOnlyList<PlatformFilterItem> PlatformFilterOptions
    {
        get => _platformFilterOptions;
        private set => SetField(ref _platformFilterOptions, value);
    }

    public IReadOnlyList<LanguageOption> LanguageOptions { get; } = new[]
    {
        new LanguageOption("Português (Brasil)", AppLanguage.PtBr),
        new LanguageOption("English (US)", AppLanguage.En),
    };

    private LanguageOption _selectedLanguageOption = null!;
    public LanguageOption SelectedLanguageOption
    {
        get => _selectedLanguageOption;
        set
        {
            if (_selectedLanguageOption == value) return;
            SetField(ref _selectedLanguageOption, value);

            Loc.Instance.Language = value.Value;
            var settings = _settingsStore.Load();
            settings.Language = Loc.ToSettingsCode(value.Value);
            _settingsStore.Save(settings);
        }
    }

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            SetField(ref _searchText, value);
            GamesView.Refresh();
        }
    }

    private PlatformFilterItem _selectedPlatformFilter = null!;
    public PlatformFilterItem SelectedPlatformFilter
    {
        get => _selectedPlatformFilter;
        set
        {
            if (value is null) return;
            SetField(ref _selectedPlatformFilter, value);
            NotifyFilterCountChanged();
            GamesView.Refresh();
        }
    }

    private bool _showHiddenGames;
    public bool ShowHiddenGames
    {
        get => _showHiddenGames;
        set
        {
            SetField(ref _showHiddenGames, value);
            NotifyFilterCountChanged();
            GamesView.Refresh();
        }
    }

    private bool _showUninstalledGames;
    public bool ShowUninstalledGames
    {
        get => _showUninstalledGames;
        set
        {
            SetField(ref _showUninstalledGames, value);
            NotifyFilterCountChanged();
            GamesView.Refresh();
        }
    }

    private IReadOnlyList<GameStatusFilterItem> _statusFilterOptions = null!;
    public IReadOnlyList<GameStatusFilterItem> StatusFilterOptions
    {
        get => _statusFilterOptions;
        private set => SetField(ref _statusFilterOptions, value);
    }

    private GameStatusFilterItem _selectedStatusFilter = null!;

    /// <summary>Filtro por status do jogo -- Value nulo é "Todos" (sem filtro). Esconde os jogos de outro status, como "só favoritos".</summary>
    public GameStatusFilterItem SelectedStatusFilter
    {
        get => _selectedStatusFilter;
        set
        {
            if (value is null) return;
            SetField(ref _selectedStatusFilter, value);
            NotifyFilterCountChanged();
            GamesView.Refresh();
        }
    }

    private bool _showOnlyFavorites;

    /// <summary>Filtro "só favoritos" -- ao contrário de ocultos/desinstalados (que ACRESCENTAM jogos à lista), este ESCONDE os que não são favoritos.</summary>
    public bool ShowOnlyFavorites
    {
        get => _showOnlyFavorites;
        set
        {
            SetField(ref _showOnlyFavorites, value);
            NotifyFilterCountChanged();
            GamesView.Refresh();
        }
    }

    /// <summary>
    /// Quantos filtros que realmente escondem jogos estão ligados --
    /// plataforma diferente de "Todas", mostrar ocultos, mostrar
    /// desinstalados. Ordenação e jogos por linha não contam (não filtram
    /// nada). Alimenta o selo do botão de filtros.
    /// </summary>
    public int ActiveFilterCount =>
        (SelectedPlatformFilter?.Value is not null ? 1 : 0)
        + (ShowHiddenGames ? 1 : 0)
        + (ShowUninstalledGames ? 1 : 0)
        + (ShowOnlyFavorites ? 1 : 0)
        + (SelectedStatusFilter?.Value is not null ? 1 : 0);

    public bool HasActiveFilters => ActiveFilterCount > 0;

    public string ActiveFilterSummary => ActiveFilterCount switch
    {
        0 => Loc.Instance["Filter_NoneActive"],
        1 => Loc.Instance["Filter_OneActive"],
        var count => Loc.Instance.Format("Filter_ManyActiveFormat", count),
    };

    private void NotifyFilterCountChanged()
    {
        RaisePropertyChanged(nameof(ActiveFilterCount));
        RaisePropertyChanged(nameof(HasActiveFilters));
        RaisePropertyChanged(nameof(ActiveFilterSummary));
    }

    /// <summary>Volta plataforma/ocultos/desinstalados/favoritos ao padrão -- não mexe na busca, na ordenação nem nos jogos por linha.</summary>
    private void ClearFilters()
    {
        SelectedPlatformFilter = PlatformFilterOptions[0];
        ShowHiddenGames = false;
        ShowUninstalledGames = false;
        ShowOnlyFavorites = false;
        SelectedStatusFilter = StatusFilterOptions[0];
    }

    private bool _isRefreshingLibrary;

    /// <summary>True enquanto a biblioteca está sendo reescaneada em segundo plano -- a setinha de atualizar gira.</summary>
    public bool IsRefreshingLibrary
    {
        get => _isRefreshingLibrary;
        private set => SetField(ref _isRefreshingLibrary, value);
    }

    private SortOptionItem _selectedSortOption = null!;
    public SortOptionItem SelectedSortOption
    {
        get => _selectedSortOption;
        set
        {
            if (value is null) return;
            SetField(ref _selectedSortOption, value);
            ApplySort();
            SaveLibraryViewSettings();
        }
    }

    private IReadOnlyList<GamesPerRowOption> _gamesPerRowOptions = null!;
    public IReadOnlyList<GamesPerRowOption> GamesPerRowOptions
    {
        get => _gamesPerRowOptions;
        private set => SetField(ref _gamesPerRowOptions, value);
    }

    private GamesPerRowOption _selectedGamesPerRow = null!;
    public GamesPerRowOption SelectedGamesPerRow
    {
        get => _selectedGamesPerRow;
        set
        {
            if (value is null) return;
            SetField(ref _selectedGamesPerRow, value);
            RecalculateTileWidth();
            SaveLibraryViewSettings();
        }
    }

    private double _tileWidth = 228;
    public double TileWidth
    {
        get => _tileWidth;
        private set => SetField(ref _tileWidth, value);
    }

    private double _libraryViewportWidth;

    /// <summary>Chamado pela LibraryView sempre que a área da grade muda de largura (janela redimensionada, maximizada, outra resolução) — a largura do card acompanha.</summary>
    public void UpdateLibraryViewportWidth(double width)
    {
        _libraryViewportWidth = width;
        RecalculateTileWidth();
    }

    private void RecalculateTileWidth() =>
        TileWidth = GamesPerRowOption.CalculateTileWidth(_libraryViewportWidth, SelectedGamesPerRow.Columns);

    private string _statusMessage = Loc.Instance["Status_Ready"];
    /// <summary>Última mensagem de status. Atribuir mostra a mensagem na pílula do rodapé por alguns segundos (como Info); use <see cref="SetStatus"/> pra marcar sucesso/aviso/erro.</summary>
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetStatus(value, StatusKind.Info);
    }

    /// <summary>A pílula de status do rodapé (resumo, mensagem, jogo abrindo ou rodando).</summary>
    public StatusPillViewModel Pill { get; }

    /// <summary>Define a mensagem e a mostra na pílula, com a cor do tipo (verde = feito, âmbar = atenção, vermelho = erro).</summary>
    public void SetStatus(string message, StatusKind kind)
    {
        SetStatusQuiet(message);
        Pill?.ShowMessage(message, kind);
    }

    /// <summary>Guarda a mensagem sem mostrá-la na pílula (a pílula já mostra o estado: jogo abrindo/rodando).</summary>
    private void SetStatusQuiet(string message) => SetField(ref _statusMessage, message, nameof(StatusMessage));

    /// <summary>Lida direto do assembly (Penguin.App.csproj &lt;Version&gt;) -- exibida no rodapé das Configurações, nunca precisa ser mantida em sincronia manualmente em dois lugares.</summary>
    /// <summary>"Penguin v0.3": a versão sem o ".0" final (0.3.0 aparece como 0.3; 0.3.1 continua 0.3.1).</summary>
    public string AppVersionDisplay
    {
        get
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            return $"Penguin v{(version is null ? "?" : version.Build > 0 ? version.ToString(3) : version.ToString(2))}";
        }
    }

    private bool _autoScreenshotEnabled;
    public bool AutoScreenshotEnabled
    {
        get => _autoScreenshotEnabled;
        set
        {
            SetField(ref _autoScreenshotEnabled, value);
            if (value)
            {
                _autoScreenshotScheduler.Start();
                StatusMessage = Loc.Instance.Format("Status_AutoScreenshotEnabledFormat", _selectedAutoScreenshotInterval.Label);
            }
            else
            {
                _autoScreenshotScheduler.Stop();
                StatusMessage = Loc.Instance["Status_AutoScreenshotDisabled"];
            }

            SaveAutoScreenshotSettings();
        }
    }

    private AutoScreenshotIntervalOption _selectedAutoScreenshotInterval = null!;
    public AutoScreenshotIntervalOption SelectedAutoScreenshotInterval
    {
        get => _selectedAutoScreenshotInterval;
        set
        {
            SetField(ref _selectedAutoScreenshotInterval, value);
            _autoScreenshotScheduler.SetInterval(value.Interval);
            SaveAutoScreenshotSettings();
        }
    }

    /// <summary>Persiste ligado/desligado + intervalo escolhido -- chamado pelos dois setters acima, sempre que qualquer um dos dois muda (inclusive durante a construção, ver o construtor).</summary>
    /// <summary>Persiste a ordenação e o "jogos por linha" escolhidos, pra a biblioteca abrir do jeito que o usuário deixou (só no setter público: a construção e a troca de idioma mexem nos campos direto).</summary>
    private void SaveLibraryViewSettings()
    {
        var settings = _settingsStore.Load();
        settings.LibrarySort = SelectedSortOption.Value.ToString();
        settings.GamesPerRow = SelectedGamesPerRow.Columns;
        _settingsStore.Save(settings);
    }

    private void SaveAutoScreenshotSettings()
    {
        var settings = _settingsStore.Load();
        settings.AutoScreenshotEnabled = AutoScreenshotEnabled;
        settings.AutoScreenshotIntervalSeconds = (int)SelectedAutoScreenshotInterval.Interval.TotalSeconds;
        _settingsStore.Save(settings);
    }

    private IReadOnlyList<ScreenshotCaptureModeOption> _screenshotCaptureModeOptions = null!;
    public IReadOnlyList<ScreenshotCaptureModeOption> ScreenshotCaptureModeOptions
    {
        get => _screenshotCaptureModeOptions;
        private set => SetField(ref _screenshotCaptureModeOptions, value);
    }

    /// <summary>Vale tanto pro atalho manual (F9) quanto pra captura automática -- os dois passam pelo mesmo GameScreenshotService (ver GameScreenshotService.CaptureMode).</summary>
    private ScreenshotCaptureModeOption _selectedScreenshotCaptureMode = null!;
    public ScreenshotCaptureModeOption SelectedScreenshotCaptureMode
    {
        get => _selectedScreenshotCaptureMode;
        set
        {
            SetField(ref _selectedScreenshotCaptureMode, value);
            _screenshotService.CaptureMode = value.Mode;

            var settings = _settingsStore.Load();
            settings.CaptureMode = value.Mode;
            _settingsStore.Save(settings);
        }
    }

    // ---- Disponibilidade do NVIDIA Overlay neste PC (ver NvidiaOverlayDetector) ----

    private NvidiaOverlayAvailability? _nvidiaAvailability;

    /// <summary>Verdadeiro quando há placa NVIDIA + o app da NVIDIA (o modo NVIDIA Overlay é selecionável).</summary>
    public bool NvidiaCanUse => _nvidiaAvailability?.CanUse ?? true;

    /// <summary>Linha de status embaixo do "Modo de captura": o que foi encontrado e, se não dá pra usar, por quê.</summary>
    public string NvidiaStatusText => _nvidiaAvailability switch
    {
        { Status: NvidiaOverlayStatus.NoNvidiaGpu } => Loc.Instance["Settings_NvidiaNoGpu"],
        { Status: NvidiaOverlayStatus.MissingNvidiaApp } => Loc.Instance["Settings_NvidiaNoApp"],
        { UsedBefore: true } => Loc.Instance["Settings_NvidiaAvailableUsed"],
        { } => Loc.Instance["Settings_NvidiaAvailableUnchecked"],
        _ => string.Empty,
    };

    /// <summary>
    /// Redetecta e atualiza o modo NVIDIA Overlay (desativa a opção quando não dá pra usar; se ela estava
    /// escolhida -- por exemplo, depois de restaurar um backup vindo de outro PC --, volta pro modo Padrão).
    /// Chamado na abertura do app e sempre que a tela de Configurações aparece.
    /// </summary>
    public void RefreshNvidiaAvailability()
    {
        _nvidiaAvailability = NvidiaOverlayDetector.Detect();
        ApplyNvidiaAvailabilityToOptions();

        // O modo em uso é a preferência salva, exceto NVIDIA Overlay num PC que não tem como usá-lo (por exemplo,
        // depois de restaurar um backup vindo de outro PC): aí captura em Padrão, mas SEM apagar a preferência
        // salva -- se a detecção mudar (instalou o app da NVIDIA), o modo escolhido volta sozinho.
        var preferred = _settingsStore.Load().CaptureMode ?? ScreenshotCaptureMode.Standard;
        var effective = preferred == ScreenshotCaptureMode.Nvidia && !NvidiaCanUse ? ScreenshotCaptureMode.Standard : preferred;
        _selectedScreenshotCaptureMode = ScreenshotCaptureModeOptions.First(o => o.Mode == effective);
        _screenshotService.CaptureMode = effective;
        RaisePropertyChanged(nameof(SelectedScreenshotCaptureMode));
    }

    private void ApplyNvidiaAvailabilityToOptions()
    {
        foreach (var option in ScreenshotCaptureModeOptions.Where(o => o.Mode == ScreenshotCaptureMode.Nvidia))
            option.IsAvailable = NvidiaCanUse;

        RaisePropertyChanged(nameof(NvidiaCanUse));
        RaisePropertyChanged(nameof(NvidiaStatusText));
    }

    /// <summary>Caminho efetivo onde as próximas screenshots são salvas -- reflete GameScreenshotService.ScreenshotsRootDirectory (ver ChangeScreenshotsDirectory).</summary>
    private string _screenshotsDirectory = null!;
    public string ScreenshotsDirectory
    {
        get => _screenshotsDirectory;
        private set => SetField(ref _screenshotsDirectory, value);
    }

    /// <summary>
    /// Troca a pasta raiz das screenshots. Se migrateExisting for true,
    /// também move os arquivos já salvos na pasta antiga pra nova
    /// (rodando em background -- pode ser bastante I/O pra bibliotecas
    /// grandes) e atualiza o caminho de cada uma no banco; a troca de
    /// ScreenshotsRootDirectory (pra onde vão as PRÓXIMAS capturas) só
    /// acontece depois da migração terminar, pra não ter uma janela onde
    /// uma captura nova tenta salvar num lugar ainda não preparado. Se
    /// for false, a troca é imediata e as screenshots antigas continuam
    /// intactas -- o caminho salvo no banco é absoluto, então continuam
    /// abrindo normalmente independente dessa configuração.
    /// </summary>
    public void ChangeScreenshotsDirectory(string newDirectory, bool migrateExisting)
    {
        if (!migrateExisting)
        {
            ApplyScreenshotsDirectory(newDirectory);
            StatusMessage = Loc.Instance["Status_ScreenshotsDirectoryChanged"];
            return;
        }

        var oldDirectory = _screenshotService.ScreenshotsRootDirectory;
        StatusMessage = Loc.Instance["Status_MovingScreenshots"];

        Task.Run(() =>
        {
            var result = ScreenshotFolderMigrator.MigrateAll(_screenshotRepository, oldDirectory, newDirectory);

            RunOnUiThread(() =>
            {
                ApplyScreenshotsDirectory(newDirectory);
                StatusMessage = result.FailedCount == 0
                    ? Loc.Instance.Format("Status_ScreenshotsMovedFormat", result.MovedCount)
                    : Loc.Instance.Format("Status_ScreenshotsMovedWithFailuresFormat", result.MovedCount, result.FailedCount);
            });
        });
    }

    private void ApplyScreenshotsDirectory(string newDirectory)
    {
        _screenshotService.ScreenshotsRootDirectory = newDirectory;
        ScreenshotsDirectory = newDirectory;

        var settings = _settingsStore.Load();
        settings.ScreenshotsDirectory = newDirectory;
        _settingsStore.Save(settings);
    }

    /// <summary>Tecla do atalho de screenshot manual -- MainWindow lê isto pra registrar o GlobalHotkey (ver ScreenshotShortcutChanged).</summary>
    public Key ScreenshotShortcutKey { get; private set; }

    /// <summary>Modificadores (Ctrl/Alt/Shift/Win) do atalho -- None é válido só quando ScreenshotShortcutKey é uma tecla de função (F1-F24), ver TrySetScreenshotShortcut.</summary>
    public ModifierKeys ScreenshotShortcutModifiers { get; private set; }

    private string _screenshotShortcutDisplay = string.Empty;
    /// <summary>Texto pronto pra exibir na UI (ex.: "F9", "Ctrl+F10") -- ver FormatShortcut.</summary>
    public string ScreenshotShortcutDisplay
    {
        get => _screenshotShortcutDisplay;
        private set => SetField(ref _screenshotShortcutDisplay, value);
    }

    private bool _isCapturingScreenshotShortcut;
    /// <summary>True enquanto o botão "Alterar atalho..." está esperando a próxima tecla ser pressionada -- ver SettingsView.OnChangeScreenshotShortcutClick.</summary>
    public bool IsCapturingScreenshotShortcut
    {
        get => _isCapturingScreenshotShortcut;
        private set => SetField(ref _isCapturingScreenshotShortcut, value);
    }

    /// <summary>Disparado depois que o atalho é trocado com sucesso -- MainWindow escuta pra reregistrar o GlobalHotkey com a nova combinação (ver MainWindow.RegisterScreenshotHotkey).</summary>
    public event EventHandler? ScreenshotShortcutChanged;

    public void BeginCaptureScreenshotShortcut() => IsCapturingScreenshotShortcut = true;

    public void CancelCaptureScreenshotShortcut() => IsCapturingScreenshotShortcut = false;

    /// <summary>
    /// Tenta trocar o atalho pra combinação capturada. Recusa combinações
    /// sem nenhum modificador (Ctrl/Alt/Shift/Win) que não sejam uma tecla
    /// de função -- um atalho global "nu" tipo só a tecla "A" sequestraria
    /// essa tecla no sistema inteiro sempre que o Penguin estiver aberto,
    /// atrapalhando digitação normal em qualquer outro programa. Retorna
    /// false nesse caso (mantém IsCapturingScreenshotShortcut ligado, pra
    /// o usuário tentar outra combinação sem precisar clicar de novo).
    /// </summary>
    public bool TrySetScreenshotShortcut(ModifierKeys modifiers, Key key)
    {
        var isFunctionKey = key is >= Key.F1 and <= Key.F24;
        if (modifiers == ModifierKeys.None && !isFunctionKey)
        {
            SetStatus(Loc.Instance["Status_ScreenshotShortcutNeedsModifier"], StatusKind.Warning);
            return false;
        }

        ScreenshotShortcutKey = key;
        ScreenshotShortcutModifiers = modifiers;
        ScreenshotShortcutDisplay = FormatShortcut(modifiers, key);
        IsCapturingScreenshotShortcut = false;

        var settings = _settingsStore.Load();
        settings.ScreenshotShortcutKey = key.ToString();
        settings.ScreenshotShortcutModifiers = (int)modifiers;
        _settingsStore.Save(settings);

        StatusMessage = Loc.Instance.Format("Status_ScreenshotShortcutChangedFormat", ScreenshotShortcutDisplay);
        ScreenshotShortcutChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private static string FormatShortcut(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }

    /// <summary>
    /// A fonte da verdade é o próprio registro do Windows (ver
    /// WindowsStartupManager), não um bool salvo em settings.json -- assim
    /// não tem como o app "achar" que está ligado enquanto o valor foi
    /// removido por fora (ex.: usuário mexeu no msconfig).
    /// </summary>
    private bool _startWithWindows = WindowsStartupManager.IsEnabled();
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            SetField(ref _startWithWindows, value);
            WindowsStartupManager.SetEnabled(value);
            StatusMessage = Loc.Instance[value ? "Status_StartWithWindowsEnabled" : "Status_StartWithWindowsDisabled"];
        }
    }

    public MainViewModel(
        IReadOnlyList<IPlatformScanner> scanners,
        IReadOnlyList<IGameLauncher> launchers,
        IGameRepository gameRepository,
        ISessionRepository sessionRepository,
        IProcessWatcher processWatcher,
        IScreenshotRepository screenshotRepository,
        ICampaignRepository campaignRepository,
        GameScreenshotService screenshotService,
        AutoScreenshotScheduler autoScreenshotScheduler,
        ISteamDescriptionService descriptionService,
        ICoverArtService coverArtService,
        ICoverArtService steamCdnCoverArtService,
        IAppSettingsStore settingsStore,
        TagCatalog tagCatalog,
        IHeroArtService? heroArtService = null,
        IHistoryTransferService? historyTransferService = null,
        ISteamPlaytimeImporter? steamPlaytimeImporter = null)
    {
        _steamPlaytimeImporter = steamPlaytimeImporter;
        _scanners = scanners;
        _launchersByPlatform = launchers.ToDictionary(l => l.Platform);
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;
        _processWatcher = processWatcher;
        _screenshotRepository = screenshotRepository;
        // Resumo: só os jogos "de verdade" da biblioteca (sem os ocultos nem os desinstalados), o mesmo número que a busca de jogos mostra.
        Pill = new StatusPillViewModel(() => (Games.Count(g => !g.IsHidden && !g.IsUninstalled), _screenshotRepository.Count()));
        _campaignRepository = campaignRepository;
        _screenshotService = screenshotService;
        _screenshotsDirectory = screenshotService.ScreenshotsRootDirectory;
        _autoScreenshotScheduler = autoScreenshotScheduler;
        _descriptionService = descriptionService;
        _coverArtService = coverArtService;
        _steamCdnCoverArtService = steamCdnCoverArtService;
        _heroArtService = heroArtService;
        _historyTransferService = historyTransferService;
        _settingsStore = settingsStore;
        _tagCatalog = tagCatalog;

        RefreshLibraryCommand = new RelayCommand(RefreshLibraryInBackground);
        ClearFiltersCommand = new RelayCommand(ClearFilters);
        LaunchGameCommand = new RelayCommand<GameViewModel>(LaunchGame);
        OpenScreenshotsFolderCommand = new RelayCommand<GameViewModel>(OpenScreenshotsFolder);
        ShowGameDetailCommand = new RelayCommand<GameViewModel>(ShowGameDetail);
        SaveSteamGridDbApiKeyCommand = new RelayCommand(SaveSteamGridDbApiKey);
        FetchMissingCoverArtCommand = new RelayCommand(() => FetchMissingCoverArt(forceRetry: true));
        ToggleHiddenCommand = new RelayCommand<GameViewModel>(ToggleHidden);
        ToggleUninstalledCommand = new RelayCommand<GameViewModel>(ToggleUninstalled);
        ToggleFavoriteCommand = new RelayCommand<GameViewModel>(ToggleFavorite);

        var loadedSettings = _settingsStore.Load();
        _steamGridDbApiKey = loadedSettings.SteamGridDbApiKey ?? string.Empty;

        // Precisa ser o primeiro uso do idioma: CalendarViewModel (montado
        // logo depois deste construtor terminar, ver MainWindow.xaml.cs)
        // já lê Loc.Instance.Language/Culture na própria construção.
        Loc.Instance.Language = Loc.FromSettingsCode(loadedSettings.Language);
        _selectedLanguageOption = LanguageOptions.First(o => o.Value == Loc.Instance.Language);

        ReloadLocalizedOptions();
        Loc.Instance.LanguageChanged += (_, _) =>
        {
            ReloadLocalizedOptions();
            SetStatusQuiet(Loc.Instance["Status_Ready"]);
            Pill.Refresh();
            foreach (var gameViewModel in Games)
                gameViewModel.RefreshLocalizedText();
        };

        GamesView = CollectionViewSource.GetDefaultView(Games);
        GamesView.Filter = FilterGame;
        if (GamesView is ListCollectionView liveView)
        {
            // Sem isso, a grade só reordena por "mais jogado" quando algo
            // dispara um Refresh() manual — com live sorting, ela já
            // reordena sozinha assim que o tempo total de um jogo muda.
            liveView.IsLiveSorting = true;
            liveView.LiveSortingProperties.Add(nameof(GameViewModel.TotalPlaytime));
            liveView.LiveSortingProperties.Add(nameof(GameViewModel.LastPlayedAt));
        }
        _selectedPlatformFilter = PlatformFilterOptions[0];
        _selectedStatusFilter = StatusFilterOptions[0];
        // Última ordenação / jogos por linha escolhidos (direto nos campos: não regravar na construção).
        var savedSettings = _settingsStore.Load();
        _selectedSortOption = SortOptions.FirstOrDefault(o => o.Value.ToString() == savedSettings.LibrarySort) ?? SortOptions[0];
        _selectedGamesPerRow = GamesPerRowOptions.FirstOrDefault(o => o.Columns == savedSettings.GamesPerRow) ?? GamesPerRowOptions[2]; // padrão: 6 por linha
        // Sem valor salvo (nunca configurado) ou opção que não existe mais
        // (ex.: settings.json de uma versão anterior) cai no padrão de
        // sempre, 10 min -- direto no campo (não pelo setter público) pra
        // não disparar SaveAutoScreenshotSettings() à toa na construção;
        // o scheduler ainda precisa saber do intervalo escolhido, feito
        // logo abaixo.
        _selectedAutoScreenshotInterval = AutoScreenshotIntervalOptions.FirstOrDefault(
            o => (int)o.Interval.TotalSeconds == loadedSettings.AutoScreenshotIntervalSeconds)
            ?? AutoScreenshotIntervalOptions[1];
        _autoScreenshotScheduler.SetInterval(_selectedAutoScreenshotInterval.Interval);

        // Mesma ideia do intervalo acima: direto no campo + no serviço,
        // sem passar pelo setter público (não precisa salvar de novo algo
        // que acabou de ser lido do próprio arquivo de settings).
        _selectedScreenshotCaptureMode = ScreenshotCaptureModeOptions.FirstOrDefault(o => o.Mode == loadedSettings.CaptureMode)
            ?? ScreenshotCaptureModeOptions[0];
        _screenshotService.CaptureMode = _selectedScreenshotCaptureMode.Mode;
        RefreshNvidiaAvailability();

        // Direto nos campos (não via TrySetScreenshotShortcut): não
        // precisa salvar de novo nem disparar ScreenshotShortcutChanged
        // aqui -- MainWindow ainda vai registrar o GlobalHotkey do zero
        // logo depois que o construtor terminar, já lendo esses valores.
        ScreenshotShortcutKey = Enum.TryParse<Key>(loadedSettings.ScreenshotShortcutKey, out var savedKey) ? savedKey : Key.F9;
        ScreenshotShortcutModifiers = (ModifierKeys)(loadedSettings.ScreenshotShortcutModifiers ?? (int)ModifierKeys.None);
        ScreenshotShortcutDisplay = FormatShortcut(ScreenshotShortcutModifiers, ScreenshotShortcutKey);

        _autoBackupEnabled = loadedSettings.AutoBackupEnabled != false;
        _hideWindowWhilePlaying = loadedSettings.HideWindowWhilePlaying != false;
        ApplySort();

        _processWatcher.GameStarted += OnGameStarted;
        _processWatcher.GameStopped += OnGameStopped;

        foreach (var launcher in launchers)
            launcher.LaunchStatusChanged += OnLaunchStatusChanged;

        _autoScreenshotScheduler.ScreenshotCaptured += OnAutoScreenshotCaptured;
        _autoScreenshotScheduler.AutoScreenshotStateChanged += OnAutoScreenshotStateChanged;

        // Pelo setter público (não pelo campo direto): é ele quem de fato
        // chama _autoScreenshotScheduler.Start() -- sem valor salvo (nunca
        // configurado), continua desligado por padrão, igual sempre foi.
        if (loadedSettings.AutoScreenshotEnabled == true)
            AutoScreenshotEnabled = true;

        // Atualiza a biblioteca já na inicialização, não só quando o
        // usuário clica manualmente — RefreshLibrary() já cuida de
        // carregar do banco e reescanear as plataformas.
        RefreshLibrary();
        _processWatcher.Start();
    }

    /// <summary>
    /// (Re)monta as listas de opções cujo texto vem do Loc — chamada na
    /// construção e de novo a cada troca de idioma. Preserva a seleção
    /// atual (por valor, não por referência do objeto antigo) quando ela
    /// já existir, senão a ComboBox perderia a escolha do usuário toda vez
    /// que o idioma mudasse.
    /// </summary>
    private void ReloadLocalizedOptions()
    {
        var previousSort = _selectedSortOption?.Value;
        SortOptions = new[]
        {
            new SortOptionItem(Loc.Instance["Sort_NameAscending"], LibrarySortOption.NameAscending),
            new SortOptionItem(Loc.Instance["Sort_PlaytimeDescending"], LibrarySortOption.PlaytimeDescending),
            new SortOptionItem(Loc.Instance["Sort_RecentlyPlayed"], LibrarySortOption.RecentlyPlayed),
            new SortOptionItem(Loc.Instance["Sort_RecentlyAdded"], LibrarySortOption.RecentlyAdded),
        };
        if (previousSort is { } sortValue)
            _selectedSortOption = SortOptions.First(o => o.Value == sortValue);

        var previousStatus = _selectedStatusFilter?.Value;
        StatusFilterOptions = new[]
        {
            new GameStatusFilterItem(Loc.Instance["Filter_StatusAll"], null),
            new GameStatusFilterItem(GameStatusDisplay.GetLabel(GameStatus.Playing), GameStatus.Playing),
            new GameStatusFilterItem(GameStatusDisplay.GetLabel(GameStatus.Backlog), GameStatus.Backlog),
            new GameStatusFilterItem(GameStatusDisplay.GetLabel(GameStatus.Completed), GameStatus.Completed),
            new GameStatusFilterItem(GameStatusDisplay.GetLabel(GameStatus.Dropped), GameStatus.Dropped),
            new GameStatusFilterItem(GameStatusDisplay.GetLabel(GameStatus.WithFriends), GameStatus.WithFriends),
        };
        _selectedStatusFilter = StatusFilterOptions.First(o => o.Value == previousStatus);

        var previousPlatform = _selectedPlatformFilter?.Value;
        PlatformFilterOptions = new[]
        {
            new PlatformFilterItem(Loc.Instance["Platform_All"], null),
            new PlatformFilterItem(PlatformDisplay.GetLabel(Platform.Steam), Platform.Steam),
            new PlatformFilterItem(PlatformDisplay.GetLabel(Platform.EpicGames), Platform.EpicGames),
            new PlatformFilterItem(PlatformDisplay.GetLabel(Platform.Gog), Platform.Gog),
            new PlatformFilterItem(PlatformDisplay.GetLabel(Platform.Ea), Platform.Ea),
            new PlatformFilterItem(PlatformDisplay.GetLabel(Platform.Manual), Platform.Manual),
        };
        _selectedPlatformFilter = PlatformFilterOptions.First(o => o.Value == previousPlatform);

        var previousColumns = _selectedGamesPerRow?.Columns;
        GamesPerRowOptions = new[]
        {
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 4), 4),
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 5), 5),
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 6), 6),
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 7), 7),
        };
        if (previousColumns is { } columns)
            _selectedGamesPerRow = GamesPerRowOptions.First(o => o.Columns == columns);

        BuildThemeOptions();
        var previousCaptureMode = _selectedScreenshotCaptureMode?.Mode;
        ScreenshotCaptureModeOptions = new[]
        {
            new ScreenshotCaptureModeOption(Loc.Instance["CaptureMode_Standard"], ScreenshotCaptureMode.Standard),
            new ScreenshotCaptureModeOption(Loc.Instance["CaptureMode_Nvidia"], ScreenshotCaptureMode.Nvidia),
        };
        if (previousCaptureMode is { } captureModeValue)
            _selectedScreenshotCaptureMode = ScreenshotCaptureModeOptions.First(o => o.Mode == captureModeValue);

        ApplyNvidiaAvailabilityToOptions();

        // Os campos acima foram trocados direto (não pelos setters
        // públicos, pra não disparar GamesView.Refresh()/ApplySort() à
        // toa) -- sem isso a ComboBox continuaria com o SelectedItem
        // antigo (objeto que não existe mais na lista recriada).
        RaisePropertyChanged(nameof(SelectedSortOption));
        RaisePropertyChanged(nameof(SelectedPlatformFilter));
        RaisePropertyChanged(nameof(SelectedStatusFilter));
        RaisePropertyChanged(nameof(SelectedGamesPerRow));
        RaisePropertyChanged(nameof(SelectedScreenshotCaptureMode));
        RaisePropertyChanged(nameof(ActiveFilterSummary));
    }

    private bool FilterGame(object item)
    {
        var game = (GameViewModel)item;

        if (game.IsHidden && !ShowHiddenGames)
            return false;

        if (game.IsUninstalled && !ShowUninstalledGames)
            return false;

        if (ShowOnlyFavorites && !game.IsFavorite)
            return false;

        if (SelectedStatusFilter?.Value is { } status && game.Status != status)
            return false;

        if (_selectedPlatformFilter?.Value is { } platform && game.Game.Platform != platform)
            return false;

        return string.IsNullOrWhiteSpace(SearchText)
            || game.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private void ApplySort()
    {
        GamesView.SortDescriptions.Clear();
        switch (SelectedSortOption?.Value)
        {
            case LibrarySortOption.PlaytimeDescending:
                GamesView.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.TotalPlaytime), ListSortDirection.Descending));
                break;
            case LibrarySortOption.RecentlyPlayed:
                // Nulo (nunca jogado) é "menor" que qualquer data, então em
                // ordem decrescente vai pro fim; empate (inclusive entre os
                // nunca jogados) desempata por nome.
                GamesView.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.LastPlayedAt), ListSortDirection.Descending));
                GamesView.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.Name), ListSortDirection.Ascending));
                break;
            case LibrarySortOption.RecentlyAdded:
                GamesView.SortDescriptions.Add(new SortDescription($"{nameof(GameViewModel.Game)}.{nameof(Game.InstalledAt)}", ListSortDirection.Descending));
                break;
            case LibrarySortOption.NameAscending:
            default:
                GamesView.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.Name), ListSortDirection.Ascending));
                break;
        }
    }

    private void SaveSteamGridDbApiKey()
    {
        var settings = _settingsStore.Load();
        settings.SteamGridDbApiKey = SteamGridDbApiKey;
        _settingsStore.Save(settings);
        StatusMessage = Loc.Instance["Status_ApiKeySaved"];
    }

    /// <summary>
    /// Busca capa dos jogos que ainda não têm uma cacheada, em background.
    /// Com uma API key da SteamGridDB configurada, ela decide a capa de
    /// TODOS os jogos, Steam incluída (mais confiável — a busca faz
    /// download de verdade e só marca "achou" se o arquivo realmente
    /// baixou, ao contrário da tentativa antiga via URL direta da Steam,
    /// que às vezes ficava com imagem quebrada em silêncio pra jogos sem
    /// aquele asset específico). Sem key, só a Steam ganha capa (via CDN
    /// pública, sem custo) — as demais plataformas ficam com placeholder
    /// até uma key ser configurada.
    /// </summary>
    /// <param name="announceWhenNothingToDo">Mostra mensagem de status mesmo quando não há nada pra buscar (silencioso na busca automática ao abrir o app).</param>
    /// <param name="forceRetry">
    /// Ignora CoverArtCheckedAt e tenta de novo mesmo jogos checados
    /// recentemente — usado pelo clique manual em "Buscar capas faltando"
    /// (intenção explícita). A busca silenciosa automática (ao abrir o
    /// app / atualizar biblioteca) usa false: só tenta de novo jogos
    /// nunca checados ou checados há mais de <see cref="CoverArtRecheckInterval"/>,
    /// senão bateria na SteamGridDB/CDN toda vez à toa.
    /// </param>
    /// <param name="scope">
    /// Em quais jogos procurar -- todos os carregados (padrão, null) ou um
    /// subconjunto específico (ex.: só o jogo recém-adicionado manualmente,
    /// ver AddManualGame). O resto da lógica/filtros não muda.
    /// </param>
    private void FetchMissingCoverArt(bool announceWhenNothingToDo = true, bool forceRetry = false, IEnumerable<GameViewModel>? scope = null)
    {
        var hasApiKey = !string.IsNullOrWhiteSpace(SteamGridDbApiKey);
        var staleThreshold = DateTime.UtcNow - CoverArtRecheckInterval;

        var candidates = (scope ?? Games).Where(g =>
            string.IsNullOrWhiteSpace(g.Game.CoverImagePath)
            && (forceRetry || g.Game.CoverArtCheckedAt is null || g.Game.CoverArtCheckedAt < staleThreshold));
        var targets = (hasApiKey ? candidates : candidates.Where(g => g.Game.Platform == Platform.Steam)).ToList();

        if (targets.Count == 0)
        {
            if (announceWhenNothingToDo)
                StatusMessage = Loc.Instance["Status_AllCoveredGamesHaveCover"];
            return;
        }

        StatusMessage = Loc.Instance.Format("Status_FetchingCoversFormat", targets.Count);

        Task.Run(async () =>
        {
            var foundCount = 0;
            foreach (var gameViewModel in targets)
            {
                // Com key, ate a Steam passa pela SteamGridDB; sem key, so a
                // Steam ganha capa (via CDN gratis) e o resto fica sem.
                var service = hasApiKey ? _coverArtService : _steamCdnCoverArtService;

                var coverPath = await service.FindCoverImagePathAsync(gameViewModel.Game);
                var checkedAt = DateTime.UtcNow;
                if (coverPath is not null)
                {
                    gameViewModel.Game.CoverImagePath = coverPath;
                    _gameRepository.Upsert(gameViewModel.Game);
                    foundCount++;
                }

                // Marca mesmo quando não achou -- é isso que evita
                // reprocessar esse jogo de novo nas próximas buscas
                // silenciosas automáticas (só um clique manual força).
                gameViewModel.Game.CoverArtCheckedAt = checkedAt;
                _gameRepository.SetCoverArtCheckedAt(gameViewModel.Game.Id, checkedAt);

                await Task.Delay(hasApiKey ? 150 : 30);
            }

            RunOnUiThread(() =>
            {
                LoadFromDatabase();
                _processWatcher.SetWatchedLibrary(WatchableGames());
                StatusMessage = Loc.Instance.Format("Status_CoversFoundFormat", foundCount, targets.Count);
            });
        });
    }

    /// <summary>Disparado pelo atalho global de screenshot (ver GlobalHotkey) — tira foto de todos os jogos em execução no momento.</summary>
    public void CaptureManualScreenshot()
    {
        var runningGames = Games.Where(g => g.IsRunning).ToList();
        FileLogger.Log($"[MainViewModel] CaptureManualScreenshot: {runningGames.Count} jogo(s) marcado(s) como em execução.");
        if (runningGames.Count == 0)
        {
            SetStatus(Loc.Instance["Status_NoRunningGameForScreenshot"], StatusKind.Warning);
            return;
        }

        foreach (var gameViewModel in runningGames)
        {
            var screenshot = _screenshotService.TryCapture(gameViewModel.Game);
            if (screenshot is not null)
                SetStatus(Loc.Instance.Format("Status_ScreenshotSavedFormat", gameViewModel.Name), StatusKind.Success);
            else
                SetStatus(Loc.Instance.Format("Status_ScreenshotFailedFormat", gameViewModel.Name), StatusKind.Error);
        }
    }

    private void OnAutoScreenshotCaptured(object? sender, Screenshot screenshot)
    {
        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == screenshot.GameId);
            SetStatus(Loc.Instance.Format("Status_AutoScreenshotSavedFormat", vm?.Name ?? Loc.Instance["Status_AutoScreenshotFallbackGameName"]), StatusKind.Success);
        });
    }

    /// <summary>
    /// Reflete na UI uma desativação automática (falha em achar janela) ou
    /// uma mudança no aviso de "frame travado" detectada pelo scheduler --
    /// ver AutoScreenshotScheduler.AutoScreenshotStateChanged. A página de
    /// detalhes, se estiver aberta para esse jogo, se atualiza sozinha (ela
    /// escuta o PropertyChanged do próprio GameViewModel).
    /// </summary>
    private void OnAutoScreenshotStateChanged(object? sender, (Game Game, AutoScreenshotStateChangeKind Kind) e)
    {
        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == e.Game.Id);
            vm?.RefreshAutoScreenshotState();

            var name = vm?.Name ?? Loc.Instance["Status_AutoScreenshotFallbackGameName"];
            var warning = e.Kind switch
            {
                AutoScreenshotStateChangeKind.AutoDisabledNoWindow => Loc.Instance.Format("Status_AutoScreenshotAutoDisabledFormat", name),
                AutoScreenshotStateChangeKind.StaleWarningRaised => Loc.Instance.Format("Status_AutoScreenshotStaleWarningFormat", name),
                _ => null,
            };
            if (warning is not null)
                SetStatus(warning, StatusKind.Warning);

            // Notificação de verdade do Windows (não só a barra de status)
            // pros dois casos acionáveis -- pensado especificamente pra
            // sessão longa em tela cheia, onde a barra de status do app
            // (escondido atrás do jogo) nunca seria vista a tempo. "Cleared"
            // não notifica: não é acionável, o usuário não precisa fazer
            // nada quando o problema se resolve sozinho.
            if (e.Kind is AutoScreenshotStateChangeKind.AutoDisabledNoWindow or AutoScreenshotStateChangeKind.StaleWarningRaised)
                NotificationRequested?.Invoke(this, (name, StatusMessage));
        });
    }

    /// <summary>
    /// Chamado só na saída de verdade do app (menu "Sair" da bandeja, ver
    /// MainWindow.ExitApplication) -- libera o timer do screenshot
    /// automático e para o ProcessWatcher. NÃO é chamado quando a janela
    /// só é escondida (ir pra bandeja): o tracking de tempo e o
    /// screenshot automático precisam continuar rodando normalmente
    /// enquanto o app estiver de pé, mesmo sem a janela visível.
    /// </summary>
    public void Shutdown()
    {
        _autoScreenshotScheduler.Dispose();
        _processWatcher.Stop();
    }

    private void ShowGameDetail(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        SelectedGameDetail?.Dispose();
        SelectedGameDetail = new GameDetailViewModel(
            gameViewModel,
            _screenshotRepository,
            _descriptionService,
            _campaignRepository,
            _gameRepository,
            _tagCatalog,
            launch: () => LaunchGame(gameViewModel),
            toggleUninstalled: () => ToggleUninstalled(gameViewModel),
            toggleFavorite: () => ToggleFavorite(gameViewModel),
            findHero: _heroArtService is null ? null : _heroArtService.FindHeroImagePathAsync,
            toggleHidden: () =>
            {
                var hide = !gameViewModel.IsHidden;
                ToggleHidden(gameViewModel);
                gameViewModel.Game.IsHidden = hide;
                gameViewModel.RefreshHiddenState();
            },
            setStatus: status => SetStatus(gameViewModel, status),
            back: CloseGameDetail);

        SelectedGameDetail.CampaignChanged += (_, _) => CampaignChanged?.Invoke(this, EventArgs.Empty);
    }

    public void CloseGameDetail()
    {
        SelectedGameDetail?.Dispose();
        SelectedGameDetail = null;
    }

    private void OpenScreenshotsFolder(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        var folder = _screenshotService.GetGameScreenshotsDirectory(gameViewModel.Game);
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    /// <summary>
    /// Versão do clique manual: o scan roda em segundo plano (a janela não
    /// trava e a setinha de atualizar pode girar) e só o recarregamento da
    /// lista volta pra thread da UI. Ignora cliques enquanto um scan já
    /// está em andamento. A inicialização continua usando RefreshLibrary()
    /// síncrono, porque o resto do construtor espera a lista já carregada.
    /// </summary>
    private void RefreshLibraryInBackground()
    {
        if (IsRefreshingLibrary)
            return;

        IsRefreshingLibrary = true;
        StatusMessage = Loc.Instance["Status_ScanningGames"];

        Task.Run(() =>
        {
            var totalDiscovered = 0;
            var succeeded = false;
            try
            {
                foreach (var scanner in _scanners)
                {
                    var discoveredGames = scanner.ScanInstalledGames();
                    foreach (var game in discoveredGames)
                        _gameRepository.Upsert(game);

                    totalDiscovered += discoveredGames.Count;
                }

                succeeded = true;
            }
            catch (Exception ex)
            {
                FileLogger.LogException("[MainViewModel] Falha ao reescanear a biblioteca", ex);
            }

            RunOnUiThread(() =>
            {
                try
                {
                    LoadFromDatabase();
                    _processWatcher.SetWatchedLibrary(WatchableGames());

                    StatusMessage = succeeded
                        ? Loc.Instance.Format("Status_GamesFoundFormat", totalDiscovered)
                        : Loc.Instance["Status_Ready"];

                    if (succeeded)
                        FetchMissingCoverArt(announceWhenNothingToDo: false);
                }
                finally
                {
                    IsRefreshingLibrary = false;
                }
            });
        });
    }

    private void RefreshLibrary()
    {
        StatusMessage = Loc.Instance["Status_ScanningGames"];

        var totalDiscovered = 0;
        foreach (var scanner in _scanners)
        {
            var discoveredGames = scanner.ScanInstalledGames();
            foreach (var game in discoveredGames)
                _gameRepository.Upsert(game);

            totalDiscovered += discoveredGames.Count;
        }

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());

        StatusMessage = Loc.Instance.Format("Status_GamesFoundFormat", totalDiscovered);

        // Preenche capa dos jogos que ainda não têm, sem precisar de clique
        // manual — silencioso quando não há nada a fazer, pra não competir
        // com a mensagem de status acima do scan.
        FetchMissingCoverArt(announceWhenNothingToDo: false);
    }

    /// <summary>
    /// Registra um jogo apontado manualmente pelo usuário (fora de
    /// qualquer scanner automático) e recarrega a biblioteca. A escolha do
    /// arquivo/nome é responsabilidade da UI (code-behind) — o ViewModel só
    /// recebe o resultado já validado.
    /// </summary>
    public void AddManualGame(string executablePath, string name)
    {
        var game = new Game
        {
            Name = name,
            Platform = Platform.Manual,
            PlatformGameId = executablePath,
            ExecutablePath = executablePath,
            ProcessName = Path.GetFileName(executablePath),
        };

        _gameRepository.Upsert(game);
        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());

        SetStatus(Loc.Instance.Format("Status_GameAddedFormat", name), StatusKind.Success);

        // Busca a capa só desse jogo (não precisa esperar o próximo
        // "Atualizar biblioteca"/reabrir o app) -- só funciona de verdade
        // com uma API key da SteamGridDB configurada, já que jogos manuais
        // não têm AppId da Steam pro CDN gratuito consultar (ver
        // FetchMissingCoverArt); sem key, silenciosamente não acha nada.
        var addedGameViewModel = Games.FirstOrDefault(g => g.Game.Id == game.Id);
        if (addedGameViewModel is not null)
            FetchMissingCoverArt(announceWhenNothingToDo: false, scope: new[] { addedGameViewModel });
    }

    /// <summary>
    /// Remove o jogo do launcher (não desinstala nada, só tira do nosso
    /// controle) e apaga o histórico de sessões dele junto, pra não deixar
    /// dados órfãos no banco. A confirmação com o usuário é responsabilidade
    /// da UI, antes de chamar este método.
    /// </summary>
    public void RemoveGame(GameViewModel gameViewModel)
    {
        _sessionRepository.DeleteByGame(gameViewModel.Game.Id);
        _screenshotRepository.DeleteByGame(gameViewModel.Game.Id);
        _campaignRepository.DeleteByGame(gameViewModel.Game.Id);
        _gameRepository.Delete(gameViewModel.Game.Id);

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());

        StatusMessage = Loc.Instance.Format("Status_GameRemovedFormat", gameViewModel.Name);
    }

    /// <summary>
    /// Apaga TODO o histórico de sessões de TODOS os jogos -- zera o tempo
    /// total exibido de cada jogo e esvazia o Calendário (que lê os dados
    /// dali, sem armazenamento próprio). Não mexe em capas, descrições,
    /// campanhas ou screenshots. Irreversível -- a confirmação com o
    /// usuário é responsabilidade da UI (code-behind), antes de chamar
    /// este método.

    // ---- Tema (escuro / claro / creme / seguir o Windows) ----

    private IReadOnlyList<ThemeOption> _themeOptions = null!;
    public IReadOnlyList<ThemeOption> ThemeOptions
    {
        get => _themeOptions;
        private set => SetField(ref _themeOptions, value);
    }

    private ThemeOption _selectedThemeOption = null!;
    /// <summary>Aplica o tema na hora (ver ThemeManager) e guarda a escolha.</summary>
    public ThemeOption SelectedThemeOption
    {
        get => _selectedThemeOption;
        set
        {
            if (value is null || ReferenceEquals(_selectedThemeOption, value))
                return;

            SetField(ref _selectedThemeOption, value);
            ThemeManager.Apply(value.Theme);

            var settings = _settingsStore.Load();
            settings.Theme = value.Theme.ToString();
            _settingsStore.Save(settings);
        }
    }

    private void BuildThemeOptions()
    {
        var previous = _selectedThemeOption?.Theme ?? ThemeManager.Selected;
        ThemeOptions = new[]
        {
            new ThemeOption(Loc.Instance["Theme_Dark"], AppTheme.Dark),
            new ThemeOption(Loc.Instance["Theme_Light"], AppTheme.Light),
            new ThemeOption(Loc.Instance["Theme_Cream"], AppTheme.Cream),
            new ThemeOption(Loc.Instance["Theme_System"], AppTheme.System),
        };
        _selectedThemeOption = ThemeOptions.First(o => o.Theme == previous);
        RaisePropertyChanged(nameof(SelectedThemeOption));
    }

    // ---- Exportar/importar histórico e backup automático ----

    /// <summary>Exportar/importar só existem quando o serviço foi fornecido (sempre, no app; testes de VM podem omitir).</summary>
    public bool CanTransferHistory => _historyTransferService is not null;

    private bool _hideWindowWhilePlaying = true;
    /// <summary>Esconde a janela na bandeja depois de um tempo de jogo e a traz de volta quando o jogo fecha (poupa memória e tira o Penguin da frente) -- ligado por padrão.</summary>
    public bool HideWindowWhilePlaying
    {
        get => _hideWindowWhilePlaying;
        set
        {
            if (_hideWindowWhilePlaying == value)
                return;

            SetField(ref _hideWindowWhilePlaying, value);
            var settings = _settingsStore.Load();
            settings.HideWindowWhilePlaying = value;
            _settingsStore.Save(settings);
        }
    }

    private bool _autoBackupEnabled = true;
    /// <summary>Backup automático do banco ao abrir o app (ver DatabaseBackupService) -- ligado por padrão.</summary>
    public bool AutoBackupEnabled
    {
        get => _autoBackupEnabled;
        set
        {
            if (_autoBackupEnabled == value)
                return;

            SetField(ref _autoBackupEnabled, value);
            var settings = _settingsStore.Load();
            settings.AutoBackupEnabled = value;
            _settingsStore.Save(settings);
        }
    }

    public HistoryExportResult ExportHistory(string filePath)
    {
        var result = _historyTransferService!.Export(filePath);
        SetStatus(Loc.Instance.Format("Status_HistoryExportedFormat", result.Games, result.Sessions), StatusKind.Success);
        return result;
    }

    /// <summary>O tutorial de primeiro uso já foi mostrado (ver TutorialOverlay).</summary>
    public bool TutorialSeen => _settingsStore.Load().TutorialSeen == true;

    public void MarkTutorialSeen()
    {
        var settings = _settingsStore.Load();
        settings.TutorialSeen = true;
        _settingsStore.Save(settings);
    }

    public bool CanImportSteamPlaytime => _steamPlaytimeImporter is not null;

    /// <summary>Traz as horas antigas da Steam (tempo anterior ao Penguin) e atualiza os tempos na tela.</summary>
    public SteamPlaytimeImportResult ImportSteamPlaytime()
    {
        var result = _steamPlaytimeImporter!.Import();
        if (!result.SteamFound)
            return result;

        foreach (var gameViewModel in Games)
            gameViewModel.TotalPlaytime = _sessionRepository.GetTotalPlaytime(gameViewModel.Game.Id);

        SetStatus(Loc.Instance.Format("Status_SteamPlaytimeImportedFormat", result.GamesUpdated), StatusKind.Success);
        PlaytimeChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }

    /// <summary>Junta o histórico do arquivo ao banco e recarrega a biblioteca (tempo jogado, favoritos, ocultos) e o Calendário.</summary>
    public HistoryImportResult ImportHistory(string filePath)
    {
        var result = _historyTransferService!.Import(filePath);

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());
        SetStatus(Loc.Instance.Format("Status_HistoryImportedFormat", result.SessionsAdded, result.CampaignsAdded), StatusKind.Success);
        PlaytimeChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }
    /// </summary>
    public void ResetAllPlaytimes()
    {
        _sessionRepository.DeleteAll();

        foreach (var gameViewModel in Games)
            gameViewModel.TotalPlaytime = TimeSpan.Zero;

        StatusMessage = Loc.Instance["Status_PlaytimesReset"];

        // Reaproveita o mesmo evento que uma sessão terminando dispara --
        // o Calendário (via ShellViewModel) já escuta isso pra recarregar
        // sozinho, sem precisar de um segundo evento só pra esse caso.
        PlaytimeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Renomeia um jogo (hoje só oferecido pra jogos manuais na UI, mas
    /// funciona pra qualquer um — útil se o usuário digitou o nome errado
    /// ao adicionar, ou quer só ajustar como aparece na biblioteca).
    /// </summary>
    public void RenameGame(GameViewModel gameViewModel, string newName)
    {
        gameViewModel.Game.Name = newName;
        _gameRepository.Upsert(gameViewModel.Game);

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());

        StatusMessage = Loc.Instance.Format("Status_GameRenamedFormat", newName);
    }

    /// <summary>
    /// Corrige manualmente o executável de um jogo -- em vários casos o
    /// scanner automático acha um executável "auxiliar" em vez do jogo de
    /// verdade (launcher que fica de pé, crash handler, etc., ver README).
    /// Uma vez corrigido, um rescan da plataforma de origem não sobrescreve
    /// mais isso (ver GameRepository.Upsert/SetExecutablePath) -- não
    /// precisa refazer essa correção a cada "Atualizar biblioteca".
    /// </summary>
    public void EditExecutablePath(GameViewModel gameViewModel, string executablePath)
    {
        _gameRepository.SetExecutablePath(gameViewModel.Game.Id, executablePath);

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());

        StatusMessage = Loc.Instance.Format("Status_ExecutablePathUpdatedFormat", gameViewModel.Name);
    }

    /// <summary>
    /// Fallback de EditExecutablePath pra quando o caminho do executável
    /// não pôde ser confirmado (ver SelectProcessWindow/RunningProcessLister
    /// -- processo rodando elevado/como administrador nega acesso ao
    /// MainModule pra um Penguin não-elevado). Detecção de sessão passa a
    /// valer só pelo nome do processo (ProcessWatcher já suporta isso).
    /// </summary>
    public void SetProcessNameOnly(GameViewModel gameViewModel, string processName)
    {
        _gameRepository.SetProcessNameOnly(gameViewModel.Game.Id, processName);

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());

        StatusMessage = Loc.Instance.Format("Status_ProcessNameOnlyUpdatedFormat", gameViewModel.Name);
    }

    /// <summary>
    /// Corrige manualmente a subpasta de Vídeos\NVIDIA\ usada pela captura
    /// via NVIDIA Overlay pra esse jogo -- necessário quando nenhum dos
    /// candidatos automáticos (nome do jogo, nome do executável) bate com
    /// o nome de verdade que a NVIDIA usa (ver NvidiaOverlayScreenshotCapturer).
    /// Uma vez corrigido, capturas seguintes usam essa pasta diretamente.
    /// </summary>
    public void EditNvidiaScreenshotFolder(GameViewModel gameViewModel, string folderName)
    {
        _gameRepository.SetNvidiaScreenshotFolderName(gameViewModel.Game.Id, folderName);
        gameViewModel.Game.NvidiaScreenshotFolderName = folderName;
        StatusMessage = Loc.Instance.Format("Status_NvidiaScreenshotFolderUpdatedFormat", gameViewModel.Name);
    }

    /// <summary>
    /// Oculta/desoculta um jogo — some da grade por padrão (a menos que
    /// "Mostrar ocultos" esteja ligado) e para de contar tempo de jogo,
    /// mas continua instalado e cadastrado. Não pede confirmação: é uma
    /// ação reversível com um clique, diferente de remover.
    /// </summary>
    public void ToggleHidden(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        var hide = !gameViewModel.IsHidden;
        _gameRepository.SetHidden(gameViewModel.Game.Id, hide);

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(WatchableGames());

        StatusMessage = hide
            ? Loc.Instance.Format("Status_GameHiddenFormat", gameViewModel.Name)
            : Loc.Instance.Format("Status_GameUnhiddenFormat", gameViewModel.Name);
    }

    /// <summary>
    /// Jogos ocultos ou marcados como desinstalados não devem ter tempo de
    /// jogo rastreado — usado em todo lugar que reconstrói a lista
    /// vigiada pelo ProcessWatcher. Exceção: um jogo que já está rodando
    /// continua sendo vigiado até a sessão terminar sozinha, senão
    /// ocultar/marcar como desinstalado no meio de uma sessão ativa faria
    /// o ProcessWatcher parar de checar ela e nunca disparar GameStopped —
    /// a sessão em andamento ficaria perdida, sem persistir.
    /// </summary>
    private List<Game> WatchableGames() => Games.Where(g => (!g.IsHidden && !g.IsUninstalled) || g.IsRunning).Select(g => g.Game).ToList();

    /// <summary>
    /// Marca/desmarca um jogo como "não está mais instalado" — some da
    /// biblioteca por padrão (a menos que "Mostrar desinstalados" esteja
    /// ligado) e não pode mais ser lançado, mas todo o histórico
    /// (screenshots, tempo de jogo, campanhas) continua salvo e visível.
    /// Não pede confirmação: é reversível com um clique, diferente de
    /// remover. Um rescan que reencontra o jogo instalado desmarca isso
    /// sozinho (ver GameRepository.Upsert).
    /// </summary>
    /// <summary>
    /// Favorita/desfavorita um jogo. Atualiza o mesmo objeto (não
    /// LoadFromDatabase) pelo mesmo motivo de ToggleUninstalled; sem
    /// confirmação nem mensagem de status longa -- é reversível com um
    /// clique, e a própria estrela no card já mostra o resultado.
    /// </summary>
    public void ToggleFavorite(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        var favorite = !gameViewModel.IsFavorite;
        _gameRepository.SetFavorite(gameViewModel.Game.Id, favorite);

        gameViewModel.Game.IsFavorite = favorite;
        gameViewModel.RefreshFavoriteState();
        GamesView.Refresh();

        StatusMessage = favorite
            ? Loc.Instance.Format("Status_GameFavoritedFormat", gameViewModel.Name)
            : Loc.Instance.Format("Status_GameUnfavoritedFormat", gameViewModel.Name);
    }

    /// <summary>
    /// Define o status do jogo (GameStatus.None limpa). Atualiza o mesmo
    /// objeto (não LoadFromDatabase) pelo mesmo motivo de ToggleUninstalled
    /// -- é acionável pela página de detalhes, que guarda referência a
    /// este GameViewModel. Acionado tanto pelo menu de contexto da grade
    /// quanto pelos chips da página do jogo.
    /// </summary>
    public void SetStatus(GameViewModel? gameViewModel, GameStatus status)
    {
        if (gameViewModel is null || gameViewModel.Game.Status == status) return;

        _gameRepository.SetStatus(gameViewModel.Game.Id, status);

        gameViewModel.Game.Status = status;
        gameViewModel.RefreshStatusState();
        GamesView.Refresh();

        StatusMessage = status == GameStatus.None
            ? Loc.Instance.Format("Status_GameStatusClearedFormat", gameViewModel.Name)
            : Loc.Instance.Format("Status_GameStatusChangedFormat", gameViewModel.Name, GameStatusDisplay.GetLabel(status));
    }

    public void ToggleUninstalled(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        var markUninstalled = !gameViewModel.IsUninstalled;
        _gameRepository.SetUninstalled(gameViewModel.Game.Id, markUninstalled);

        // Atualiza o mesmo objeto (não LoadFromDatabase(), que trocaria
        // por instâncias novas) -- esse toggle agora também é acionável
        // pela página de detalhes (ver GameDetailViewModel), que guarda
        // referência a ESTE GameViewModel; trocar de instância deixaria a
        // página aberta mostrando o estado antigo até fechar e reabrir.
        gameViewModel.Game.IsUninstalled = markUninstalled;
        gameViewModel.RefreshUninstalledState();
        GamesView.Refresh();

        _processWatcher.SetWatchedLibrary(WatchableGames());

        StatusMessage = markUninstalled
            ? Loc.Instance.Format("Status_GameMarkedUninstalledFormat", gameViewModel.Name)
            : Loc.Instance.Format("Status_GameMarkedInstalledFormat", gameViewModel.Name);
    }

    private void LoadFromDatabase()
    {
        Games.Clear();
        var lastPlayed = _sessionRepository.GetLastPlayedByGame();
        foreach (var game in _gameRepository.GetAll())
        {
            var totalPlaytime = _sessionRepository.GetTotalPlaytime(game.Id);
            Games.Add(new GameViewModel(game, totalPlaytime, lastPlayed.TryGetValue(game.Id, out var lastPlayedAt) ? lastPlayedAt : null));
        }
    }

    private void LaunchGame(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        if (gameViewModel.IsUninstalled)
        {
            SetStatus(Loc.Instance.Format("Status_CannotLaunchUninstalledFormat", gameViewModel.Name), StatusKind.Warning);
            return;
        }

        if (!_launchersByPlatform.TryGetValue(gameViewModel.Game.Platform, out var launcher))
        {
            SetStatus(Loc.Instance.Format("Status_PlatformNotSupportedFormat", gameViewModel.Game.Platform), StatusKind.Warning);
            return;
        }

        try
        {
            launcher.Launch(gameViewModel.Game);
            var launching = Loc.Instance.Format("Status_LaunchingGameFormat", gameViewModel.Name);
            SetStatusQuiet(launching);
            if (!Games.Any(g => g.IsRunning))
                Pill.SetLaunching(launching);
        }
        catch (Exception ex)
        {
            // Falhas síncronas (ex.: executável não encontrado) não podem
            // derrubar a UI inteira — viram mensagem de status.
            if (!Games.Any(g => g.IsRunning))
                Pill.SetIdle();
            SetStatus(Loc.Instance.Format("Status_LaunchFailedFormat", gameViewModel.Name, ex.Message), StatusKind.Error);
        }
    }

    private void OnLaunchStatusChanged(object? sender, string message)
    {
        FileLogger.Log($"[MainViewModel] LaunchStatusChanged recebido: {message}");
        RunOnUiThread(() =>
        {
            SetStatusQuiet(message);
            Pill.UpdateLaunchingText(message);
        });
    }

    private void OnGameStarted(object? sender, Game game)
    {
        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == game.Id);
            if (vm is not null)
            {
                vm.IsRunning = true;
                vm.RunningSince = DateTime.UtcNow;
                vm.LastPlayedAt = DateTime.UtcNow;
                SetStatusQuiet(Loc.Instance.Format("Status_GameRunningFormat", vm.Name));
                Pill.SetRunning(vm.Name, vm.RunningSince ?? DateTime.UtcNow);
                GameplayChanged?.Invoke(this, true);
            }
        });
    }

    private void OnGameStopped(object? sender, GameSession session)
    {
        _sessionRepository.Add(session);

        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == session.GameId);
            if (vm is not null)
            {
                vm.IsRunning = false;
                vm.RunningSince = null;
                vm.LastPlayedAt = session.EndedAt ?? DateTime.UtcNow;
                vm.TotalPlaytime = _sessionRepository.GetTotalPlaytime(session.GameId);
                StatusMessage = Loc.Instance.Format("Status_SessionRecordedFormat", vm.Name, session.Duration.ToString(@"hh\:mm\:ss"));
            }

            var stillRunning = Games.FirstOrDefault(g => g.IsRunning);
            if (stillRunning is not null)
                Pill.SetRunning(stillRunning.Name, stillRunning.RunningSince ?? DateTime.UtcNow);
            else
                Pill.SetIdle();

            PlaytimeChanged?.Invoke(this, EventArgs.Empty);
            if (!Games.Any(g => g.IsRunning))
                GameplayChanged?.Invoke(this, false);
        });
    }
}
