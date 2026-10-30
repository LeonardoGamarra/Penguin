using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace Penguin.Infrastructure.Persistence;

public class SessionRepository : ISessionRepository
{
    private readonly string _connectionString;

    public SessionRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public void Add(GameSession session)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO game_sessions (id, game_id, started_at, ended_at)
            VALUES ($id, $gameId, $startedAt, $endedAt);
            """;
        BindSessionParameters(command, session);
        command.ExecuteNonQuery();
    }

    public void Update(GameSession session)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE game_sessions SET started_at = $startedAt, ended_at = $endedAt
            WHERE id = $id;
            """;
        BindSessionParameters(command, session);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<GameSession> GetByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, game_id, started_at, ended_at FROM game_sessions WHERE game_id = $gameId ORDER BY started_at DESC;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        using var reader = command.ExecuteReader();
        var sessions = new List<GameSession>();
        while (reader.Read())
            sessions.Add(ReadSession(reader));

        return sessions;
    }

    public IReadOnlyList<GameSession> GetBetween(DateTime from, DateTime to)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, game_id, started_at, ended_at FROM game_sessions
            WHERE started_at < $to AND (ended_at IS NULL OR ended_at >= $from)
            ORDER BY started_at;
            """;
        command.Parameters.AddWithValue("$from", from.ToString("O"));
        command.Parameters.AddWithValue("$to", to.ToString("O"));

        using var reader = command.ExecuteReader();
        var sessions = new List<GameSession>();
        while (reader.Read())
            sessions.Add(ReadSession(reader));

        return sessions;
    }

    public IReadOnlyDictionary<Guid, DateTime> GetLastPlayedByGame()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        // MAX sobre texto funciona porque toda data é gravada em ISO 8601
        // ("O", UTC) de tamanho fixo, que ordena igual cronologicamente.
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT game_id, MAX(COALESCE(ended_at, started_at)) FROM game_sessions GROUP BY game_id;";

        using var reader = command.ExecuteReader();
        var lastPlayed = new Dictionary<Guid, DateTime>();
        while (reader.Read())
            lastPlayed[Guid.Parse(reader.GetString(0))] = SqliteDateTime.ParseUtc(reader.GetString(1));

        return lastPlayed;
    }

    public TimeSpan GetTotalPlaytime(Guid gameId) => GetTrackedPlaytime(gameId) + GetImportedPlaytime(gameId);

    public TimeSpan GetTrackedPlaytime(Guid gameId)
    {
        var sessions = GetByGame(gameId);
        var totalTicks = sessions.Sum(s => s.Duration.Ticks);
        return TimeSpan.FromTicks(totalTicks);
    }

    private TimeSpan GetImportedPlaytime(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ticks FROM imported_playtime WHERE game_id = $gameId;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        return command.ExecuteScalar() is long ticks ? TimeSpan.FromTicks(ticks) : TimeSpan.Zero;
    }

    public void SetImportedPlaytime(Guid gameId, TimeSpan playtime)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = playtime > TimeSpan.Zero
            ? "INSERT INTO imported_playtime (game_id, ticks) VALUES ($gameId, $ticks) ON CONFLICT(game_id) DO UPDATE SET ticks = $ticks;"
            : "DELETE FROM imported_playtime WHERE game_id = $gameId;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());
        command.Parameters.AddWithValue("$ticks", playtime.Ticks);

        command.ExecuteNonQuery();
    }

    public IReadOnlyList<DailyPlaytime> GetPlaytimeByDay(DateTime localDay)
    {
        var localDayStart = localDay.Date;
        var localDayEnd = localDayStart.AddDays(1);
        var utcDayStart = localDayStart.ToUniversalTime();
        var utcDayEnd = localDayEnd.ToUniversalTime();

        var sessionsTouchingDay = GetBetween(utcDayStart, utcDayEnd);

        return AggregateByDay(sessionsTouchingDay, utcDayStart, utcDayEnd, DateTime.UtcNow);
    }

    /// <summary>
    /// Recorta cada sessão para a parte que caiu dentro de [dayStart, dayEnd)
    /// e soma por jogo — separado do acesso a banco pra ser testável sem
    /// SQLite. Sessões em andamento (EndedAt nulo) usam "now" como fim
    /// provisório.
    /// </summary>
    internal static IReadOnlyList<DailyPlaytime> AggregateByDay(
        IReadOnlyList<GameSession> sessions, DateTime dayStart, DateTime dayEnd, DateTime now)
    {
        var totals = new Dictionary<Guid, TimeSpan>();

        foreach (var session in sessions)
        {
            var clippedStart = session.StartedAt < dayStart ? dayStart : session.StartedAt;
            var sessionEnd = session.EndedAt ?? now;
            var clippedEnd = sessionEnd > dayEnd ? dayEnd : sessionEnd;

            if (clippedEnd <= clippedStart)
                continue;

            var duration = clippedEnd - clippedStart;
            totals[session.GameId] = totals.GetValueOrDefault(session.GameId) + duration;
        }

        return totals
            .Select(kv => new DailyPlaytime { GameId = kv.Key, Duration = kv.Value })
            .OrderByDescending(p => p.Duration)
            .ToList();
    }

    public void DeleteByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM game_sessions WHERE game_id = $gameId; DELETE FROM imported_playtime WHERE game_id = $gameId;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        command.ExecuteNonQuery();
    }

    public void DeleteAll()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM game_sessions; DELETE FROM imported_playtime;";
        command.ExecuteNonQuery();
    }

    private static void BindSessionParameters(SqliteCommand command, GameSession session)
    {
        command.Parameters.AddWithValue("$id", session.Id.ToString());
        command.Parameters.AddWithValue("$gameId", session.GameId.ToString());
        command.Parameters.AddWithValue("$startedAt", session.StartedAt.ToString("O"));
        command.Parameters.AddWithValue("$endedAt", (object?)session.EndedAt?.ToString("O") ?? DBNull.Value);
    }

    private static GameSession ReadSession(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        GameId = Guid.Parse(reader.GetString(1)),
        StartedAt = SqliteDateTime.ParseUtc(reader.GetString(2)),
        EndedAt = reader.IsDBNull(3) ? null : SqliteDateTime.ParseUtc(reader.GetString(3)),
    };
}
