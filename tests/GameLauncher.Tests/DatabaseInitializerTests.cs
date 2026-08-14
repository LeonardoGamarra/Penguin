using GameLauncher.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GameLauncher.Tests;

public class DatabaseInitializerTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}.db");
    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    /// <summary>
    /// "CREATE TABLE IF NOT EXISTS" não adiciona coluna nova numa tabela já
    /// existente — quem já tinha o app instalado antes da coluna is_hidden
    /// existir precisa que Initialize() rode um ALTER TABLE nela. Simula
    /// isso criando a tabela games no esquema antigo (sem is_hidden) antes
    /// de chamar Initialize().
    /// </summary>
    [Fact]
    public void Initialize_OnDatabaseFromBeforeIsHiddenExisted_AddsColumnWithoutError()
    {
        using (var connection = new SqliteConnection(ConnectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE games (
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
                """;
            command.ExecuteNonQuery();
        }

        DatabaseInitializer.Initialize(ConnectionString);

        var repo = new GameRepository(ConnectionString);
        var game = new GameLauncher.Core.Entities.Game
        {
            Name = "A Short Hike",
            Platform = GameLauncher.Core.Entities.Platform.Steam,
            PlatformGameId = "1234",
        };
        repo.Upsert(game);

        Assert.False(repo.GetAll().Single().IsHidden);
    }
}
