using GameLauncher.Core.Entities;
using GameLauncher.Infrastructure.Persistence;
using Xunit;

namespace GameLauncher.Tests;

public class ScreenshotRepositoryTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}.db");
    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    /// <summary>Usada pela galeria de Memórias -- todas as screenshots de todos os jogos, mais recente primeiro.</summary>
    [Fact]
    public void GetAll_ReturnsScreenshotsFromEveryGame_NewestFirst()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var gameA = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1" };
        var gameB = new Game { Name = "Baba Is You", Platform = Platform.Steam, PlatformGameId = "2" };
        gameRepo.Upsert(gameA);
        gameRepo.Upsert(gameB);

        var older = new Screenshot { GameId = gameA.Id, TakenAt = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc), FilePath = @"C:\shots\a1.png" };
        var newer = new Screenshot { GameId = gameB.Id, TakenAt = new DateTime(2026, 8, 14, 12, 0, 0, DateTimeKind.Utc), FilePath = @"C:\shots\b1.png" };
        screenshotRepo.Add(older);
        screenshotRepo.Add(newer);

        var all = screenshotRepo.GetAll();

        Assert.Equal(2, all.Count);
        Assert.Equal(newer.Id, all[0].Id);
        Assert.Equal(older.Id, all[1].Id);
    }

    [Fact]
    public void GetAll_WithNoScreenshots_ReturnsEmpty()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        Assert.Empty(screenshotRepo.GetAll());
    }
}
