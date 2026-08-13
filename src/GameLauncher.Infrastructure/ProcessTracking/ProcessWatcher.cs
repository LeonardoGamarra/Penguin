using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.ProcessTracking;

/// <summary>
/// Faz polling periódico checando quais jogos da biblioteca observada
/// estão com processo ativo. Dispara GameStarted quando um processo novo
/// aparece e GameStopped (com a sessão já fechada) quando ele some.
///
/// Poll em vez de eventos nativos do SO porque os jogos são lançados por
/// launchers de terceiros (Steam, Epic...) e não pelo nosso processo —
/// não temos como "escutar" o start deles diretamente.
/// </summary>
public class ProcessWatcher : IProcessWatcher, IDisposable
{
    private readonly TimeSpan _pollInterval;
    private System.Threading.Timer? _timer;
    private IReadOnlyList<Game> _library = Array.Empty<Game>();

    private readonly Dictionary<Guid, GameSession> _activeSessions = new();

    public event EventHandler<Game>? GameStarted;
    public event EventHandler<GameSession>? GameStopped;

    public ProcessWatcher(TimeSpan? pollInterval = null)
    {
        _pollInterval = pollInterval ?? TimeSpan.FromSeconds(5);
    }

    public void SetWatchedLibrary(IReadOnlyList<Game> library)
    {
        _library = library;
    }

    public void Start()
    {
        _timer ??= new System.Threading.Timer(_ => Poll(), null, TimeSpan.Zero, _pollInterval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void Poll()
    {
        foreach (var game in _library)
        {
            if (string.IsNullOrWhiteSpace(game.ProcessName))
                continue;

            var isRunning = IsProcessRunning(game.ProcessName);
            var hasActiveSession = _activeSessions.ContainsKey(game.Id);

            if (isRunning && !hasActiveSession)
            {
                var session = new GameSession { GameId = game.Id, StartedAt = DateTime.UtcNow };
                _activeSessions[game.Id] = session;
                GameStarted?.Invoke(this, game);
            }
            else if (!isRunning && hasActiveSession)
            {
                var session = _activeSessions[game.Id];
                session.EndedAt = DateTime.UtcNow;
                _activeSessions.Remove(game.Id);
                GameStopped?.Invoke(this, session);
            }
        }
    }

    private static bool IsProcessRunning(string processName)
    {
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(processName);
        var processes = Process.GetProcessesByName(nameWithoutExtension);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    public void Dispose() => Stop();
}
