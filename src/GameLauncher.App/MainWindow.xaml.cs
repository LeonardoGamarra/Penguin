using System.Windows;
using System.Windows.Input;
using GameLauncher.App.Infrastructure;
using GameLauncher.App.ViewModels;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Persistence;
using GameLauncher.Infrastructure.ProcessTracking;
using GameLauncher.Infrastructure.Screenshots;
using Microsoft.Win32;
using EaPlatform = GameLauncher.Infrastructure.Platforms.Ea;
using EpicPlatform = GameLauncher.Infrastructure.Platforms.Epic;
using GogPlatform = GameLauncher.Infrastructure.Platforms.Gog;
using ManualPlatform = GameLauncher.Infrastructure.Platforms.Manual;
using SteamPlatform = GameLauncher.Infrastructure.Platforms.Steam;

namespace GameLauncher.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;
    private GlobalHotkey? _screenshotHotkey;

    public MainWindow()
    {
        InitializeComponent();

        var dbPath = DatabaseInitializer.GetDefaultDatabasePath();
        var connectionString = $"Data Source={dbPath}";
        DatabaseInitializer.Initialize(connectionString);

        _gameRepository = new GameRepository(connectionString);
        _sessionRepository = new SessionRepository(connectionString);

        _viewModel = BuildMainViewModel(connectionString, _gameRepository, _sessionRepository);
        DataContext = _viewModel;

        SourceInitialized += OnSourceInitialized;
        Closed += OnClosed;
    }

    /// <summary>
    /// O atalho global só pode ser registrado depois que a janela já tem
    /// um handle nativo do Windows — por isso aqui, não no construtor.
    /// </summary>
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            _screenshotHotkey = new GlobalHotkey(this, id: 1, ModifierKeys.Control | ModifierKeys.Alt, Key.F9);
            _screenshotHotkey.Pressed += () => _viewModel.CaptureManualScreenshot();
        }
        catch (InvalidOperationException ex)
        {
            // Ex.: combinação já usada por outro programa -- não é fatal,
            // só o atalho manual de screenshot fica indisponível.
            _viewModel.StatusMessage = $"Atalho de screenshot (Ctrl+Alt+F9) não pôde ser registrado: {ex.Message}";
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _screenshotHotkey?.Dispose();
        _viewModel.Shutdown();
    }

    private void OnOpenCalendarClick(object sender, RoutedEventArgs e)
    {
        var calendarWindow = new CalendarWindow(_gameRepository, _sessionRepository) { Owner = this };
        calendarWindow.Show();
    }

    private void OnAddManualGameClick(object sender, RoutedEventArgs e)
    {
        var fileDialog = new OpenFileDialog
        {
            Title = "Selecione o executável do jogo",
            Filter = "Executáveis (*.exe)|*.exe",
        };

        if (fileDialog.ShowDialog(this) != true)
            return;

        var suggestedName = System.IO.Path.GetFileNameWithoutExtension(fileDialog.FileName);
        var nameDialog = new AddManualGameWindow(fileDialog.FileName, suggestedName) { Owner = this };

        if (nameDialog.ShowDialog() != true)
            return;

        _viewModel.AddManualGame(nameDialog.ExecutablePath, nameDialog.GameName);
    }

    private void OnRemoveGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var result = MessageBox.Show(
            this,
            $"Remover '{gameViewModel.Name}' da biblioteca? Isso não desinstala o jogo, só tira ele do nosso controle (incluindo o histórico de tempo jogado e screenshots).",
            "Remover jogo",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
            _viewModel.RemoveGame(gameViewModel);
    }

    /// <summary>
    /// Composition root manual (sem container de DI ainda — desnecessário
    /// para o tamanho atual do projeto). Se a lista de dependências crescer
    /// muito, é aqui que entraria Microsoft.Extensions.DependencyInjection.
    /// </summary>
    private static MainViewModel BuildMainViewModel(string connectionString, IGameRepository gameRepository, ISessionRepository sessionRepository)
    {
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

        return new MainViewModel(
            scanners, launchers, gameRepository, sessionRepository, processWatcher,
            screenshotRepository, screenshotService, autoScreenshotScheduler);
    }
}
