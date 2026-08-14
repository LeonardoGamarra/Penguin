using Microsoft.Data.Sqlite;

namespace GameLauncher.Infrastructure.Persistence;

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
            "GameLauncher");

        Directory.CreateDirectory(appDataDir);
        return Path.Combine(appDataDir, "gamelauncher.db");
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
            """;
        command.ExecuteNonQuery();
    }
}
