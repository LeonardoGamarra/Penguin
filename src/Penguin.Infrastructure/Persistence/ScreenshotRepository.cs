using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace Penguin.Infrastructure.Persistence;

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
        command.CommandText = "SELECT id, game_id, taken_at, file_path, caption, is_favorite FROM screenshots WHERE game_id = $gameId ORDER BY taken_at DESC;";
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        using var reader = command.ExecuteReader();
        var screenshots = new List<Screenshot>();
        while (reader.Read())
            screenshots.Add(ReadScreenshot(reader));

        return screenshots;
    }

    public int Count()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM screenshots;";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public IReadOnlyList<Screenshot> GetAll()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, game_id, taken_at, file_path, caption, is_favorite FROM screenshots ORDER BY taken_at DESC;";

        using var reader = command.ExecuteReader();
        var screenshots = new List<Screenshot>();
        while (reader.Read())
            screenshots.Add(ReadScreenshot(reader));

        return screenshots;
    }

    public void SetCaption(Guid id, string? caption)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE screenshots SET caption = $caption WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        // Legenda em branco é tratada igual a "sem legenda" (NULL) -- não
        // faz sentido guardar string vazia como se fosse uma legenda de
        // verdade (ver ScreenshotCaptionWindow, que já normaliza isso).
        command.Parameters.AddWithValue("$caption", string.IsNullOrWhiteSpace(caption) ? DBNull.Value : caption);

        command.ExecuteNonQuery();
    }

    public void SetFavorite(IEnumerable<Guid> ids, bool isFavorite)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();

        foreach (var id in ids)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE screenshots SET is_favorite = $favorite WHERE id = $id;";
            command.Parameters.AddWithValue("$id", id.ToString());
            command.Parameters.AddWithValue("$favorite", isFavorite ? 1 : 0);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void UpdateFilePath(Guid id, string filePath)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE screenshots SET file_path = $filePath WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$filePath", filePath);

        command.ExecuteNonQuery();
    }

    private static Screenshot ReadScreenshot(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        GameId = Guid.Parse(reader.GetString(1)),
        TakenAt = SqliteDateTime.ParseUtc(reader.GetString(2)),
        FilePath = reader.GetString(3),
        Caption = reader.IsDBNull(4) ? null : reader.GetString(4),
        IsFavorite = reader.GetInt64(5) != 0,
    };

    public void DeleteByGame(Guid gameId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        // As ligações com tags vão junto: não há chave estrangeira com cascata no banco, então ficariam órfãs.
        command.CommandText = """
            DELETE FROM screenshot_tags WHERE screenshot_id IN (SELECT id FROM screenshots WHERE game_id = $gameId);
            DELETE FROM screenshots WHERE game_id = $gameId;
            """;
        command.Parameters.AddWithValue("$gameId", gameId.ToString());

        command.ExecuteNonQuery();
    }

    public void Delete(Guid id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM screenshot_tags WHERE screenshot_id = $id;
            DELETE FROM screenshots WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", id.ToString());

        command.ExecuteNonQuery();
    }
}
