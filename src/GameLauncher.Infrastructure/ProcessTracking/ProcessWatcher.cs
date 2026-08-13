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

            var isRunning = IsGameProcessRunning(game);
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

    /// <summary>
    /// Confere se o jogo está rodando. O filtro inicial é pelo nome do
    /// processo (rápido), mas a confirmação é pelo caminho completo do
    /// executável — só o nome não basta, porque dois jogos diferentes podem
    /// ter processos com o mesmo nome (ex.: heurística de detecção do
    /// executável principal pegando um nome genérico, ou coincidência entre
    /// jogos de plataformas diferentes). Sem essa checagem, uma sessão podia
    /// ser atribuída ao jogo errado.
    /// </summary>
    private static bool IsGameProcessRunning(Game game)
    {
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(game.ProcessName);
        var processes = Process.GetProcessesByName(nameWithoutExtension);
        try
        {
            if (processes.Length == 0)
                return false;

            // Sem caminho do executável conhecido, não há como confirmar —
            // cai no comportamento antigo (só pelo nome) como último recurso.
            if (string.IsNullOrWhiteSpace(game.ExecutablePath))
                return true;

            foreach (var process in processes)
            {
                if (TryGetExecutablePath(process, out var path) &&
                    string.Equals(path, game.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    private static bool TryGetExecutablePath(Process process, out string? path)
    {
        try
        {
            path = process.MainModule?.FileName;
            return path is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // Acesso negado (ex.: processo de outra arquitetura/elevado) —
            // não dá pra confirmar o caminho, trata como "não é este jogo".
            path = null;
            return false;
        }
    }

    public void Dispose() => Stop();
}
