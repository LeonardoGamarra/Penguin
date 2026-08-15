using System.Security.Cryptography;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>Por que a captura automática de um jogo parou/está sob suspeita — ver AutoScreenshotScheduler.AutoScreenshotStateChanged.</summary>
public enum AutoScreenshotStateChangeKind
{
    /// <summary>Desativada sozinha: não achou a janela do jogo em tentativas seguidas (ver ConsecutiveFailuresToDisable).</summary>
    AutoDisabledNoWindow,

    /// <summary>As últimas capturas saíram idênticas — aviso, não desativa sozinho (ver StaleRepeatsToWarn).</summary>
    StaleWarningRaised,

    /// <summary>Uma captura saiu diferente da anterior depois de um aviso — o aviso some sozinho.</summary>
    StaleWarningCleared,
}

/// <summary>Tira screenshots automaticamente, em intervalos, de qualquer jogo que
/// esteja rodando no momento (rastreado via os eventos do IProcessWatcher
/// que já alimentam o tempo de jogo). Liga/desliga sob demanda; o
/// intervalo pode ser trocado a qualquer momento.
///
/// Também acompanha o resultado de cada tentativa por jogo pra pegar dois
/// problemas conhecidos sem depender do usuário perceber sozinho (ver
/// README, "Nota sobre captura de screenshot"):
///  - Falha em achar a janela do jogo repetidas vezes seguidas (processo
///    auxiliar sem janela própria, ex.: launcher que abre um processo
///    filho) -- desativa a captura automática desse jogo sozinho.
///  - Capturas automáticas saindo com o mesmo conteúdo várias vezes
///    seguidas -- sinal de captura presa no mesmo frame (fullscreen
///    exclusivo); só avisa, não desativa (risco maior de falso positivo
///    numa tela naturalmente parada).
/// </summary>
public class AutoScreenshotScheduler : IDisposable
{
    /// <summary>Tentativas de captura sem achar a janela, seguidas, antes de desativar a captura automática desse jogo sozinho.</summary>
    private const int ConsecutiveFailuresToDisable = 3;

    /// <summary>Capturas automáticas seguidas com o mesmo conteúdo antes de levantar o aviso de "frame possivelmente travado".</summary>
    private const int StaleRepeatsToWarn = 3;

    private readonly IProcessWatcher _processWatcher;
    private readonly GameScreenshotService _screenshotService;
    private readonly IGameRepository _gameRepository;
    private readonly Dictionary<Guid, Game> _runningGames = new();

    /// <summary>Falhas seguidas (sem achar janela) por jogo -- zerado a cada sucesso.</summary>
    private readonly Dictionary<Guid, int> _consecutiveFailures = new();

    /// <summary>Hash da última captura automática e quantas vezes seguidas ela se repetiu, por jogo.</summary>
    private readonly Dictionary<Guid, (string Hash, int RepeatCount)> _lastCaptureHashes = new();

    private System.Threading.Timer? _timer;
    private TimeSpan _interval;

    public bool IsEnabled => _timer is not null;
    public TimeSpan Interval => _interval;

    public event EventHandler<Screenshot>? ScreenshotCaptured;

    /// <summary>Disparado quando a captura automática de um jogo é desativada sozinha ou quando o aviso de frame travado muda de estado -- ver AutoScreenshotStateChangeKind.</summary>
    public event EventHandler<(Game Game, AutoScreenshotStateChangeKind Kind)>? AutoScreenshotStateChanged;

    public AutoScreenshotScheduler(IProcessWatcher processWatcher, GameScreenshotService screenshotService, IGameRepository gameRepository, TimeSpan? initialInterval = null)
    {
        _processWatcher = processWatcher;
        _screenshotService = screenshotService;
        _gameRepository = gameRepository;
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

    /// <summary>Internal (não private) só pra permitir os testes chamarem uma "batida" de captura diretamente, sem depender do Timer de verdade (ver AutoScreenshotSchedulerTests).</summary>
    internal void CaptureRunningGames()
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
            // O jogo pode ter sido desativado (sozinho ou pelo usuário)
            // desde que começou a rodar -- checa de novo aqui em vez de
            // filtrar só na entrada, já que a captura automática de um jogo
            // já em execução pode ser ligada/desligada a qualquer momento.
            if (!game.AutoScreenshotEnabled)
                continue;

            var screenshot = _screenshotService.TryCapture(game);
            if (screenshot is not null)
            {
                OnCaptureSucceeded(game, screenshot);
                ScreenshotCaptured?.Invoke(this, screenshot);
            }
            else
            {
                OnCaptureFailed(game);
            }
        }
    }

    private void OnCaptureFailed(Game game)
    {
        var failures = _consecutiveFailures.GetValueOrDefault(game.Id) + 1;
        _consecutiveFailures[game.Id] = failures;

        if (failures < ConsecutiveFailuresToDisable)
            return;

        game.AutoScreenshotEnabled = false;
        game.AutoScreenshotDisabledReason = "NoWindow";
        _gameRepository.SetAutoScreenshotEnabled(game.Id, enabled: false, reason: "NoWindow");
        _consecutiveFailures.Remove(game.Id);

        AutoScreenshotStateChanged?.Invoke(this, (game, AutoScreenshotStateChangeKind.AutoDisabledNoWindow));
    }

    private void OnCaptureSucceeded(Game game, Screenshot screenshot)
    {
        _consecutiveFailures.Remove(game.Id);

        string hash;
        try
        {
            using var stream = File.OpenRead(screenshot.FilePath);
            hash = Convert.ToHexString(MD5.HashData(stream));
        }
        catch (IOException)
        {
            // Não deveria acontecer (acabou de ser escrito), mas se o
            // arquivo sumiu/está travado, só pula a checagem de repetição
            // dessa vez -- não é motivo pra derrubar o app.
            return;
        }

        var (previousHash, repeatCount) = _lastCaptureHashes.TryGetValue(game.Id, out var previous)
            ? previous
            : (Hash: string.Empty, RepeatCount: 0);

        if (hash == previousHash)
        {
            repeatCount++;
            _lastCaptureHashes[game.Id] = (hash, repeatCount);

            if (repeatCount == StaleRepeatsToWarn && !game.AutoScreenshotStaleWarning)
            {
                game.AutoScreenshotStaleWarning = true;
                _gameRepository.SetAutoScreenshotStaleWarning(game.Id, warning: true);
                AutoScreenshotStateChanged?.Invoke(this, (game, AutoScreenshotStateChangeKind.StaleWarningRaised));
            }
        }
        else
        {
            _lastCaptureHashes[game.Id] = (hash, 1);

            if (game.AutoScreenshotStaleWarning)
            {
                game.AutoScreenshotStaleWarning = false;
                _gameRepository.SetAutoScreenshotStaleWarning(game.Id, warning: false);
                AutoScreenshotStateChanged?.Invoke(this, (game, AutoScreenshotStateChangeKind.StaleWarningCleared));
            }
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
        _consecutiveFailures.Remove(session.GameId);
        _lastCaptureHashes.Remove(session.GameId);
    }

    public void Dispose()
    {
        Stop();
        _processWatcher.GameStarted -= OnGameStarted;
        _processWatcher.GameStopped -= OnGameStopped;
    }
}
