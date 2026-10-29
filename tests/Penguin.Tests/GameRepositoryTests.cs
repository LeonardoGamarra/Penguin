using Penguin.Core.Entities;
using Penguin.Infrastructure.Persistence;
using Xunit;

namespace Penguin.Tests;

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

    /// <summary>
    /// Mesma ideia do teste de IsHidden acima, mas pro caminho do
    /// executável: uma vez corrigido manualmente (ver SetExecutablePath),
    /// um rescan não pode sobrescrever com o que o scanner automático
    /// achar de novo -- senão a correção se perderia a cada "Atualizar
    /// biblioteca"/reabrir o app.
    /// </summary>
    [Fact]
    public void Upsert_AfterSetExecutablePath_DoesNotOverwriteManualPath()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "Project: Doors Demo", Platform = Platform.Steam, PlatformGameId = "1234", ExecutablePath = @"C:\Games\Doors\UnityCrashHandler64.exe", ProcessName = "UnityCrashHandler64.exe" };
        repo.Upsert(game);
        repo.SetExecutablePath(game.Id, @"C:\Games\Doors\DoorsDemo.exe");

        // Simula um rescan: mesmo jogo (mesma Platform+PlatformGameId), mas
        // um objeto Game novo, com o executável "errado" que a heurística
        // automática encontraria de novo.
        var rescannedGame = new Game { Name = "Project: Doors Demo", Platform = Platform.Steam, PlatformGameId = "1234", ExecutablePath = @"C:\Games\Doors\UnityCrashHandler64.exe", ProcessName = "UnityCrashHandler64.exe" };
        repo.Upsert(rescannedGame);

        var reloaded = repo.GetAll().Single();
        Assert.Equal(@"C:\Games\Doors\DoorsDemo.exe", reloaded.ExecutablePath);
        Assert.Equal("DoorsDemo.exe", reloaded.ProcessName);
        Assert.True(reloaded.ExecutablePathOverridden);
    }

    /// <summary>
    /// Fallback de SetExecutablePath pra quando o processo identificado (ver
    /// SelectProcessWindow) roda elevado e o caminho não pôde ser lido --
    /// grava só o nome, zera o caminho antigo, e protege de rescan igual
    /// SetExecutablePath (mesma ExecutablePathOverridden).
    /// </summary>
    [Fact]
    public void SetProcessNameOnly_ClearsPathAndSurvivesRescan()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "Need for Speed Rivals", Platform = Platform.Ea, PlatformGameId = "rivals", ExecutablePath = @"G:\Need for Speed Rivals\EACefSubProcess.exe", ProcessName = "EACefSubProcess.exe" };
        repo.Upsert(game);

        repo.SetProcessNameOnly(game.Id, "NFS14.exe");

        var afterSet = repo.GetById(game.Id)!;
        Assert.Null(afterSet.ExecutablePath);
        Assert.Equal("NFS14.exe", afterSet.ProcessName);
        Assert.True(afterSet.ExecutablePathOverridden);

        var rescannedGame = new Game { Name = "Need for Speed Rivals", Platform = Platform.Ea, PlatformGameId = "rivals", ExecutablePath = @"G:\Need for Speed Rivals\EACefSubProcess.exe", ProcessName = "EACefSubProcess.exe" };
        repo.Upsert(rescannedGame);

        var reloaded = repo.GetAll().Single();
        Assert.Null(reloaded.ExecutablePath);
        Assert.Equal("NFS14.exe", reloaded.ProcessName);
    }

    [Fact]
    public void Upsert_NewGame_DefaultsToExecutablePathNotOverridden()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        Assert.False(repo.GetAll().Single().ExecutablePathOverridden);
    }

    /// <summary>Cache/correção da pasta de screenshots da NVIDIA (ver NvidiaOverlayScreenshotCapturer) -- round-trip simples, sem lógica de "não sobrescrever" (diferente de ExecutablePathOverridden, essa aqui é sempre a última escrita ganha, seja do cache automático ou de uma correção manual).</summary>
    [Fact]
    public void SetNvidiaScreenshotFolderName_ThenReload_PersistsValue()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "Grand Theft Auto V", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);
        Assert.Null(repo.GetById(game.Id)!.NvidiaScreenshotFolderName);

        repo.SetNvidiaScreenshotFolderName(game.Id, "Grand Theft Auto V Enhanced");
        Assert.Equal("Grand Theft Auto V Enhanced", repo.GetById(game.Id)!.NvidiaScreenshotFolderName);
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

    /// <summary>
    /// Bug real corrigido: o scanner nunca preenche CoverImagePath (não é
    /// responsabilidade dele), então todo Game vindo de um rescan chega no
    /// Upsert com CoverImagePath nulo. Sem o COALESCE no UPDATE SET, cada
    /// "Atualizar biblioteca" apagava a capa já cacheada de todo mundo.
    /// </summary>
    [Fact]
    public void Upsert_RescanWithNullCoverPath_DoesNotEraseExistingCover()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        game.CoverImagePath = @"C:\Covers\ash.jpg";
        repo.Upsert(game); // simula o FetchMissingCoverArt salvando a capa encontrada

        // Simula um rescan: objeto novo, CoverImagePath nulo de novo.
        var rescannedGame = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(rescannedGame);

        Assert.Equal(@"C:\Covers\ash.jpg", repo.GetAll().Single().CoverImagePath);
    }

    [Fact]
    public void SaveDescription_PersistsTextAndFetchedAt_AndSurvivesRescan()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        var fetchedAt = new DateTime(2026, 8, 14, 12, 0, 0, DateTimeKind.Utc);
        repo.SaveDescription(game.Id, "Um jogo sobre escalar uma montanha.", "brazilian", fetchedAt);

        var reloaded = repo.GetAll().Single();
        Assert.Equal("Um jogo sobre escalar uma montanha.", reloaded.Description);
        Assert.Equal(fetchedAt, reloaded.DescriptionFetchedAt);
        Assert.Equal("brazilian", reloaded.DescriptionLanguage);

        // Rescan não pode apagar a descrição cacheada.
        var rescannedGame = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(rescannedGame);

        var afterRescan = repo.GetAll().Single();
        Assert.Equal("Um jogo sobre escalar uma montanha.", afterRescan.Description);
        Assert.NotNull(afterRescan.DescriptionFetchedAt);
    }

    [Fact]
    public void SaveDescription_WithNullText_StillMarksAsFetched()
    {
        // Uma busca que não achou nada também precisa ser cacheada --
        // senão fica tentando de novo toda vez que a página do jogo abre.
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "Jogo Sem Ficha", Platform = Platform.Manual, PlatformGameId = "x" };
        repo.Upsert(game);

        var fetchedAt = DateTime.UtcNow;
        repo.SaveDescription(game.Id, description: null, "brazilian", fetchedAt);

        var reloaded = repo.GetAll().Single();
        Assert.Null(reloaded.Description);
        Assert.NotNull(reloaded.DescriptionFetchedAt);
    }

    [Fact]
    public void SetCoverArtCheckedAt_PersistsAndSurvivesRescan()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "Jogo Sem Capa", Platform = Platform.Manual, PlatformGameId = "x" };
        repo.Upsert(game);

        var checkedAt = DateTime.UtcNow;
        repo.SetCoverArtCheckedAt(game.Id, checkedAt);

        var rescannedGame = new Game { Name = "Jogo Sem Capa", Platform = Platform.Manual, PlatformGameId = "x" };
        repo.Upsert(rescannedGame);

        Assert.NotNull(repo.GetAll().Single().CoverArtCheckedAt);
    }

    [Fact]
    public void Upsert_NewGame_DefaultsToAutoScreenshotEnabled()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        var reloaded = repo.GetAll().Single();
        Assert.True(reloaded.AutoScreenshotEnabled);
        Assert.Null(reloaded.AutoScreenshotDisabledReason);
        Assert.False(reloaded.AutoScreenshotStaleWarning);
    }

    [Fact]
    public void SetAutoScreenshotEnabled_PersistsFlagAndReason_AndSurvivesRescan()
    {
        // Igual à ocultação (SetHidden): um rescan das plataformas não pode
        // desfazer uma desativação de captura automática, seja ela manual
        // ou detectada sozinha pelo AutoScreenshotScheduler.
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        repo.SetAutoScreenshotEnabled(game.Id, enabled: false, reason: "NoWindow");

        var reloaded = repo.GetById(game.Id)!;
        Assert.False(reloaded.AutoScreenshotEnabled);
        Assert.Equal("NoWindow", reloaded.AutoScreenshotDisabledReason);

        var rescannedGame = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(rescannedGame);

        var afterRescan = repo.GetById(game.Id)!;
        Assert.False(afterRescan.AutoScreenshotEnabled);
        Assert.Equal("NoWindow", afterRescan.AutoScreenshotDisabledReason);
    }

    [Fact]
    public void SetAutoScreenshotEnabled_ReEnabling_ClearsReason()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        repo.SetAutoScreenshotEnabled(game.Id, enabled: false, reason: "NoWindow");
        repo.SetAutoScreenshotEnabled(game.Id, enabled: true, reason: null);

        var reloaded = repo.GetById(game.Id)!;
        Assert.True(reloaded.AutoScreenshotEnabled);
        Assert.Null(reloaded.AutoScreenshotDisabledReason);
    }

    [Fact]
    public void SetAutoScreenshotStaleWarning_TogglesBack()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        repo.SetAutoScreenshotStaleWarning(game.Id, warning: true);
        Assert.True(repo.GetById(game.Id)!.AutoScreenshotStaleWarning);

        repo.SetAutoScreenshotStaleWarning(game.Id, warning: false);
        Assert.False(repo.GetById(game.Id)!.AutoScreenshotStaleWarning);
    }

    [Fact]
    public void SetStatus_PersistsEveryValue_DefaultsToNone_AndSurvivesRescan()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "Golf With Your Friends", Platform = Platform.Steam, PlatformGameId = "431240" };
        repo.Upsert(game);
        Assert.Equal(GameStatus.None, repo.GetById(game.Id)!.Status);

        foreach (var status in Enum.GetValues<GameStatus>())
        {
            repo.SetStatus(game.Id, status);
            Assert.Equal(status, repo.GetById(game.Id)!.Status);
            Assert.Equal(status, repo.GetAll().Single().Status);
        }

        // Preferência do usuário (como IsHidden/IsFavorite): um rescan não desfaz.
        repo.SetStatus(game.Id, GameStatus.WithFriends);
        repo.Upsert(new Game { Name = "Golf With Your Friends", Platform = Platform.Steam, PlatformGameId = "431240" });
        Assert.Equal(GameStatus.WithFriends, repo.GetAll().Single().Status);
    }

    [Fact]
    public void SetFavorite_PersistsTogglesBackAndSurvivesRescan()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);
        Assert.False(repo.GetById(game.Id)!.IsFavorite);

        repo.SetFavorite(game.Id, isFavorite: true);
        Assert.True(repo.GetById(game.Id)!.IsFavorite);
        Assert.True(repo.GetAll().Single().IsFavorite);

        // Preferência do usuário (como IsHidden): um rescan não desfaz.
        repo.Upsert(new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" });
        Assert.True(repo.GetAll().Single().IsFavorite);

        repo.SetFavorite(game.Id, isFavorite: false);
        Assert.False(repo.GetById(game.Id)!.IsFavorite);
    }

    [Fact]
    public void SetUninstalled_PersistsAndTogglesBack()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);

        repo.SetUninstalled(game.Id, isUninstalled: true);
        Assert.True(repo.GetById(game.Id)!.IsUninstalled);
        Assert.True(repo.GetAll().Single().IsUninstalled);

        repo.SetUninstalled(game.Id, isUninstalled: false);
        Assert.False(repo.GetById(game.Id)!.IsUninstalled);
    }

    /// <summary>
    /// Ao contrário de IsHidden (preferência do usuário, protegida de
    /// rescans -- ver Upsert_AfterSetHidden_DoesNotUndoHiddenFlag acima),
    /// IsUninstalled é um fato que o scanner observa diretamente: se ele
    /// reencontra o jogo instalado, isso é prova suficiente de que não
    /// está mais desinstalado, e Upsert deve desmarcar sozinho.
    /// </summary>
    [Fact]
    public void Upsert_AfterSetUninstalled_ClearsUninstalledFlag()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var repo = new GameRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(game);
        repo.SetUninstalled(game.Id, isUninstalled: true);

        // Simula um rescan: mesmo jogo (mesma Platform+PlatformGameId), mas
        // um objeto Game novo, criado do zero pelo scanner que o
        // reencontrou instalado.
        var rescannedGame = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1234" };
        repo.Upsert(rescannedGame);

        var reloaded = repo.GetAll().Single();
        Assert.False(reloaded.IsUninstalled);
    }
}
