using Microsoft.Data.Sqlite;
using Penguin.Core.Entities;
using Penguin.Infrastructure.Persistence;
using Xunit;

namespace Penguin.Tests;

public class HistoryTransferServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"penguin-history-{Guid.NewGuid()}");

    public HistoryTransferServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Uma "máquina": banco próprio com repositórios e o serviço de transferência.</summary>
    private sealed class Machine
    {
        public Machine(string dbPath)
        {
            var connectionString = $"Data Source={dbPath}";
            DatabaseInitializer.Initialize(connectionString);
            Games = new GameRepository(connectionString);
            Sessions = new SessionRepository(connectionString);
            Campaigns = new CampaignRepository(connectionString);
            Service = new HistoryTransferService(Games, Sessions, Campaigns);
        }

        public GameRepository Games { get; }
        public SessionRepository Sessions { get; }
        public CampaignRepository Campaigns { get; }
        public HistoryTransferService Service { get; }

        public Game AddGame(string name, Platform platform, string platformGameId)
        {
            var game = new Game { Name = name, Platform = platform, PlatformGameId = platformGameId };
            Games.Upsert(game);
            // Upsert pode ter mantido um Id existente; relê pelo par plataforma + id.
            return Games.GetAll().Single(g => g.Platform == platform && g.PlatformGameId == platformGameId);
        }
    }

    private Machine NewMachine(string name) => new(Path.Combine(_dir, $"{name}.db"));

    private static readonly DateTime Day = new(2026, 9, 10, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ExportThenImport_CarriesSessionsCampaignsAndMarks_ToAnotherMachine()
    {
        var a = NewMachine("a");
        var hades = a.AddGame("Hades", Platform.Steam, "1145360");
        a.Sessions.Add(new GameSession { GameId = hades.Id, StartedAt = Day, EndedAt = Day.AddHours(2) });
        a.Sessions.Add(new GameSession { GameId = hades.Id, StartedAt = Day.AddDays(1), EndedAt = Day.AddDays(1).AddMinutes(30) });
        a.Campaigns.Add(new CampaignRun
        {
            GameId = hades.Id, StartedAt = Day, EndedAt = Day.AddDays(3),
            PlaytimeAtStart = TimeSpan.Zero, PlaytimeAtEnd = TimeSpan.FromHours(10),
        });
        a.Games.SetFavorite(hades.Id, true);
        a.Games.SetStatus(hades.Id, GameStatus.Completed);
        a.Games.SetHidden(hades.Id, true);

        var path = Path.Combine(_dir, "history.json");
        var exported = a.Service.Export(path);
        Assert.Equal(1, exported.Games);
        Assert.Equal(2, exported.Sessions);
        Assert.Equal(1, exported.Campaigns);

        var b = NewMachine("b");
        var hadesB = b.AddGame("Hades", Platform.Steam, "1145360"); // Id diferente do da máquina A
        Assert.NotEqual(hades.Id, hadesB.Id);

        var result = b.Service.Import(path);

        Assert.Equal(1, result.GamesMatched);
        Assert.Empty(result.GamesNotFound);
        Assert.Equal(2, result.SessionsAdded);
        Assert.Equal(1, result.CampaignsAdded);

        Assert.Equal(TimeSpan.FromHours(2.5), b.Sessions.GetTotalPlaytime(hadesB.Id));
        var run = Assert.Single(b.Campaigns.GetByGame(hadesB.Id));
        Assert.Equal(TimeSpan.FromHours(10), run.PlaytimeAtEnd);
        var reloaded = b.Games.GetById(hadesB.Id)!;
        Assert.True(reloaded.IsFavorite);
        Assert.True(reloaded.IsHidden);
        Assert.Equal(GameStatus.Completed, reloaded.Status);
    }

    [Fact]
    public void Import_SameFileTwice_DoesNotDuplicate()
    {
        var a = NewMachine("a");
        var game = a.AddGame("Hades", Platform.Steam, "1");
        a.Sessions.Add(new GameSession { GameId = game.Id, StartedAt = Day, EndedAt = Day.AddHours(1) });
        a.Campaigns.Add(new CampaignRun { GameId = game.Id, StartedAt = Day, EndedAt = Day.AddDays(1), PlaytimeAtStart = TimeSpan.Zero, PlaytimeAtEnd = TimeSpan.FromHours(1) });
        var path = Path.Combine(_dir, "history.json");
        a.Service.Export(path);

        var b = NewMachine("b");
        var target = b.AddGame("Hades", Platform.Steam, "1");
        b.Service.Import(path);
        var second = b.Service.Import(path);

        Assert.Equal(0, second.SessionsAdded);
        Assert.Equal(1, second.SessionsSkipped);
        Assert.Equal(0, second.CampaignsAdded);
        Assert.Equal(1, second.CampaignsSkipped);
        Assert.Single(b.Sessions.GetByGame(target.Id));
        Assert.Single(b.Campaigns.GetByGame(target.Id));
    }

    [Fact]
    public void Import_MergesWithExistingHistory_KeepingBothSides()
    {
        var a = NewMachine("a");
        var gameA = a.AddGame("Hades", Platform.Steam, "1");
        a.Sessions.Add(new GameSession { GameId = gameA.Id, StartedAt = Day, EndedAt = Day.AddHours(1) });
        var path = Path.Combine(_dir, "history.json");
        a.Service.Export(path);

        var b = NewMachine("b");
        var gameB = b.AddGame("Hades", Platform.Steam, "1");
        b.Sessions.Add(new GameSession { GameId = gameB.Id, StartedAt = Day.AddDays(5), EndedAt = Day.AddDays(5).AddHours(3) });
        b.Games.SetStatus(gameB.Id, GameStatus.Playing);
        b.Service.Import(path);

        Assert.Equal(TimeSpan.FromHours(4), b.Sessions.GetTotalPlaytime(gameB.Id));
        // O status que o usuário já tinha aqui não é trocado pelo do arquivo.
        Assert.Equal(GameStatus.Playing, b.Games.GetById(gameB.Id)!.Status);
    }

    [Fact]
    public void Import_ManualGame_MatchesByName_AndUnknownGamesAreReported()
    {
        var a = NewMachine("a");
        var manualA = a.AddGame("Meu Jogo", Platform.Manual, @"C:\Jogos\meu.exe");
        var steamA = a.AddGame("Outro", Platform.Steam, "99");
        a.Sessions.Add(new GameSession { GameId = manualA.Id, StartedAt = Day, EndedAt = Day.AddHours(1) });
        a.Sessions.Add(new GameSession { GameId = steamA.Id, StartedAt = Day, EndedAt = Day.AddHours(1) });
        var path = Path.Combine(_dir, "history.json");
        a.Service.Export(path);

        var b = NewMachine("b");
        var manualB = b.AddGame("meu jogo", Platform.Manual, @"D:\Games\meu.exe"); // outro caminho, nome com caixa diferente
        var result = b.Service.Import(path);

        Assert.Equal(1, result.GamesMatched);
        Assert.Equal(new[] { "Outro" }, result.GamesNotFound);
        Assert.Single(b.Sessions.GetByGame(manualB.Id));
    }

    [Fact]
    public void Import_InvalidFile_ThrowsInvalidDataException()
    {
        var b = NewMachine("b");
        var notJson = Path.Combine(_dir, "lixo.json");
        File.WriteAllText(notJson, "isso não é json");
        var otherApp = Path.Combine(_dir, "outro.json");
        File.WriteAllText(otherApp, """{ "app": "Outro", "formatVersion": 1, "games": [] }""");
        var newer = Path.Combine(_dir, "novo.json");
        File.WriteAllText(newer, """{ "app": "Penguin", "formatVersion": 99, "games": [] }""");

        Assert.Throws<InvalidDataException>(() => b.Service.Import(notJson));
        Assert.Throws<InvalidDataException>(() => b.Service.Import(otherApp));
        Assert.Throws<InvalidDataException>(() => b.Service.Import(newer));
    }


    [Fact]
    public void Restore_ReplacesDatabaseOnNextStartup_KeepingASafetyCopyOfTheCurrentOne()
    {
        var dbPath = Path.Combine(_dir, "penguin.db");
        var backups = Path.Combine(_dir, "Backups");

        var machine = new Machine(dbPath);
        machine.AddGame("Hades", Platform.Steam, "1");
        var backupPath = DatabaseBackupService.CreateIfDue(dbPath, backups)!;

        // Depois do backup o banco muda (o que a restauração deve desfazer).
        machine.AddGame("Celeste", Platform.Steam, "2");
        Assert.Equal(2, machine.Games.GetAll().Count);

        DatabaseBackupService.PrepareRestore(backupPath, dbPath);
        Assert.Equal(2, machine.Games.GetAll().Count); // o banco em uso ainda não foi tocado

        SqliteConnection.ClearAllPools(); // o app fecha antes da próxima abertura
        Assert.True(DatabaseBackupService.ApplyPendingRestore(dbPath, backups));

        Assert.Equal(new[] { "Hades" }, new GameRepository($"Data Source={dbPath}").GetAll().Select(g => g.Name));
        Assert.False(File.Exists(dbPath + ".restore"));

        var safetyCopy = Assert.Single(Directory.GetFiles(backups, "antes-da-restauracao-*.db"));
        Assert.Equal(2, new GameRepository($"Data Source={safetyCopy}").GetAll().Count);
        // A cópia de segurança não entra na rotação dos backups automáticos.
        Assert.Single(DatabaseBackupService.ListBackups(backups));
    }

    [Fact]
    public void Restore_WithoutPendingRequest_DoesNothing()
    {
        var dbPath = Path.Combine(_dir, "penguin.db");
        _ = new Machine(dbPath);

        Assert.False(DatabaseBackupService.ApplyPendingRestore(dbPath, Path.Combine(_dir, "Backups")));
    }

    [Fact]
    public void PrepareRestore_FileThatIsNotAPenguinDatabase_ThrowsAndLeavesNothingPending()
    {
        var dbPath = Path.Combine(_dir, "penguin.db");
        _ = new Machine(dbPath);
        var notADatabase = Path.Combine(_dir, "lixo.db");
        File.WriteAllText(notADatabase, "isso não é um banco sqlite");

        Assert.Throws<InvalidDataException>(() => DatabaseBackupService.PrepareRestore(notADatabase, dbPath));
        Assert.False(File.Exists(dbPath + ".restore"));
    }
    [Fact]
    public void Backup_CreatesCopyOnlyWhenDue_AndKeepsTheLastOnes()
    {
        var dbPath = Path.Combine(_dir, "penguin.db");
        var machine = new Machine(dbPath);
        machine.AddGame("Hades", Platform.Steam, "1");
        var backups = Path.Combine(_dir, "Backups");

        var first = DatabaseBackupService.CreateIfDue(dbPath, backups, keep: 3);
        Assert.NotNull(first);
        Assert.True(File.Exists(first));

        // Logo em seguida ainda não é hora de outra cópia.
        Assert.Null(DatabaseBackupService.CreateIfDue(dbPath, backups, keep: 3));

        // A cópia é um banco legível com o mesmo conteúdo.
        var copy = new GameRepository($"Data Source={first}");
        Assert.Single(copy.GetAll());

        // Com intervalo zero cada chamada cria uma; só as 3 mais recentes ficam.
        for (var i = 0; i < 4; i++)
        {
            Thread.Sleep(1100); // o nome carrega segundos
            DatabaseBackupService.CreateIfDue(dbPath, backups, keep: 3, minInterval: TimeSpan.Zero);
        }

        Assert.Equal(3, DatabaseBackupService.ListBackups(backups).Count);
    }
}
