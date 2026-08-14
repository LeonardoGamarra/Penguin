using System.Windows;
using GameLauncher.App.ViewModels;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Persistence;
using GameLauncher.Infrastructure.ProcessTracking;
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

    public MainWindow()
    {
        InitializeComponent();

        var dbPath = DatabaseInitializer.GetDefaultDatabasePath();
        var connectionString = $"Data Source={dbPath}";
        DatabaseInitializer.Initialize(connectionString);

        _gameRepository = new GameRepository(connectionString);
        _sessionRepository = new SessionRepository(connectionString);

        _viewModel = BuildMainViewModel(_gameRepository, _sessionRepository);
        DataContext = _viewModel;
    }

    private void OnOpenCalendarClick(object sender, RoutedEventArgs e)
    {
        var calendarWindow = new CalendarWindow(_gameRepository, _sessionRepository) { Owner = this };
        calendarWindow.Show();
    }

    /// <summary>
    /// Escolher o arquivo e nomear o jogo são interações de UI (diálogos),
    /// então ficam aqui no code-behind — o ViewModel só recebe o resultado
    /// já pronto via AddManualGame().
    /// </summary>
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
            $"Remover '{gameViewModel.Name}' da biblioteca? Isso não desinstala o jogo, só tira ele do nosso controle (incluindo o histórico de tempo jogado).",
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
    private static MainViewModel BuildMainViewModel(IGameRepository gameRepository, ISessionRepository sessionRepository)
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

        return new MainViewModel(scanners, launchers, gameRepository, sessionRepository, processWatcher);
    }
}
