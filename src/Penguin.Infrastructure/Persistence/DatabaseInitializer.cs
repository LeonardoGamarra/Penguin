using Microsoft.Data.Sqlite;

namespace Penguin.Infrastructure.Persistence;

/// <summary>
/// Cria o arquivo do banco e as tabelas na primeira execução.
/// Simples de propósito: sem migrations por enquanto, só CREATE TABLE IF NOT EXISTS.
/// Se o schema crescer muito, é aqui que entraria uma lib de migrations.
/// </summary>
public static class DatabaseInitializer
{
    public static string GetDefaultDatabasePath()
    {
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Penguin");

        Directory.CreateDirectory(appDataDir);
        return Path.Combine(appDataDir, "penguin.db");
    }

    public static void Initialize(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS games (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                platform TEXT NOT NULL,
                platform_game_id TEXT NOT NULL,
                executable_path TEXT,
                process_name TEXT,
                cover_image_path TEXT,
                installed_at TEXT NOT NULL,
                is_hidden INTEGER NOT NULL DEFAULT 0,
                description TEXT,
                description_fetched_at TEXT,
                description_language TEXT,
                cover_art_checked_at TEXT,
                UNIQUE(platform, platform_game_id)
            );

            CREATE TABLE IF NOT EXISTS game_sessions (
                id TEXT PRIMARY KEY,
                game_id TEXT NOT NULL REFERENCES games(id),
                started_at TEXT NOT NULL,
                ended_at TEXT
            );

            CREATE INDEX IF NOT EXISTS idx_sessions_game_id ON game_sessions(game_id);
            CREATE INDEX IF NOT EXISTS idx_sessions_started_at ON game_sessions(started_at);

            CREATE TABLE IF NOT EXISTS screenshots (
                id TEXT PRIMARY KEY,
                game_id TEXT NOT NULL REFERENCES games(id),
                taken_at TEXT NOT NULL,
                file_path TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_screenshots_game_id ON screenshots(game_id);

            CREATE TABLE IF NOT EXISTS campaign_runs (
                id TEXT PRIMARY KEY,
                game_id TEXT NOT NULL REFERENCES games(id),
                started_at TEXT NOT NULL,
                ended_at TEXT,
                playtime_at_start_ticks INTEGER NOT NULL,
                playtime_at_end_ticks INTEGER
            );

            CREATE INDEX IF NOT EXISTS idx_campaign_runs_game_id ON campaign_runs(game_id);
            CREATE INDEX IF NOT EXISTS idx_campaign_runs_ended_at ON campaign_runs(ended_at);

            CREATE TABLE IF NOT EXISTS tags (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                color TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS screenshot_tags (
                screenshot_id TEXT NOT NULL,
                tag_id TEXT NOT NULL,
                PRIMARY KEY (screenshot_id, tag_id)
            );

            CREATE INDEX IF NOT EXISTS idx_screenshot_tags_tag_id ON screenshot_tags(tag_id);

            CREATE TABLE IF NOT EXISTS imported_playtime (
                game_id TEXT PRIMARY KEY,
                ticks INTEGER NOT NULL
            );
            """;
        command.ExecuteNonQuery();

        AddColumnIfMissing(connection, table: "games", column: "is_hidden", definition: "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, table: "games", column: "description", definition: "TEXT");
        AddColumnIfMissing(connection, table: "games", column: "description_fetched_at", definition: "TEXT");
        AddColumnIfMissing(connection, table: "games", column: "cover_art_checked_at", definition: "TEXT");
        AddColumnIfMissing(connection, table: "games", column: "description_language", definition: "TEXT");
        AddColumnIfMissing(connection, table: "games", column: "auto_screenshot_enabled", definition: "INTEGER NOT NULL DEFAULT 1");
        AddColumnIfMissing(connection, table: "games", column: "auto_screenshot_disabled_reason", definition: "TEXT");
        AddColumnIfMissing(connection, table: "games", column: "auto_screenshot_stale_warning", definition: "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, table: "screenshots", column: "caption", definition: "TEXT");
        AddColumnIfMissing(connection, table: "screenshots", column: "is_favorite", definition: "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, table: "games", column: "executable_path_overridden", definition: "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, table: "games", column: "nvidia_screenshot_folder_name", definition: "TEXT");
        AddColumnIfMissing(connection, table: "games", column: "is_uninstalled", definition: "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, table: "games", column: "is_favorite", definition: "INTEGER NOT NULL DEFAULT 0");
        AddColumnIfMissing(connection, table: "games", column: "status", definition: "INTEGER NOT NULL DEFAULT 0");
    }

    /// <summary>
    /// "CREATE TABLE IF NOT EXISTS" não adiciona coluna nova numa tabela já
    /// existente (bancos criados antes dessa coluna existir) — sem uma lib
    /// de migrations, o jeito simples é checar via PRAGMA table_info e só
    /// rodar o ALTER TABLE se a coluna ainda não estiver lá.
    /// </summary>
    private static void AddColumnIfMissing(SqliteConnection connection, string table, string column, string definition)
    {
        using var checkCommand = connection.CreateCommand();
        checkCommand.CommandText = $"PRAGMA table_info({table});";
        using var reader = checkCommand.ExecuteReader();

        var columnExists = false;
        while (reader.Read())
        {
            // PRAGMA table_info: coluna 1 é o nome da coluna.
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                columnExists = true;
                break;
            }
        }
        reader.Close();

        if (columnExists)
            return;

        using var alterCommand = connection.CreateCommand();
        alterCommand.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        alterCommand.ExecuteNonQuery();
    }
}
