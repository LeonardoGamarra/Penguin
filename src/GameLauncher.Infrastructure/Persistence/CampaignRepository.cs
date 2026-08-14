using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Infrastructure.Persistence;

public class CampaignRepository : ICampaignRepository
{
    private readonly string _connectionString;

    public CampaignRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public void Add(CampaignRun run)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO campaign_runs (id, game_id, started_at, ended_at, playtime_at_start_ticks, playtime_at_end_ticks)
            VALUES ($id, $gameId, $startedAt, $endedAt, $playtimeAtStartTicks, $playtimeAtEndTicks);
            """;
        BindParameters(command, run);
        command.ExecuteNonQuery();
    }

    public void Update(CampaignRun run)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE campaign_runs SET
                started_at = $startedAt,
                ended_at = $endedAt,
                playtime_at_start_ticks = $playtimeAtStartTicks,
                playtime_at_end_ticks = $playtimeAtEndTicks
            WHERE id = $id;
            """;
        BindParameters(command, run);
        command.ExecuteNonQuery();
    }

    public CampaignRun? GetActiveByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, game_id, started_at, ended_at, playtime_at_start_ticks, playtime_at_end_ticks
            FROM campaign_runs
            WHERE game_id = $gameId AND ended_at IS NULL
            ORDER BY started_at DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadRun(reader) : null;
    }

    public IReadOnlyList<CampaignRun> GetByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, game_id, started_at, ended_at, playtime_at_start_ticks, playtime_at_end_ticks
            FROM campaign_runs
            WHERE game_id = $gameId
            ORDER BY started_at DESC;
            """;
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        using var reader = command.ExecuteReader();
        var runs = new List<CampaignRun>();
        while (reader.Read())
            runs.Add(ReadRun(reader));

        return runs;
    }

    public IReadOnlyList<CampaignRun> GetCompletedBetween(DateTime from, DateTime to)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, game_id, started_at, ended_at, playtime_at_start_ticks, playtime_at_end_ticks
            FROM campaign_runs
            WHERE ended_at IS NOT NULL AND ended_at >= $from AND ended_at < $to
            ORDER BY ended_at;
            """;
        command.Parameters.AddWithValue("$from", from.ToString("O"));
        command.Parameters.AddWithValue("$to", to.ToString("O"));

        using var reader = command.ExecuteReader();
        var runs = new List<CampaignRun>();
        while (reader.Read())
            runs.Add(ReadRun(reader));

        return runs;
    }

    public IReadOnlyList<CampaignRun> GetStartedBetween(DateTime from, DateTime to)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, game_id, started_at, ended_at, playtime_at_start_ticks, playtime_at_end_ticks
            FROM campaign_runs
            WHERE started_at >= $from AND started_at < $to
            ORDER BY started_at;
            """;
        command.Parameters.AddWithValue("$from", from.ToString("O"));
        command.Parameters.AddWithValue("$to", to.ToString("O"));

        using var reader = command.ExecuteReader();
        var runs = new List<CampaignRun>();
        while (reader.Read())
            runs.Add(ReadRun(reader));

        return runs;
    }

    public void Delete(Guid id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM campaign_runs WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        command.ExecuteNonQuery();
    }

    public void DeleteByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM campaign_runs WHERE game_id = $gameId;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        command.ExecuteNonQuery();
    }

    private static void BindParameters(SqliteCommand command, CampaignRun run)
    {
        command.Parameters.AddWithValue("$id", run.Id.ToString());
        command.Parameters.AddWithValue("$gameId", run.GameId.ToString());
        command.Parameters.AddWithValue("$startedAt", run.StartedAt.ToString("O"));
        command.Parameters.AddWithValue("$endedAt", (object?)run.EndedAt?.ToString("O") ?? DBNull.Value);
        command.Parameters.AddWithValue("$playtimeAtStartTicks", run.PlaytimeAtStart.Ticks);
        command.Parameters.AddWithValue("$playtimeAtEndTicks", (object?)run.PlaytimeAtEnd?.Ticks ?? DBNull.Value);
    }

    private static CampaignRun ReadRun(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        GameId = Guid.Parse(reader.GetString(1)),
        StartedAt = SqliteDateTime.ParseUtc(reader.GetString(2)),
        EndedAt = reader.IsDBNull(3) ? null : SqliteDateTime.ParseUtc(reader.GetString(3)),
        PlaytimeAtStart = TimeSpan.FromTicks(reader.GetInt64(4)),
        PlaytimeAtEnd = reader.IsDBNull(5) ? null : TimeSpan.FromTicks(reader.GetInt64(5)),
    };
}
