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
        var screenshotService = new GameScreenshotService(new AlwaysFailsCapturer(), new NvidiaOverlayScreenshotCapturer(), screenshotRepository, gameRepository, _screenshotsDir);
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
        var screenshotService = new GameScreenshotService(new AlwaysFailsCapturer(), new NvidiaOverlayScreenshotCapturer(), screenshotRepository, gameRepository, _screenshotsDir);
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

    /// <summary>Grava um arquivo com o conteúdo dado e devolve um Screenshot apontando pra ele -- usado só pra alimentar OnCaptureSucceeded direto nos testes abaixo, sem depender de uma janela de verdade.</summary>
    private Screenshot WriteFakeScreenshot(Guid gameId, string content)
    {
        Directory.CreateDirectory(_screenshotsDir);
        var filePath = Path.Combine(_screenshotsDir, $"{Guid.NewGuid()}.png");
        File.WriteAllText(filePath, content);
        return new Screenshot { GameId = gameId, TakenAt = DateTime.Now, FilePath = filePath };
    }

    [Fact]
    public void OnCaptureSucceeded_ThreeIdenticalCapturesInARow_RaisesStaleWarning()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepository = new GameRepository(ConnectionString);
        var game = new Game { Name = "Stuck Game", Platform = Platform.Manual, PlatformGameId = "s" };
        gameRepository.Upsert(game);
        var trackedGame = gameRepository.GetAll().Single();

        var screenshotService = new GameScreenshotService(new AlwaysFailsCapturer(), new NvidiaOverlayScreenshotCapturer(), new ScreenshotRepository(ConnectionString), gameRepository, _screenshotsDir);
        var scheduler = new AutoScreenshotScheduler(new FakeProcessWatcher(), screenshotService, gameRepository, TimeSpan.FromHours(1));

        AutoScreenshotStateChangeKind? raisedKind = null;
        scheduler.AutoScreenshotStateChanged += (_, e) => raisedKind = e.Kind;

        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "mesmo frame"));
        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "mesmo frame"));
        Assert.Null(raisedKind);

        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "mesmo frame"));
        Assert.Equal(AutoScreenshotStateChangeKind.StaleWarningRaised, raisedKind);
        Assert.True(gameRepository.GetById(trackedGame.Id)!.AutoScreenshotStaleWarning);
    }

    /// <summary>
    /// Bug real encontrado testando com o Minecraft: 8 capturas idênticas
    /// seguidas levantavam o aviso corretamente, mas UM frame diferente no
    /// meio (ex.: um frame em branco transitório durante troca de estado
    /// da janela) apagava o aviso na hora -- sem o usuário nem chegar a
    /// perceber que ele existiu, mesmo com o problema de verdade
    /// continuando logo em seguida. Limpar o aviso agora exige o mesmo
    /// nível de evidência que levantar ele (3 capturas seguidas variando).
    /// </summary>
    [Fact]
    public void OnCaptureSucceeded_SingleDifferentFrameAfterWarning_DoesNotClearItAlone()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepository = new GameRepository(ConnectionString);
        var game = new Game { Name = "Stuck Game", Platform = Platform.Manual, PlatformGameId = "s" };
        gameRepository.Upsert(game);
        var trackedGame = gameRepository.GetAll().Single();

        var screenshotService = new GameScreenshotService(new AlwaysFailsCapturer(), new NvidiaOverlayScreenshotCapturer(), new ScreenshotRepository(ConnectionString), gameRepository, _screenshotsDir);
        var scheduler = new AutoScreenshotScheduler(new FakeProcessWatcher(), screenshotService, gameRepository, TimeSpan.FromHours(1));

        var kinds = new List<AutoScreenshotStateChangeKind>();
        scheduler.AutoScreenshotStateChanged += (_, e) => kinds.Add(e.Kind);

        // 3 capturas idênticas seguidas -- levanta o aviso.
        for (var i = 0; i < 3; i++)
            scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "frame travado"));
        Assert.Equal(new[] { AutoScreenshotStateChangeKind.StaleWarningRaised }, kinds);

        // Um único frame diferente (o cenário real: um frame em branco
        // transitório) NÃO pode limpar o aviso sozinho.
        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "frame em branco transitorio"));
        Assert.Equal(new[] { AutoScreenshotStateChangeKind.StaleWarningRaised }, kinds); // nenhum evento novo
        Assert.True(gameRepository.GetById(trackedGame.Id)!.AutoScreenshotStaleWarning);

        // Repetir esse mesmo frame diferente interrompe a sequência de
        // "diferentes" (a contagem compara sempre com a captura anterior,
        // não com um valor fixo) -- o aviso continua ativo.
        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "frame em branco transitorio"));
        Assert.True(gameRepository.GetById(trackedGame.Id)!.AutoScreenshotStaleWarning);

        // Só depois de 3 capturas seguidas realmente variando (cada uma
        // diferente da anterior) é que o aviso some sozinho.
        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "conteudo A"));
        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "conteudo B"));
        Assert.True(gameRepository.GetById(trackedGame.Id)!.AutoScreenshotStaleWarning);

        scheduler.OnCaptureSucceeded(trackedGame, WriteFakeScreenshot(trackedGame.Id, "conteudo C"));
        Assert.Equal(
            new[] { AutoScreenshotStateChangeKind.StaleWarningRaised, AutoScreenshotStateChangeKind.StaleWarningCleared },
            kinds);
        Assert.False(gameRepository.GetById(trackedGame.Id)!.AutoScreenshotStaleWarning);
    }
}
