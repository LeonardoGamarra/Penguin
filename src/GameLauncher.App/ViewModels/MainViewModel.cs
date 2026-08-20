using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using GameLauncher.App.Infrastructure;
using GameLauncher.App.Localization;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Screenshots;

namespace GameLauncher.App.ViewModels;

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

    /// <summary>EXPERIMENTAL — ver TestPrintScreenCapture. Null fora da branch de experimento (composition root só passa isso em MainWindow.xaml.cs quando presente).</summary>
    private readonly IScreenshotCapturer? _experimentalPrintScreenCapturer;

    /// <summary>EXPERIMENTAL — ver TestNvidiaOverlayCapture.</summary>
    private readonly NvidiaOverlayScreenshotCapturer? _experimentalNvidiaCapturer;
    private readonly AutoScreenshotScheduler _autoScreenshotScheduler;
    private readonly ISteamDescriptionService _descriptionService;
    private readonly ICoverArtService _coverArtService;
    private readonly ICoverArtService _steamCdnCoverArtService;
    private readonly IAppSettingsStore _settingsStore;

    public ObservableCollection<GameViewModel> Games { get; } = new();

    /// <summary>
    /// View filtrada/ordenada sobre Games — é o que a grade da biblioteca
    /// deve exibir. Continua sendo a mesma coleção por baixo, então o
    /// código que atualiza um jogo específico (tempo jogado, status de
    /// execução) não precisa saber nada sobre filtro/ordenação.
    /// </summary>
    public ICollectionView GamesView { get; }

    public RelayCommand RefreshLibraryCommand { get; }
    public RelayCommand<GameViewModel> LaunchGameCommand { get; }
    public RelayCommand<GameViewModel> OpenScreenshotsFolderCommand { get; }
    public RelayCommand<GameViewModel> ShowGameDetailCommand { get; }
    public RelayCommand SaveSteamGridDbApiKeyCommand { get; }
    public RelayCommand FetchMissingCoverArtCommand { get; }
    public RelayCommand<GameViewModel> ToggleHiddenCommand { get; }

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
            SetField(ref _selectedPlatformFilter, value);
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
            GamesView.Refresh();
        }
    }

    private SortOptionItem _selectedSortOption = null!;
    public SortOptionItem SelectedSortOption
    {
        get => _selectedSortOption;
        set
        {
            SetField(ref _selectedSortOption, value);
            ApplySort();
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
            SetField(ref _selectedGamesPerRow, value);
            TileWidth = value.TileWidth;
        }
    }

    private double _tileWidth = 228;
    public double TileWidth
    {
        get => _tileWidth;
        private set => SetField(ref _tileWidth, value);
    }

    private string _statusMessage = Loc.Instance["Status_Ready"];
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetField(ref _statusMessage, value);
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
    private void SaveAutoScreenshotSettings()
    {
        var settings = _settingsStore.Load();
        settings.AutoScreenshotEnabled = AutoScreenshotEnabled;
        settings.AutoScreenshotIntervalSeconds = (int)SelectedAutoScreenshotInterval.Interval.TotalSeconds;
        _settingsStore.Save(settings);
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
        IScreenshotCapturer? experimentalPrintScreenCapturer = null,
        NvidiaOverlayScreenshotCapturer? experimentalNvidiaCapturer = null)
    {
        _experimentalPrintScreenCapturer = experimentalPrintScreenCapturer;
        _experimentalNvidiaCapturer = experimentalNvidiaCapturer;
        _scanners = scanners;
        _launchersByPlatform = launchers.ToDictionary(l => l.Platform);
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;
        _processWatcher = processWatcher;
        _screenshotRepository = screenshotRepository;
        _campaignRepository = campaignRepository;
        _screenshotService = screenshotService;
        _autoScreenshotScheduler = autoScreenshotScheduler;
        _descriptionService = descriptionService;
        _coverArtService = coverArtService;
        _steamCdnCoverArtService = steamCdnCoverArtService;
        _settingsStore = settingsStore;

        RefreshLibraryCommand = new RelayCommand(RefreshLibrary);
        LaunchGameCommand = new RelayCommand<GameViewModel>(LaunchGame);
        OpenScreenshotsFolderCommand = new RelayCommand<GameViewModel>(OpenScreenshotsFolder);
        ShowGameDetailCommand = new RelayCommand<GameViewModel>(ShowGameDetail);
        SaveSteamGridDbApiKeyCommand = new RelayCommand(SaveSteamGridDbApiKey);
        FetchMissingCoverArtCommand = new RelayCommand(() => FetchMissingCoverArt(forceRetry: true));
        ToggleHiddenCommand = new RelayCommand<GameViewModel>(ToggleHidden);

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
            StatusMessage = Loc.Instance["Status_Ready"];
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
        }
        _selectedPlatformFilter = PlatformFilterOptions[0];
        _selectedSortOption = SortOptions[0];
        _selectedGamesPerRow = GamesPerRowOptions[2]; // 6 por linha, 228px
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
            new SortOptionItem(Loc.Instance["Sort_RecentlyAdded"], LibrarySortOption.RecentlyAdded),
        };
        if (previousSort is { } sortValue)
            _selectedSortOption = SortOptions.First(o => o.Value == sortValue);

        var previousPlatform = _selectedPlatformFilter?.Value;
        PlatformFilterOptions = new[]
        {
            new PlatformFilterItem(Loc.Instance["Platform_All"], null),
            new PlatformFilterItem("Steam", Platform.Steam),
            new PlatformFilterItem("Epic Games", Platform.EpicGames),
            new PlatformFilterItem("GOG", Platform.Gog),
            new PlatformFilterItem("EA", Platform.Ea),
            new PlatformFilterItem(Loc.Instance["Platform_Manual"], Platform.Manual),
        };
        _selectedPlatformFilter = PlatformFilterOptions.First(o => o.Value == previousPlatform);

        var previousTileWidth = _selectedGamesPerRow?.TileWidth;
        GamesPerRowOptions = new[]
        {
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 4), 350),
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 5), 275),
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 6), 228),
            new GamesPerRowOption(Loc.Instance.Format("PerRowFormat", 7), 193),
        };
        if (previousTileWidth is { } tileWidth)
            _selectedGamesPerRow = GamesPerRowOptions.First(o => o.TileWidth == tileWidth);

        // Os campos acima foram trocados direto (não pelos setters
        // públicos, pra não disparar GamesView.Refresh()/ApplySort() à
        // toa) -- sem isso a ComboBox continuaria com o SelectedItem
        // antigo (objeto que não existe mais na lista recriada).
        RaisePropertyChanged(nameof(SelectedSortOption));
        RaisePropertyChanged(nameof(SelectedPlatformFilter));
        RaisePropertyChanged(nameof(SelectedGamesPerRow));
    }

    private bool FilterGame(object item)
    {
        var game = (GameViewModel)item;

        if (game.IsHidden && !ShowHiddenGames)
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
            StatusMessage = Loc.Instance["Status_NoRunningGameForScreenshot"];
            return;
        }

        foreach (var gameViewModel in runningGames)
        {
            var screenshot = _screenshotService.TryCapture(gameViewModel.Game);
            StatusMessage = screenshot is not null
                ? Loc.Instance.Format("Status_ScreenshotSavedFormat", gameViewModel.Name)
                : Loc.Instance.Format("Status_ScreenshotFailedFormat", gameViewModel.Name);
        }
    }

    /// <summary>
    /// EXPERIMENTAL (branch experiment/printscreen-screenshot-capture) --
    /// testa a captura via Print Screen simulado num jogo em execução, de
    /// propósito SEM salvar no banco (não polui Memórias) -- só grava um
    /// PNG numa pasta separada e abre no visualizador padrão do Windows
    /// pra inspeção manual. Existe só pra validar, com o próprio usuário
    /// jogando, se (a) o frame capturado é "ao vivo" mesmo em fullscreen
    /// exclusivo e (b) se causa o mesmo engasgo que apertar Print Screen
    /// manualmente causa (suspeita: não deveria, já que aqui não tem o
    /// hook do Xbox Game Bar envolvido -- mas só teste real confirma).
    /// </summary>
    public void TestPrintScreenCapture(GameViewModel gameViewModel, bool openAfterCapture = true)
    {
        if (_experimentalPrintScreenCapturer is null)
        {
            StatusMessage = "[Experimento] Captura via Print Screen não está habilitada nesta build.";
            return;
        }

        if (!gameViewModel.IsRunning)
        {
            StatusMessage = "[Experimento] O jogo precisa estar em execução pra testar a captura.";
            return;
        }

        var windowHandle = GameScreenshotService.FindWindowHandle(gameViewModel.Game);
        if (windowHandle == IntPtr.Zero)
        {
            StatusMessage = "[Experimento] Não encontrei a janela do jogo.";
            return;
        }

        var testDirectory = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameLauncher", "ExperimentoPrintScreen");
        var safeName = gameViewModel.Name;
        foreach (var invalidChar in System.IO.Path.GetInvalidFileNameChars())
            safeName = safeName.Replace(invalidChar, '_');
        var filePath = System.IO.Path.Combine(testDirectory, $"{safeName}_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png");

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var success = _experimentalPrintScreenCapturer.CaptureWindow(windowHandle, filePath);
        stopwatch.Stop();

        if (!success)
        {
            StatusMessage = $"[Experimento] Falhou capturar via Print Screen ({stopwatch.ElapsedMilliseconds}ms). Ver launcher.log.";
            return;
        }

        StatusMessage = $"[Experimento] Capturado via Print Screen em {stopwatch.ElapsedMilliseconds}ms.";
        if (openAfterCapture)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(filePath) { UseShellExecute = true });
    }

    /// <summary>
    /// EXPERIMENTAL -- mesma ideia de TestPrintScreenCapture, mas disparada
    /// pelo atalho global F8 (ver MainWindow.OnSourceInitialized) em vez do
    /// menu de contexto: com o jogo em fullscreen exclusivo não dá pra abrir
    /// a biblioteca e clicar com o botão direito, então precisa de um
    /// atalho que funcione com o jogo em foco, igual o F9 já faz pro
    /// screenshot normal. Não abre o arquivo automaticamente (isso tiraria
    /// o jogo do fullscreen no meio do teste) -- só loga o caminho.
    /// </summary>
    public void TestPrintScreenCaptureRunningGames()
    {
        var runningGames = Games.Where(g => g.IsRunning).ToList();
        FileLogger.Log($"[MainViewModel] TestPrintScreenCaptureRunningGames: {runningGames.Count} jogo(s) em execução.");
        if (runningGames.Count == 0)
        {
            StatusMessage = "[Experimento] Nenhum jogo em execução pra testar.";
            return;
        }

        foreach (var gameViewModel in runningGames)
            TestPrintScreenCapture(gameViewModel, openAfterCapture: false);
    }

    /// <summary>
    /// EXPERIMENTAL -- alternativa ao teste do Print Screen: simula o
    /// atalho de screenshot instantâneo do NVIDIA Overlay (Alt+F1 padrão)
    /// e copia o PNG resultante (que a própria NVIDIA salva em
    /// Vídeos\NVIDIA\&lt;processo&gt;\) pra uma pasta de teste separada, sem
    /// tocar no banco/Memórias. Ver NvidiaOverlayScreenshotCapturer.
    /// </summary>
    public void TestNvidiaOverlayCapture(GameViewModel gameViewModel, bool openAfterCapture = true)
    {
        if (_experimentalNvidiaCapturer is null)
        {
            StatusMessage = "[Experimento NVIDIA] Captura via NVIDIA Overlay não está habilitada nesta build.";
            return;
        }

        if (!gameViewModel.IsRunning)
        {
            StatusMessage = "[Experimento NVIDIA] O jogo precisa estar em execução pra testar a captura.";
            return;
        }

        if (string.IsNullOrWhiteSpace(gameViewModel.Game.ProcessName))
        {
            StatusMessage = "[Experimento NVIDIA] Esse jogo não tem um processo conhecido.";
            return;
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var sourceFilePath = _experimentalNvidiaCapturer.Capture(gameViewModel.Game.ProcessName);
        stopwatch.Stop();

        if (sourceFilePath is null)
        {
            StatusMessage = $"[Experimento NVIDIA] Falhou capturar ({stopwatch.ElapsedMilliseconds}ms). Ver launcher.log.";
            return;
        }

        var testDirectory = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameLauncher", "ExperimentoNvidia");
        System.IO.Directory.CreateDirectory(testDirectory);
        var safeName = gameViewModel.Name;
        foreach (var invalidChar in System.IO.Path.GetInvalidFileNameChars())
            safeName = safeName.Replace(invalidChar, '_');
        var extension = System.IO.Path.GetExtension(sourceFilePath);
        var destFilePath = System.IO.Path.Combine(testDirectory, $"{safeName}_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}{extension}");
        System.IO.File.Copy(sourceFilePath, destFilePath, overwrite: true);

        StatusMessage = $"[Experimento NVIDIA] Capturado em {stopwatch.ElapsedMilliseconds}ms.";
        if (openAfterCapture)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(destFilePath) { UseShellExecute = true });
    }

    /// <summary>EXPERIMENTAL -- versão do teste da NVIDIA disparada pelo atalho global F7, pros mesmos motivos de TestPrintScreenCaptureRunningGames.</summary>
    public void TestNvidiaOverlayCaptureRunningGames()
    {
        var runningGames = Games.Where(g => g.IsRunning).ToList();
        FileLogger.Log($"[MainViewModel] TestNvidiaOverlayCaptureRunningGames: {runningGames.Count} jogo(s) em execução.");
        if (runningGames.Count == 0)
        {
            StatusMessage = "[Experimento NVIDIA] Nenhum jogo em execução pra testar.";
            return;
        }

        foreach (var gameViewModel in runningGames)
            TestNvidiaOverlayCapture(gameViewModel, openAfterCapture: false);
    }

    private void OnAutoScreenshotCaptured(object? sender, Screenshot screenshot)
    {
        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == screenshot.GameId);
            StatusMessage = Loc.Instance.Format("Status_AutoScreenshotSavedFormat", vm?.Name ?? Loc.Instance["Status_AutoScreenshotFallbackGameName"]);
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
            StatusMessage = e.Kind switch
            {
                AutoScreenshotStateChangeKind.AutoDisabledNoWindow => Loc.Instance.Format("Status_AutoScreenshotAutoDisabledFormat", name),
                AutoScreenshotStateChangeKind.StaleWarningRaised => Loc.Instance.Format("Status_AutoScreenshotStaleWarningFormat", name),
                _ => StatusMessage,
            };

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
            launch: () => LaunchGame(gameViewModel),
            remove: () => RemoveGameFromDetail(gameViewModel),
            back: CloseGameDetail);

        SelectedGameDetail.CampaignChanged += (_, _) => CampaignChanged?.Invoke(this, EventArgs.Empty);
    }

    public void CloseGameDetail()
    {
        SelectedGameDetail?.Dispose();
        SelectedGameDetail = null;
    }

    private void RemoveGameFromDetail(GameViewModel gameViewModel)
    {
        RemoveGame(gameViewModel);
        CloseGameDetail();
    }

    private void OpenScreenshotsFolder(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        var folder = _screenshotService.GetGameScreenshotsDirectory(gameViewModel.Game);
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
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

        StatusMessage = Loc.Instance.Format("Status_GameAddedFormat", name);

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
    /// Jogos ocultos não devem ter tempo de jogo rastreado — usado em todo
    /// lugar que reconstrói a lista vigiada pelo ProcessWatcher. Exceção:
    /// um jogo oculto que já está rodando continua sendo vigiado até a
    /// sessão terminar sozinha, senão ocultar no meio de uma sessão ativa
    /// faria o ProcessWatcher parar de checar ela e nunca disparar
    /// GameStopped — a sessão em andamento ficaria perdida, sem persistir.
    /// </summary>
    private List<Game> WatchableGames() => Games.Where(g => !g.IsHidden || g.IsRunning).Select(g => g.Game).ToList();

    private void LoadFromDatabase()
    {
        Games.Clear();
        foreach (var game in _gameRepository.GetAll())
        {
            var totalPlaytime = _sessionRepository.GetTotalPlaytime(game.Id);
            Games.Add(new GameViewModel(game, totalPlaytime));
        }
    }

    private void LaunchGame(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        if (!_launchersByPlatform.TryGetValue(gameViewModel.Game.Platform, out var launcher))
        {
            StatusMessage = Loc.Instance.Format("Status_PlatformNotSupportedFormat", gameViewModel.Game.Platform);
            return;
        }

        try
        {
            launcher.Launch(gameViewModel.Game);
            StatusMessage = Loc.Instance.Format("Status_LaunchingGameFormat", gameViewModel.Name);
        }
        catch (Exception ex)
        {
            // Falhas síncronas (ex.: executável não encontrado) não podem
            // derrubar a UI inteira — viram mensagem de status.
            StatusMessage = Loc.Instance.Format("Status_LaunchFailedFormat", gameViewModel.Name, ex.Message);
        }
    }

    private void OnLaunchStatusChanged(object? sender, string message)
    {
        FileLogger.Log($"[MainViewModel] LaunchStatusChanged recebido: {message}");
        RunOnUiThread(() => StatusMessage = message);
    }

    private void OnGameStarted(object? sender, Game game)
    {
        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == game.Id);
            if (vm is not null)
            {
                vm.IsRunning = true;
                StatusMessage = Loc.Instance.Format("Status_GameRunningFormat", vm.Name);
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
                vm.TotalPlaytime = _sessionRepository.GetTotalPlaytime(session.GameId);
                StatusMessage = Loc.Instance.Format("Status_SessionRecordedFormat", vm.Name, session.Duration.ToString(@"hh\:mm\:ss"));
            }

            PlaytimeChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    private static void RunOnUiThread(Action action)
    {
        if (Application.Current?.Dispatcher is Dispatcher dispatcher && !dispatcher.CheckAccess())
            dispatcher.Invoke(action);
        else
            action();
    }
}
