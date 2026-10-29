using System.IO;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace Penguin.Infrastructure.Persistence;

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
                executable_path = CASE WHEN games.executable_path_overridden = 1 THEN games.executable_path ELSE excluded.executable_path END,
                process_name = CASE WHEN games.executable_path_overridden = 1 THEN games.process_name ELSE excluded.process_name END,
                cover_image_path = COALESCE(excluded.cover_image_path, games.cover_image_path),
                is_uninstalled = 0;
            """;
        // is_uninstalled SEMPRE volta a 0 aqui, ao contrário de is_hidden
        // (ver comentário abaixo): "instalado" é um fato que o próprio
        // scanner acabou de observar (achou o jogo de novo), não uma
        // preferência do usuário -- reencontrar o jogo instalado é prova
        // suficiente de que ele não está mais desinstalado. Ver
        // Game.IsUninstalled.
        //
        // is_hidden de propósito NÃO entra no DO UPDATE SET acima: um
        // rescan das plataformas reencontra o jogo instalado e chama
        // Upsert de novo, e isso não pode desfazer uma ocultação manual.
        // Mesma ideia pro CASE em executable_path/process_name: uma vez
        // corrigidos manualmente (ver SetExecutablePath), o scanner não
        // pode mais sobrescrever com a heurística automática -- senão a
        // correção se perderia no próximo "Atualizar biblioteca"/reabrir
        // o app.
        // description/description_fetched_at/cover_art_checked_at também
        // ficam de fora: só SaveDescription/SetCoverArtCheckedAt escrevem
        // neles, o scanner nem sabe que existem.
        //
        // cover_image_path usa COALESCE em vez de sobrescrever direto: o
        // scanner nunca preenche esse campo (não é responsabilidade dele),
        // então todo Game vindo de um rescan chega aqui com CoverImagePath
        // nulo -- sem o COALESCE, cada "Atualizar biblioteca" apagava a
        // capa já encontrada e cacheada de TODOS os jogos, obrigando o
        // FetchMissingCoverArt a reprocessar a biblioteca inteira sempre
        // (o cache em disco evitava o download de novo, mas não o
        // trabalho de checar cada jogo um por um). O COALESCE preserva o
        // valor já salvo quando quem está chamando Upsert não sabe de
        // nenhum novo (só o próprio FetchMissingCoverArt sabe, e é ele
        // quem de fato passa um CoverImagePath não-nulo pra sobrescrever.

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
        command.CommandText = "SELECT id, name, platform, platform_game_id, executable_path, process_name, cover_image_path, installed_at, is_hidden, description, description_fetched_at, cover_art_checked_at, description_language, auto_screenshot_enabled, auto_screenshot_disabled_reason, auto_screenshot_stale_warning, executable_path_overridden, nvidia_screenshot_folder_name, is_uninstalled, is_favorite, status FROM games ORDER BY name;";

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
        command.CommandText = "SELECT id, name, platform, platform_game_id, executable_path, process_name, cover_image_path, installed_at, is_hidden, description, description_fetched_at, cover_art_checked_at, description_language, auto_screenshot_enabled, auto_screenshot_disabled_reason, auto_screenshot_stale_warning, executable_path_overridden, nvidia_screenshot_folder_name, is_uninstalled, is_favorite, status FROM games WHERE id = $id;";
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

    public void SaveDescription(Guid id, string? description, string language, DateTime fetchedAtUtc)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET description = $description, description_language = $language, description_fetched_at = $fetchedAt WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$description", (object?)description ?? DBNull.Value);
        command.Parameters.AddWithValue("$language", language);
        command.Parameters.AddWithValue("$fetchedAt", fetchedAtUtc.ToString("O"));

        command.ExecuteNonQuery();
    }

    public void SetCoverArtCheckedAt(Guid id, DateTime checkedAtUtc)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET cover_art_checked_at = $checkedAt WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$checkedAt", checkedAtUtc.ToString("O"));

        command.ExecuteNonQuery();
    }

    public void SetAutoScreenshotEnabled(Guid id, bool enabled, string? reason)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET auto_screenshot_enabled = $enabled, auto_screenshot_disabled_reason = $reason WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$enabled", enabled ? 1 : 0);
        command.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);

        command.ExecuteNonQuery();
    }

    public void SetAutoScreenshotStaleWarning(Guid id, bool warning)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET auto_screenshot_stale_warning = $warning WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$warning", warning ? 1 : 0);

        command.ExecuteNonQuery();
    }

    public void SetExecutablePath(Guid id, string executablePath)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET executable_path = $executablePath, process_name = $processName, executable_path_overridden = 1 WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$executablePath", executablePath);
        command.Parameters.AddWithValue("$processName", Path.GetFileName(executablePath));

        command.ExecuteNonQuery();
    }

    public void SetProcessNameOnly(Guid id, string processName)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET executable_path = NULL, process_name = $processName, executable_path_overridden = 1 WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$processName", processName);

        command.ExecuteNonQuery();
    }

    public void SetStatus(Guid id, GameStatus status)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET status = $status WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$status", (int)status);

        command.ExecuteNonQuery();
    }

    public void SetFavorite(Guid id, bool isFavorite)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET is_favorite = $isFavorite WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$isFavorite", isFavorite ? 1 : 0);

        command.ExecuteNonQuery();
    }

    public void SetUninstalled(Guid id, bool isUninstalled)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET is_uninstalled = $isUninstalled WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$isUninstalled", isUninstalled ? 1 : 0);

        command.ExecuteNonQuery();
    }

    public void SetNvidiaScreenshotFolderName(Guid id, string? folderName)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE games SET nvidia_screenshot_folder_name = $folderName WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$folderName", (object?)folderName ?? DBNull.Value);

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
        Description = reader.IsDBNull(9) ? null : reader.GetString(9),
        DescriptionFetchedAt = reader.IsDBNull(10) ? null : SqliteDateTime.ParseUtc(reader.GetString(10)),
        CoverArtCheckedAt = reader.IsDBNull(11) ? null : SqliteDateTime.ParseUtc(reader.GetString(11)),
        DescriptionLanguage = reader.IsDBNull(12) ? null : reader.GetString(12),
        AutoScreenshotEnabled = reader.GetInt64(13) != 0,
        AutoScreenshotDisabledReason = reader.IsDBNull(14) ? null : reader.GetString(14),
        AutoScreenshotStaleWarning = reader.GetInt64(15) != 0,
        ExecutablePathOverridden = reader.GetInt64(16) != 0,
        NvidiaScreenshotFolderName = reader.IsDBNull(17) ? null : reader.GetString(17),
        IsUninstalled = reader.GetInt64(18) != 0,
        IsFavorite = reader.GetInt64(19) != 0,
        Status = (GameStatus)reader.GetInt64(20),
    };
}
