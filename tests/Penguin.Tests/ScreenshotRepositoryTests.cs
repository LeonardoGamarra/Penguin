using Penguin.Core.Entities;
using Penguin.Infrastructure.Persistence;
using Xunit;

namespace Penguin.Tests;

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

    [Fact]
    public void Add_NewScreenshot_HasNoCaptionByDefault()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);
        var screenshot = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = @"C:\shots\a1.png" };
        screenshotRepo.Add(screenshot);

        Assert.Null(screenshotRepo.GetAll().Single().Caption);
    }

    [Fact]
    public void SetCaption_PersistsText_AndSurvivesReload()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);
        var screenshot = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = @"C:\shots\a1.png" };
        screenshotRepo.Add(screenshot);

        screenshotRepo.SetCaption(screenshot.Id, "Cume da montanha, enfim!");

        Assert.Equal("Cume da montanha, enfim!", screenshotRepo.GetAll().Single().Caption);
        Assert.Equal("Cume da montanha, enfim!", screenshotRepo.GetByGame(game.Id).Single().Caption);
    }

    [Fact]
    public void SetCaption_WithWhitespace_ClearsCaptionInsteadOfStoringBlankText()
    {
        // Uma legenda em branco não é uma legenda de verdade -- deve virar
        // NULL no banco (ver ScreenshotRepository.SetCaption), não uma
        // string vazia/só-espaços guardada como se fosse texto real.
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);
        var screenshot = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = @"C:\shots\a1.png" };
        screenshotRepo.Add(screenshot);

        screenshotRepo.SetCaption(screenshot.Id, "Legenda de verdade");
        screenshotRepo.SetCaption(screenshot.Id, "   ");

        Assert.Null(screenshotRepo.GetAll().Single().Caption);
    }

    [Fact]
    public void SetFavorite_MarksOnlyTheGivenScreenshots_AndCanBeUndone()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);
        var first = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = @"C:\shots1.png" };
        var second = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow.AddMinutes(1), FilePath = @"C:\shots2.png" };
        screenshotRepo.Add(first);
        screenshotRepo.Add(second);
        Assert.All(screenshotRepo.GetAll(), s => Assert.False(s.IsFavorite));

        screenshotRepo.SetFavorite(new[] { first.Id }, true);

        Assert.True(screenshotRepo.GetByGame(game.Id).Single(s => s.Id == first.Id).IsFavorite);
        Assert.False(screenshotRepo.GetByGame(game.Id).Single(s => s.Id == second.Id).IsFavorite);

        screenshotRepo.SetFavorite(new[] { first.Id }, false);
        Assert.All(screenshotRepo.GetAll(), s => Assert.False(s.IsFavorite));
    }

    [Fact]
    public void Count_ReturnsTheTotalNumberOfScreenshots()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);
        Assert.Equal(0, screenshotRepo.Count());

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);
        screenshotRepo.Add(new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = @"C:\shots1.png" });
        screenshotRepo.Add(new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow.AddMinutes(1), FilePath = @"C:\shots2.png" });

        Assert.Equal(2, screenshotRepo.Count());
    }
}
