using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Infrastructure.Persistence;

public class ScreenshotRepository : IScreenshotRepository
{
    private readonly string _connectionString;

    public ScreenshotRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public void Add(Screenshot screenshot)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO screenshots (id, game_id, taken_at, file_path)
            VALUES ($id, $gameId, $takenAt, $filePath);
            """;
        command.Parameters.AddWithValue("$id", screenshot.Id.ToString());
        command.Parameters.AddWithValue("$gameId", screenshot.GameId.ToString());
        command.Parameters.AddWithValue("$takenAt", screenshot.TakenAt.ToString("O"));
        command.Parameters.AddWithValue("$filePath", screenshot.FilePath);

        command.ExecuteNonQuery();
    }

    public IReadOnlyList<Screenshot> GetByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, game_id, taken_at, file_path FROM screenshots WHERE game_id = $gameId ORDER BY taken_at DESC;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        using var reader = command.ExecuteReader();
        var screenshots = new List<Screenshot>();
        while (reader.Read())
        {
            screenshots.Add(new Screenshot
            {
                Id = Guid.Parse(reader.GetString(0)),
                GameId = Guid.Parse(reader.GetString(1)),
                TakenAt = SqliteDateTime.ParseUtc(reader.GetString(2)),
                FilePath = reader.GetString(3),
            });
        }

        return screenshots;
    }

    public IReadOnlyList<Screenshot> GetAll()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, game_id, taken_at, file_path FROM screenshots ORDER BY taken_at DESC;";

        using var reader = command.ExecuteReader();
        var screenshots = new List<Screenshot>();
        while (reader.Read())
        {
            screenshots.Add(new Screenshot
            {
                Id = Guid.Parse(reader.GetString(0)),
                GameId = Guid.Parse(reader.GetString(1)),
                TakenAt = SqliteDateTime.ParseUtc(reader.GetString(2)),
                FilePath = reader.GetString(3),
            });
        }

        return screenshots;
    }

    public void DeleteByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM screenshots WHERE game_id = $gameId;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        command.ExecuteNonQuery();
    }

    public void Delete(Guid id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM screenshots WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        command.ExecuteNonQuery();
    }
}
