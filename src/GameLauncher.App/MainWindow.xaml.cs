using System.Windows;
using System.Windows.Input;
using GameLauncher.App.Infrastructure;
using GameLauncher.App.Localization;
using GameLauncher.App.ViewModels;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.CoverArt;
using GameLauncher.Infrastructure.Persistence;
using GameLauncher.Infrastructure.ProcessTracking;
using GameLauncher.Infrastructure.Screenshots;
using GameLauncher.Infrastructure.Settings;
using GameLauncher.Infrastructure.Steam;
using EaPlatform = GameLauncher.Infrastructure.Platforms.Ea;
using EpicPlatform = GameLauncher.Infrastructure.Platforms.Epic;
using GogPlatform = GameLauncher.Infrastructure.Platforms.Gog;
using ManualPlatform = GameLauncher.Infrastructure.Platforms.Manual;
using SteamPlatform = GameLauncher.Infrastructure.Platforms.Steam;

namespace GameLauncher.App;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _viewModel;
    private GlobalHotkey? _screenshotHotkey;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = BuildShellViewModel();
        DataContext = _viewModel;

        SourceInitialized += OnSourceInitialized;
        Closed += OnClosed;
    }

    private void OnLibraryTabClick(object sender, MouseButtonEventArgs e) => _viewModel.ActiveTab = AppTab.Library;

    private void OnCalendarTabClick(object sender, MouseButtonEventArgs e) => _viewModel.ActiveTab = AppTab.Calendar;

    private void OnSettingsTabClick(object sender, MouseButtonEventArgs e) => _viewModel.ActiveTab = AppTab.Settings;

    /// <summary>
    /// O atalho global só pode ser registrado depois que a janela já tem
    /// um handle nativo do Windows — por isso aqui, não no construtor.
    /// </summary>
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowDarkModeHelper.EnableDarkTitleBar(this);

        try
        {
            _screenshotHotkey = new GlobalHotkey(this, id: 1, ModifierKeys.Control | ModifierKeys.Alt, Key.F9);
            _screenshotHotkey.Pressed += () => _viewModel.Library.CaptureManualScreenshot();
        }
        catch (InvalidOperationException ex)
        {
            // Ex.: combinação já usada por outro programa -- não é fatal,
            // só o atalho manual de screenshot fica indisponível.
            _viewModel.Library.StatusMessage = Loc.Instance.Format("Shortcut_RegisterFailed", ex.Message);
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _screenshotHotkey?.Dispose();
        _viewModel.Library.Shutdown();
    }

    /// <summary>
    /// Composition root manual (sem container de DI ainda — desnecessário
    /// para o tamanho atual do projeto). Se a lista de dependências crescer
    /// muito, é aqui que entraria Microsoft.Extensions.DependencyInjection.
    /// </summary>
    private static ShellViewModel BuildShellViewModel()
    {
        var dbPath = DatabaseInitializer.GetDefaultDatabasePath();
        var connectionString = $"Data Source={dbPath}";
        DatabaseInitializer.Initialize(connectionString);

        IGameRepository gameRepository = new GameRepository(connectionString);
        ISessionRepository sessionRepository = new SessionRepository(connectionString);
        ICampaignRepository campaignRepository = new CampaignRepository(connectionString);

        var scanners = new List<IPlatformScanner>
        {
            new SteamPlatform.SteamScanner(),
            new EpicPlatform.EpicScanner(),
            new GogPlatform.GogScanner(),
            new EaPlatform.EaScanner(),
        };
        var launchers = new List<IGameLauncher>
        {
            new SteamPlatform.SteamLauncher(),
            new EpicPlatform.EpicLauncher(),
            new GogPlatform.GogLauncher(),
            new EaPlatform.EaLauncher(),
            new ManualPlatform.ManualLauncher(),
        };
        IProcessWatcher processWatcher = new ProcessWatcher();

        IScreenshotRepository screenshotRepository = new ScreenshotRepository(connectionString);
        var screenshotsRootDirectory = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameLauncher", "Screenshots");
        var screenshotService = new GameScreenshotService(new GdiScreenshotCapturer(), screenshotRepository, screenshotsRootDirectory);
        var autoScreenshotScheduler = new AutoScreenshotScheduler(processWatcher, screenshotService);
        ISteamDescriptionService descriptionService = new SteamStoreDescriptionService();

        var settingsFilePath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameLauncher", "settings.json");
        IAppSettingsStore settingsStore = new JsonAppSettingsStore(settingsFilePath);

        var coversCacheDirectory = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameLauncher", "Covers");
        ICoverArtService coverArtService = new SteamGridDbCoverArtService(settingsStore, coversCacheDirectory);
        ICoverArtService steamCdnCoverArtService = new SteamCdnCoverArtService(coversCacheDirectory);

        var libraryViewModel = new MainViewModel(
            scanners, launchers, gameRepository, sessionRepository, processWatcher,
            screenshotRepository, campaignRepository, screenshotService, autoScreenshotScheduler, descriptionService,
            coverArtService, steamCdnCoverArtService, settingsStore);

        var calendarViewModel = new CalendarViewModel(gameRepository, sessionRepository, campaignRepository);

        return new ShellViewModel(libraryViewModel, calendarViewModel);
    }
}
