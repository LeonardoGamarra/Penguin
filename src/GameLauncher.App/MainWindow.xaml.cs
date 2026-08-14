using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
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
    private System.Windows.Forms.NotifyIcon? _trayIcon;

    /// <summary>
    /// True só depois de "Sair" ser escolhido de verdade (menu da bandeja)
    /// -- diferencia isso de um clique no X da janela, que agora só
    /// esconde (ver OnClosing). Sem essa distinção, Application.Shutdown()
    /// (que tenta fechar as janelas ainda abertas) reentraria em
    /// OnClosing e cancelaria o próprio fechamento que ele mesmo pediu.
    /// </summary>
    private bool _isExiting;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = BuildShellViewModel();
        DataContext = _viewModel;

        SourceInitialized += OnSourceInitialized;
        Closing += OnClosing;

        // Força a criação do handle nativo da janela mesmo sem mostrá-la
        // (ver App.OnStartup) -- SourceInitialized (que registra o atalho
        // global e o tema escuro da barra de título) só dispara depois
        // disso, e o atalho de screenshot precisa continuar funcionando
        // mesmo iniciando direto na bandeja.
        _ = new WindowInteropHelper(this).EnsureHandle();

        InitializeTrayIcon();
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

    /// <summary>
    /// Clicar no X da janela não fecha o app mais -- só esconde pra
    /// bandeja, igual Steam/Epic/GOG/EA. Sair de verdade é só pelo menu
    /// da bandeja (ver ExitApplication), que seta _isExiting antes de
    /// pedir o fechamento de verdade -- é o que deixa esse handler passar
    /// direto (sem cancelar) quando é essa a intenção.
    /// </summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_isExiting)
            return;

        e.Cancel = true;
        Hide();
    }

    /// <summary>
    /// Monta o ícone da bandeja (sempre presente, independente de ter
    /// iniciado minimizado ou não) com um menu de clique direito pra abrir
    /// a janela de volta ou sair do app de verdade.
    /// </summary>
    private void InitializeTrayIcon()
    {
        var openItem = new System.Windows.Forms.ToolStripMenuItem(Loc.Instance["Tray_Open"]);
        openItem.Click += (_, _) => ShowMainWindow();

        var exitItem = new System.Windows.Forms.ToolStripMenuItem(Loc.Instance["Tray_Exit"]);
        exitItem.Click += (_, _) => ExitApplication();

        var contextMenu = new System.Windows.Forms.ContextMenuStrip();
        contextMenu.Items.Add(openItem);
        contextMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        contextMenu.Items.Add(exitItem);

        // O ToolStripMenuItem não é um binding do WPF -- precisa
        // retraduzir o texto na mão quando o idioma mudar.
        Loc.Instance.LanguageChanged += (_, _) =>
        {
            openItem.Text = Loc.Instance["Tray_Open"];
            exitItem.Text = Loc.Instance["Tray_Exit"];
        };

        // Reaproveita o ícone já embutido no próprio .exe (ApplicationIcon
        // no .csproj) em vez de carregar um arquivo à parte -- funciona
        // não importa de onde o app foi instalado/executado.
        var exePath = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;
        var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = icon,
            Text = "Penguin",
            Visible = true,
            ContextMenuStrip = contextMenu,
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    private void ShowMainWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>
    /// Único caminho de saída de verdade do app -- fecha tudo que roda em
    /// background (tracking de tempo, screenshot automático), tira o
    /// ícone da bandeja e só então derruba o processo. ShutdownMode
    /// "OnExplicitShutdown" (ver App.xaml) garante que nada além disso
    /// aciona o fechamento sozinho.
    /// </summary>
    private void ExitApplication()
    {
        if (_isExiting)
            return;
        _isExiting = true;

        _trayIcon?.Dispose();
        _trayIcon = null;
        _screenshotHotkey?.Dispose();
        _viewModel.Library.Shutdown();

        System.Windows.Application.Current.Shutdown();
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
