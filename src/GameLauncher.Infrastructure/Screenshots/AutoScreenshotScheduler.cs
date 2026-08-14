using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Tira screenshots automaticamente, em intervalos, de qualquer jogo que
/// esteja rodando no momento (rastreado via os eventos do IProcessWatcher
/// que já alimentam o tempo de jogo). Liga/desliga sob demanda; o
/// intervalo pode ser trocado a qualquer momento.
/// </summary>
public class AutoScreenshotScheduler : IDisposable
{
    private readonly IProcessWatcher _processWatcher;
    private readonly GameScreenshotService _screenshotService;
    private readonly Dictionary<Guid, Game> _runningGames = new();

    private System.Threading.Timer? _timer;
    private TimeSpan _interval;

    public bool IsEnabled => _timer is not null;
    public TimeSpan Interval => _interval;

    public event EventHandler<Screenshot>? ScreenshotCaptured;

    public AutoScreenshotScheduler(IProcessWatcher processWatcher, GameScreenshotService screenshotService, TimeSpan? initialInterval = null)
    {
        _processWatcher = processWatcher;
        _screenshotService = screenshotService;
        _interval = initialInterval ?? TimeSpan.FromMinutes(10);

        _processWatcher.GameStarted += OnGameStarted;
        _processWatcher.GameStopped += OnGameStopped;
    }

    public void SetInterval(TimeSpan interval)
    {
        _interval = interval;
        if (IsEnabled)
        {
            Stop();
            Start();
        }
    }

    public void Start()
    {
        _timer ??= new System.Threading.Timer(_ => CaptureRunningGames(), null, _interval, _interval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void CaptureRunningGames()
    {
        // Cópia porque o dicionário pode ser alterado pelos eventos do
        // watcher enquanto iteramos (jogo fechou no meio da captura).
        Game[] gamesSnapshot;
        lock (_runningGames)
        {
            gamesSnapshot = _runningGames.Values.ToArray();
        }

        foreach (var game in gamesSnapshot)
        {
            var screenshot = _screenshotService.TryCapture(game);
            if (screenshot is not null)
                ScreenshotCaptured?.Invoke(this, screenshot);
        }
    }

    private void OnGameStarted(object? sender, Game game)
    {
        lock (_runningGames)
        {
            _runningGames[game.Id] = game;
        }
    }

    private void OnGameStopped(object? sender, GameSession session)
    {
        lock (_runningGames)
        {
            _runningGames.Remove(session.GameId);
        }
    }

    public void Dispose()
    {
        Stop();
        _processWatcher.GameStarted -= OnGameStarted;
        _processWatcher.GameStopped -= OnGameStopped;
    }
}
