using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Persistence;
using GameLauncher.Infrastructure.Screenshots;
using Xunit;

namespace GameLauncher.Tests;

public class AutoScreenshotSchedulerTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}.db");
    private readonly string _screenshotsDir = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-shots-{Guid.NewGuid()}");
    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
        if (Directory.Exists(_screenshotsDir))
            Directory.Delete(_screenshotsDir, recursive: true);
    }

    /// <summary>Só o suficiente pra disparar GameStarted/GameStopped na mão -- sem tracking de processo de verdade.</summary>
    private class FakeProcessWatcher : IProcessWatcher
    {
        public event EventHandler<Game>? GameStarted;
        public event EventHandler<GameSession>? GameStopped;
        public void SetWatchedLibrary(IReadOnlyList<Game> library) { }
        public void Start() { }
        public void Stop() { }
        public void RaiseGameStarted(Game game) => GameStarted?.Invoke(this, game);
    }

    private class AlwaysFailsCapturer : IScreenshotCapturer
    {
        public bool CaptureWindow(IntPtr windowHandle, string outputFilePath) => false;
    }

    /// <summary>
    /// Um ProcessName que garantidamente não corresponde a nenhum processo
    /// rodando na máquina do teste -- faz GameScreenshotService.TryCapture
    /// retornar null (janela não encontrada) de forma determinística, sem
    /// precisar de fake pra Process.GetProcessesByName.
    /// </summary>
    private const string UnmatchableProcessName = "definitely-not-a-real-process-xyz.exe";

    [Fact]
    public void CaptureRunningGames_WindowNeverFound_DisablesAutoScreenshotAfterThreeFailures()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepository = new GameRepository(ConnectionString);
        var game = new Game { Name = "Ghost Game", Platform = Platform.Manual, PlatformGameId = "ghost", ProcessName = UnmatchableProcessName };
        gameRepository.Upsert(game);
        var trackedGame = gameRepository.GetAll().Single();

        var screenshotRepository = new ScreenshotRepository(ConnectionString);
        var screenshotService = new GameScreenshotService(new AlwaysFailsCapturer(), screenshotRepository, _screenshotsDir);
        var processWatcher = new FakeProcessWatcher();
        var scheduler = new AutoScreenshotScheduler(processWatcher, screenshotService, gameRepository, TimeSpan.FromHours(1));

        AutoScreenshotStateChangeKind? raisedKind = null;
        scheduler.AutoScreenshotStateChanged += (_, e) => raisedKind = e.Kind;

        processWatcher.RaiseGameStarted(trackedGame);

        scheduler.CaptureRunningGames();
        scheduler.CaptureRunningGames();
        Assert.Null(raisedKind); // ainda não bateu o limite de falhas seguidas

        scheduler.CaptureRunningGames();
        Assert.Equal(AutoScreenshotStateChangeKind.AutoDisabledNoWindow, raisedKind);
        Assert.False(gameRepository.GetById(trackedGame.Id)!.AutoScreenshotEnabled);
        Assert.Equal("NoWindow", gameRepository.GetById(trackedGame.Id)!.AutoScreenshotDisabledReason);

        // O próprio objeto Game em memória (referenciado pelo scheduler)
        // já reflete a desativação -- é isso que faz a UI (GameViewModel)
        // não precisar recarregar do banco pra saber o estado atual.
        Assert.False(trackedGame.AutoScreenshotEnabled);
    }

    [Fact]
    public void CaptureRunningGames_GameAlreadyDisabled_NeverCountsAsFailure()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepository = new GameRepository(ConnectionString);
        var game = new Game { Name = "Disabled Game", Platform = Platform.Manual, PlatformGameId = "d", ProcessName = UnmatchableProcessName };
        gameRepository.Upsert(game);
        gameRepository.SetAutoScreenshotEnabled(game.Id, enabled: false, reason: "Manual");
        var trackedGame = gameRepository.GetById(game.Id)!;

        var screenshotRepository = new ScreenshotRepository(ConnectionString);
        var screenshotService = new GameScreenshotService(new AlwaysFailsCapturer(), screenshotRepository, _screenshotsDir);
        var processWatcher = new FakeProcessWatcher();
        var scheduler = new AutoScreenshotScheduler(processWatcher, screenshotService, gameRepository, TimeSpan.FromHours(1));

        var raised = false;
        scheduler.AutoScreenshotStateChanged += (_, _) => raised = true;

        processWatcher.RaiseGameStarted(trackedGame);
        for (var i = 0; i < 5; i++)
            scheduler.CaptureRunningGames();

        // Já desativado (manualmente) -- o scheduler nem tenta capturar,
        // então não há como um evento de "desativado sozinho" disparar.
        Assert.False(raised);
    }
}
