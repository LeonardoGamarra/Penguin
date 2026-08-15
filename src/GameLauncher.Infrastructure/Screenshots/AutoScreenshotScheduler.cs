using System.Security.Cryptography;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>Por que a captura automática de um jogo parou/está sob suspeita — ver AutoScreenshotScheduler.AutoScreenshotStateChanged.</summary>
public enum AutoScreenshotStateChangeKind
{
    /// <summary>Desativada sozinha: não achou a janela do jogo em tentativas seguidas (ver ConsecutiveFailuresToDisable).</summary>
    AutoDisabledNoWindow,

    /// <summary>As últimas capturas saíram idênticas — aviso, não desativa sozinho (ver StaleRepeatsToWarn).</summary>
    StaleWarningRaised,

    /// <summary>3 capturas seguidas com conteúdo variando depois de um aviso — o aviso some sozinho.</summary>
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

    /// <summary>
    /// Hash da última captura automática de cada jogo, quantas vezes
    /// seguidas ela se repetiu (SameStreak) e quantas capturas seguidas
    /// saíram diferentes uma da outra (DiffStreak). As duas contagens são
    /// mutuamente exclusivas -- toda captura incrementa uma e zera a
    /// outra (ver OnCaptureSucceeded).
    /// </summary>
    private readonly Dictionary<Guid, (string Hash, int SameStreak, int DiffStreak)> _captureHistory = new();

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

        FileLogger.Log($"[AutoScreenshotScheduler] '{game.Name}': {ConsecutiveFailuresToDisable} falhas seguidas ao achar a janela -- captura automática desativada sozinha.");
        AutoScreenshotStateChanged?.Invoke(this, (game, AutoScreenshotStateChangeKind.AutoDisabledNoWindow));
    }

    /// <summary>Internal (não private) só pra permitir os testes simularem uma captura bem-sucedida direto, sem depender de uma janela de verdade (ver AutoScreenshotSchedulerTests).</summary>
    internal void OnCaptureSucceeded(Game game, Screenshot screenshot)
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

        var hasPrevious = _captureHistory.TryGetValue(game.Id, out var previous);
        var (previousHash, sameStreak, diffStreak) = hasPrevious
            ? previous
            : (Hash: string.Empty, SameStreak: 0, DiffStreak: 0);

        // A primeira captura de um jogo (sem histórico ainda) conta como
        // início de uma possível sequência igual, não como "diferente" --
        // senão o limiar de 3 pediria 4 capturas de verdade pra disparar
        // (a primeira só "provaria" que existe, sem contar pra sequência).
        if (!hasPrevious || hash == previousHash)
        {
            sameStreak++;
            diffStreak = 0;
        }
        else
        {
            diffStreak++;
            sameStreak = 0;
        }
        _captureHistory[game.Id] = (hash, sameStreak, diffStreak);

        // Levantar e limpar o aviso pedem o MESMO nível de evidência (3
        // capturas seguidas) -- do jeito que era antes (limpava no
        // primeiro sinal de diferença), um único frame diferente no meio
        // de uma sequência travada (ex.: um frame em branco transitório
        // durante troca de estado da janela) apagava o aviso sem o
        // usuário nem chegar a ver, mesmo com o problema real continuando
        // logo em seguida. Bug real, encontrado testando com o Minecraft:
        // 8 capturas idênticas seguidas, aviso disparou e sumiu sozinho
        // ~30s depois por causa de UM frame diferente no meio.
        if (sameStreak == StaleRepeatsToWarn && !game.AutoScreenshotStaleWarning)
        {
            game.AutoScreenshotStaleWarning = true;
            _gameRepository.SetAutoScreenshotStaleWarning(game.Id, warning: true);
            FileLogger.Log($"[AutoScreenshotScheduler] '{game.Name}': {StaleRepeatsToWarn} capturas automáticas seguidas com o mesmo conteúdo -- aviso de frame travado levantado.");
            AutoScreenshotStateChanged?.Invoke(this, (game, AutoScreenshotStateChangeKind.StaleWarningRaised));
        }
        else if (diffStreak == StaleRepeatsToWarn && game.AutoScreenshotStaleWarning)
        {
            game.AutoScreenshotStaleWarning = false;
            _gameRepository.SetAutoScreenshotStaleWarning(game.Id, warning: false);
            FileLogger.Log($"[AutoScreenshotScheduler] '{game.Name}': {StaleRepeatsToWarn} capturas automáticas seguidas com conteúdo variando -- aviso de frame travado limpo.");
            AutoScreenshotStateChanged?.Invoke(this, (game, AutoScreenshotStateChangeKind.StaleWarningCleared));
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
        _captureHistory.Remove(session.GameId);
    }

    public void Dispose()
    {
        Stop();
        _processWatcher.GameStarted -= OnGameStarted;
        _processWatcher.GameStopped -= OnGameStopped;
    }
}
