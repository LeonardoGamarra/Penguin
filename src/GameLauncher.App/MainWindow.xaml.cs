using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using GameLauncher.App.Infrastructure;
using GameLauncher.App.Localization;
using GameLauncher.App.ViewModels;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.CoverArt;
using GameLauncher.Infrastructure.Diagnostics;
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
    private GlobalHotkey? _testPrintScreenHotkey; // EXPERIMENTAL -- ver PrintScreenScreenshotCapturer
    private GlobalHotkey? _testNvidiaOverlayHotkey; // EXPERIMENTAL -- ver NvidiaOverlayScreenshotCapturer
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

        _viewModel.Library.NotificationRequested += (_, e) => ShowTrayNotification(e.Title, e.Message);
    }

    private void OnLibraryTabClick(object sender, MouseButtonEventArgs e) => _viewModel.ActiveTab = AppTab.Library;

    private void OnMemoriesTabClick(object sender, MouseButtonEventArgs e) => _viewModel.ActiveTab = AppTab.Memories;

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
            _screenshotHotkey = new GlobalHotkey(this, id: 1, ModifierKeys.None, Key.F9);
            _screenshotHotkey.Pressed += () =>
            {
                // Log logo na entrada -- diagnóstico de um caso relatado
                // onde o F9 parecia não fazer nada com o jogo em foco
                // ativo (só "funcionava" depois de Alt+Tab); isso confirma
                // se o WM_HOTKEY chega até aqui ou se o problema é antes
                // disso (o SO/jogo engolindo o atalho antes de nos avisar).
                FileLogger.Log("[MainWindow] Atalho F9 pressionado.");
                _viewModel.Library.CaptureManualScreenshot();
            };
        }
        catch (InvalidOperationException ex)
        {
            // Ex.: combinação já usada por outro programa -- não é fatal,
            // só o atalho manual de screenshot fica indisponível.
            _viewModel.Library.StatusMessage = Loc.Instance.Format("Shortcut_RegisterFailed", ex.Message);
        }

        // EXPERIMENTAL (branch experiment/printscreen-screenshot-capture):
        // F8 dispara a captura via Print Screen simulado -- precisa de um
        // atalho global igual o F9 porque com o jogo em fullscreen
        // exclusivo não dá pra abrir a biblioteca e clicar no menu de
        // contexto pra testar.
        try
        {
            _testPrintScreenHotkey = new GlobalHotkey(this, id: 2, ModifierKeys.None, Key.F8);
            _testPrintScreenHotkey.Pressed += () =>
            {
                FileLogger.Log("[MainWindow] Atalho F8 pressionado (experimento Print Screen).");
                _viewModel.Library.TestPrintScreenCaptureRunningGames();
            };
        }
        catch (InvalidOperationException ex)
        {
            _viewModel.Library.StatusMessage = $"[Experimento] Não consegui registrar o atalho F8: {ex.Message}";
        }

        // EXPERIMENTAL: F7 dispara o teste via NVIDIA Overlay (Alt+F1 simulado).
        try
        {
            _testNvidiaOverlayHotkey = new GlobalHotkey(this, id: 3, ModifierKeys.None, Key.F7);
            _testNvidiaOverlayHotkey.Pressed += () =>
            {
                FileLogger.Log("[MainWindow] Atalho F7 pressionado (experimento NVIDIA Overlay).");
                _viewModel.Library.TestNvidiaOverlayCaptureRunningGames();
            };
        }
        catch (InvalidOperationException ex)
        {
            _viewModel.Library.StatusMessage = $"[Experimento] Não consegui registrar o atalho F7: {ex.Message}";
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

        var icon = LoadTrayIcon();

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = icon,
            Text = "Penguin",
            Visible = true,
            ContextMenuStrip = contextMenu,
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    /// <summary>
    /// Gera o ícone da bandeja a partir do PNG de verdade (Assets\penguin_icon.png,
    /// já embutido pro título da janela) em vez do .ico (Assets\app.ico) --
    /// esse .ico só tem UM frame, de 256x256, sem nenhuma versão pequena
    /// embutida. Tanto Icon.ExtractAssociatedIcon(exePath) quanto
    /// new Icon(stream, 16, 16) pedem pro GDI+ escalar esse frame gigante
    /// pra 16x16 na unha, e o resultado sai um quadrado preto em vez do
    /// ícone de verdade. Redesenhando o PNG num Bitmap pequeno com
    /// interpolação de alta qualidade (bicúbica) a gente contorna isso e
    /// ainda fica com um ícone mais nítido que downscale automático de
    /// .ico faria.
    /// </summary>
    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var resourceInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/penguin_icon.png"));
            if (resourceInfo is not null)
            {
                using var stream = resourceInfo.Stream;
                using var source = new System.Drawing.Bitmap(stream);
                using var resized = new System.Drawing.Bitmap(32, 32);

                using (var graphics = System.Drawing.Graphics.FromImage(resized))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                    graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    graphics.DrawImage(source, 0, 0, 32, 32);
                }

                // Icon.FromHandle não é dono do HICON nativo (teoricamente
                // precisaria de DestroyIcon explícito) -- mas como isso só
                // roda uma vez, pro ícone que vive o app inteiro, o SO
                // recupera esse handle sozinho ao processo terminar; não
                // vale a complicação de um P/Invoke só pra isso.
                return System.Drawing.Icon.FromHandle(resized.GetHicon());
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            // PNG corrompido/formato inesperado -- cai no ícone genérico
            // abaixo em vez de derrubar o app por causa do ícone da bandeja.
        }

        return System.Drawing.SystemIcons.Application;
    }

    private void ShowMainWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>
    /// Notificação de verdade do Windows via o balão do ícone da bandeja
    /// -- no Windows 10/11 moderno isso é promovido automaticamente pra
    /// uma notificação real na Central de Ações, que aparece por cima até
    /// de apps em tela cheia (pensado pro caso de uma sessão longa de
    /// jogo, onde a janela do app nunca fica visível pra ver a barra de
    /// status). Só uma ressalva: se o Assistente de Foco do Windows
    /// estiver com a regra automática "quando eu estiver jogando" ativa,
    /// ele pode silenciar isso também -- não tem como o app contornar
    /// essa configuração do próprio Windows.
    /// </summary>
    private void ShowTrayNotification(string title, string message) =>
        _trayIcon?.ShowBalloonTip(4000, title, message, System.Windows.Forms.ToolTipIcon.Warning);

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
        _testPrintScreenHotkey?.Dispose();
        _testNvidiaOverlayHotkey?.Dispose();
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
        var autoScreenshotScheduler = new AutoScreenshotScheduler(processWatcher, screenshotService, gameRepository);
        // EXPERIMENTAL (branch experiment/printscreen-screenshot-capture):
        // capturer alternativo só acessível via menu de contexto "[Experimento]
        // Testar captura via Print Screen" -- não substitui o GdiScreenshotCapturer
        // acima, que continua sendo o usado pela captura manual/automática de verdade.
        IScreenshotCapturer experimentalPrintScreenCapturer = new PrintScreenScreenshotCapturer();
        var experimentalNvidiaCapturer = new NvidiaOverlayScreenshotCapturer();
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
            coverArtService, steamCdnCoverArtService, settingsStore,
            experimentalPrintScreenCapturer, experimentalNvidiaCapturer);

        var memoriesViewModel = new MemoriesViewModel(gameRepository, screenshotRepository);
        var calendarViewModel = new CalendarViewModel(gameRepository, sessionRepository, campaignRepository, screenshotRepository);

        return new ShellViewModel(libraryViewModel, memoriesViewModel, calendarViewModel);
    }
}
