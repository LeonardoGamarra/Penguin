using Penguin.Core.Entities;
using Penguin.Infrastructure.Persistence;
using Penguin.Infrastructure.Screenshots;
using Xunit;

namespace Penguin.Tests;

public class ScreenshotFolderMigratorTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}.db");
    private readonly string _oldRoot = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-old-{Guid.NewGuid()}");
    private readonly string _newRoot = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-new-{Guid.NewGuid()}");
    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
        if (Directory.Exists(_oldRoot))
            Directory.Delete(_oldRoot, recursive: true);
        if (Directory.Exists(_newRoot))
            Directory.Delete(_newRoot, recursive: true);
    }

    [Fact]
    public void MigrateAll_MovesFilesAndUpdatesDatabase_PreservingPerGameSubfolder()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "Baba Is You", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);

        var oldFilePath = Path.Combine(_oldRoot, "Baba Is You", "shot1.png");
        Directory.CreateDirectory(Path.GetDirectoryName(oldFilePath)!);
        File.WriteAllText(oldFilePath, "fake png bytes");

        var screenshot = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = oldFilePath, Caption = "legenda de teste" };
        screenshotRepo.Add(screenshot);
        screenshotRepo.SetCaption(screenshot.Id, screenshot.Caption);

        var result = ScreenshotFolderMigrator.MigrateAll(screenshotRepo, _oldRoot, _newRoot);

        Assert.Equal(1, result.MovedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.False(File.Exists(oldFilePath));

        var reloaded = screenshotRepo.GetAll().Single();
        var expectedNewPath = Path.Combine(_newRoot, "Baba Is You", "shot1.png");
        Assert.Equal(Path.GetFullPath(expectedNewPath), Path.GetFullPath(reloaded.FilePath));
        Assert.True(File.Exists(reloaded.FilePath));
        // A legenda é uma coluna da mesma linha, não algo ligado ao texto
        // do caminho -- sobrevive à migração sem precisar de nenhum
        // tratamento especial.
        Assert.Equal("legenda de teste", reloaded.Caption);
    }

    [Fact]
    public void MigrateAll_WithFileAlreadyDeletedManually_UpdatesPathWithoutCountingAsFailure()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "Baba Is You", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);

        // Nunca chega a existir no disco -- simula o usuário tendo
        // apagado o arquivo manualmente por fora do app.
        var missingFilePath = Path.Combine(_oldRoot, "Baba Is You", "shot-apagada.png");
        var screenshot = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = missingFilePath };
        screenshotRepo.Add(screenshot);

        var result = ScreenshotFolderMigrator.MigrateAll(screenshotRepo, _oldRoot, _newRoot);

        Assert.Equal(0, result.MovedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(1, result.TotalCount);

        var expectedNewPath = Path.Combine(_newRoot, "Baba Is You", "shot-apagada.png");
        Assert.Equal(Path.GetFullPath(expectedNewPath), Path.GetFullPath(screenshotRepo.GetAll().Single().FilePath));
    }

    [Fact]
    public void MigrateAll_IgnoresScreenshotsOutsideOldRoot()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var gameRepo = new GameRepository(ConnectionString);
        var screenshotRepo = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "Baba Is You", Platform = Platform.Steam, PlatformGameId = "1" };
        gameRepo.Upsert(game);

        // Fora da pasta raiz sendo migrada (ex.: usuário já tinha corrigido
        // manualmente antes) -- não deve ser tocada.
        var elsewhereDir = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-elsewhere-{Guid.NewGuid()}");
        var elsewhereFilePath = Path.Combine(elsewhereDir, "shot.png");
        Directory.CreateDirectory(elsewhereDir);
        File.WriteAllText(elsewhereFilePath, "fake png bytes");

        try
        {
            var screenshot = new Screenshot { GameId = game.Id, TakenAt = DateTime.UtcNow, FilePath = elsewhereFilePath };
            screenshotRepo.Add(screenshot);

            var result = ScreenshotFolderMigrator.MigrateAll(screenshotRepo, _oldRoot, _newRoot);

            Assert.Equal(0, result.TotalCount);
            Assert.True(File.Exists(elsewhereFilePath));
            Assert.Equal(elsewhereFilePath, screenshotRepo.GetAll().Single().FilePath);
        }
        finally
        {
            Directory.Delete(elsewhereDir, recursive: true);
        }
    }
}
