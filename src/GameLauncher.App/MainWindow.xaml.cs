using System.Windows;
using GameLauncher.App.ViewModels;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Persistence;
using GameLauncher.Infrastructure.ProcessTracking;
using EaPlatform = GameLauncher.Infrastructure.Platforms.Ea;
using EpicPlatform = GameLauncher.Infrastructure.Platforms.Epic;
using GogPlatform = GameLauncher.Infrastructure.Platforms.Gog;
using SteamPlatform = GameLauncher.Infrastructure.Platforms.Steam;

namespace GameLauncher.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = BuildMainViewModel();
    }

    /// <summary>
    /// Composition root manual (sem container de DI ainda — desnecessário
    /// para o tamanho atual do projeto). Se a lista de dependências crescer
    /// muito, é aqui que entraria Microsoft.Extensions.DependencyInjection.
    /// </summary>
    private static MainViewModel BuildMainViewModel()
    {
        var dbPath = DatabaseInitializer.GetDefaultDatabasePath();
        var connectionString = $"Data Source={dbPath}";
        DatabaseInitializer.Initialize(connectionString);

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
        };
        IGameRepository gameRepository = new GameRepository(connectionString);
        ISessionRepository sessionRepository = new SessionRepository(connectionString);
        IProcessWatcher processWatcher = new ProcessWatcher();

        return new MainViewModel(scanners, launchers, gameRepository, sessionRepository, processWatcher);
    }
}
