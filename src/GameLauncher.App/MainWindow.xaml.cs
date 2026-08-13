using System.Windows;
using GameLauncher.App.ViewModels;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Persistence;
using GameLauncher.Infrastructure.ProcessTracking;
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

        IPlatformScanner steamScanner = new SteamPlatform.SteamScanner();
        IGameLauncher steamLauncher = new SteamPlatform.SteamLauncher();
        IGameRepository gameRepository = new GameRepository(connectionString);
        ISessionRepository sessionRepository = new SessionRepository(connectionString);
        IProcessWatcher processWatcher = new ProcessWatcher();

        return new MainViewModel(steamScanner, steamLauncher, gameRepository, sessionRepository, processWatcher);
    }
}
