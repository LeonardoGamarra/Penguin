using GameLauncher.Core.Entities;
using GameLauncher.Infrastructure.Persistence;
using Xunit;

namespace GameLauncher.Tests;

public class GameRepositoryTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}.db");
    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    /// <summary>
    /// Um jogo ocultado precisa continuar oculto mesmo depois de um novo
    /// escaneamento das plataformas reencontrá-lo e chamar Upsert de novo
    /// (o scanner não sabe nem se importa se o jogo está oculto -- ele só
    /// descreve o que encontrou instalado). Se Upsert sobrescrevesse
    /// is_hidden, todo "Atualizar biblioteca" desocultaria tudo de novo.
    /// </summary>
    [Fact]
    public void Upsert_AfterSetHidden_DoesNotUndoHiddenFlag()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);
        repo.SetHidden(game.Id, isHidden: true);

        // Simula um rescan: mesmo jogo (mesma Platform+PlatformGameId), mas
        // um objeto Game novo, criado do zero pelo scanner -- IsHidden
        // default (false), como sempre é pra um jogo recém-descoberto.
        var rescannedGame = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(rescannedGame);

        var reloaded = repo.GetAll().Single();
        Assert.True(reloaded.IsHidden);
    }

    [Fact]
    public void SetHidden_ThenUnhide_TogglesBack()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        repo.SetHidden(game.Id, isHidden: true);
        Assert.True(repo.GetById(game.Id)!.IsHidden);

        repo.SetHidden(game.Id, isHidden: false);
        Assert.False(repo.GetById(game.Id)!.IsHidden);
    }

    [Fact]
    public void Upsert_NewGame_DefaultsToNotHidden()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        Assert.False(repo.GetAll().Single().IsHidden);
    }
}
