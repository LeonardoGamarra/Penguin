using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Infrastructure.Persistence;

public class GameRepository : IGameRepository
{
    private readonly string _connectionString;

    public GameRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public void Upsert(Game game)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO games (id, name, platform, platform_game_id, executable_path, process_name, cover_image_path, installed_at, is_hidden)
            VALUES ($id, $name, $platform, $platformGameId, $executablePath, $processName, $coverImagePath, $installedAt, $isHidden)
            ON CONFLICT(platform, platform_game_id) DO UPDATE SET
                name = excluded.name,
                executable_path = excluded.executable_path,
                process_name = excluded.process_name,
                cover_image_path = excluded.cover_image_path;
            """;
        // is_hidden de propósito NÃO entra no DO UPDATE SET acima: um
        // rescan das plataformas reencontra o jogo instalado e chama
        // Upsert de novo, e isso não pode desfazer uma ocultação manual.

        command.Parameters.AddWithValue("$id", game.Id.ToString());
        command.Parameters.AddWithValue("$name", game.Name);
        command.Parameters.AddWithValue("$platform", game.Platform.ToString());
        command.Parameters.AddWithValue("$platformGameId", game.PlatformGameId);
        command.Parameters.AddWithValue("$executablePath", (object?)game.ExecutablePath ?? DBNull.Value);
        command.Parameters.AddWithValue("$processName", (object?)game.ProcessName ?? DBNull.Value);
        command.Parameters.AddWithValue("$coverImagePath", (object?)game.CoverImagePath ?? DBNull.Value);
        command.Parameters.AddWithValue("$installedAt", game.InstalledAt.ToString("O"));
        command.Parameters.AddWithValue("$isHidden", game.IsHidden ? 1 : 0);

        command.ExecuteNonQuery();
    }

    public IReadOnlyList<Game> GetAll()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, platform, platform_game_id, executable_path, process_name, cover_image_path, installed_at, is_hidden FROM games ORDER BY name;";

        using var reader = command.ExecuteReader();
        var games = new List<Game>();
        while (reader.Read())
            games.Add(ReadGame(reader));

        return games;
    }

    public Game? GetById(Guid id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, platform, platform_game_id, executable_path, process_name, cover_image_path, installed_at, is_hidden FROM games WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadGame(reader) : null;
    }

    public void Delete(Guid id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM games WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        command.ExecuteNonQuery();
    }

    public void SetHidden(Guid id, bool isHidden)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET is_hidden = $isHidden WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$isHidden", isHidden ? 1 : 0);

        command.ExecuteNonQuery();
    }

    private static Game ReadGame(SqliteDataReader reader) => new()
    {
        Id = Guid.Parse(reader.GetString(0)),
        Name = reader.GetString(1),
        Platform = Enum.Parse<Platform>(reader.GetString(2)),
        PlatformGameId = reader.GetString(3),
        ExecutablePath = reader.IsDBNull(4) ? null : reader.GetString(4),
        ProcessName = reader.IsDBNull(5) ? null : reader.GetString(5),
        CoverImagePath = reader.IsDBNull(6) ? null : reader.GetString(6),
        InstalledAt = SqliteDateTime.ParseUtc(reader.GetString(7)),
        IsHidden = reader.GetInt64(8) != 0,
    };
}
