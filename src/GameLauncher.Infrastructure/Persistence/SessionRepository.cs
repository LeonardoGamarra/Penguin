using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Infrastructure.Persistence;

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

    public TimeSpan GetTotalPlaytime(Guid gameId)
    {
        var sessions = GetByGame(gameId);
        var totalTicks = sessions.Sum(s => s.Duration.Ticks);
        return TimeSpan.FromTicks(totalTicks);
    }

    public void DeleteByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM game_sessions WHERE game_id = $gameId;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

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
        StartedAt = DateTime.Parse(reader.GetString(2)),
        EndedAt = reader.IsDBNull(3) ? null : DateTime.Parse(reader.GetString(3)),
    };
}
