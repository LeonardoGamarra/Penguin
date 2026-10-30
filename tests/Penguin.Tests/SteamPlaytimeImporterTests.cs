using Microsoft.Data.Sqlite;
using Penguin.Core.Entities;
using Penguin.Infrastructure.Persistence;
using Penguin.Infrastructure.Platforms.Steam;
using Xunit;

namespace Penguin.Tests;

public class SteamPlaytimeImporterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"penguin-steamhours-{Guid.NewGuid()}");
    private readonly GameRepository _games;
    private readonly SessionRepository _sessions;

    public SteamPlaytimeImporterTests()
    {
        var steamDir = Path.Combine(_dir, "steam");
        Directory.CreateDirectory(steamDir);
        var connectionString = $"Data Source={Path.Combine(_dir, "t.db")}";
        DatabaseInitializer.Initialize(connectionString);
        _games = new GameRepository(connectionString);
        _sessions = new SessionRepository(connectionString);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private string WriteLocalConfig(string userId, params (string appId, int minutes)[] apps)
    {
        var steamDir = Path.Combine(_dir, "steam");
        var configDir = Path.Combine(steamDir, "userdata", userId, "config");
        Directory.CreateDirectory(configDir);
        var body = string.Concat(apps.Select(a => $"\"{a.appId}\"\n{{\n\"LastPlayed\"\t\t\"1700000000\"\n\"Playtime\"\t\t\"{a.minutes}\"\n}}\n"));
        File.WriteAllText(Path.Combine(configDir, "localconfig.vdf"),
            "\"UserLocalConfigStore\"\n{\n\"Software\"\n{\n\"Valve\"\n{\n\"Steam\"\n{\n\"apps\"\n{\n" + body + "}\n}\n}\n}\n}\n");
        return steamDir;
    }

    private Game AddSteamGame(string appId)
    {
        var game = new Game { Name = $"Game {appId}", Platform = Platform.Steam, PlatformGameId = appId };
        _games.Upsert(game);
        return game;
    }

    [Fact]
    public void Import_AddsSteamHoursAsPriorTime_AndRepeatingDoesNotDoubleCount()
    {
        var game = AddSteamGame("10");
        var steamDir = WriteLocalConfig("1", ("10", 600));
        var importer = new SteamPlaytimeImporter(_games, _sessions, steamDir);

        var first = importer.Import();
        var second = importer.Import();

        Assert.True(first.SteamFound);
        Assert.Equal(1, first.GamesUpdated);
        Assert.Equal(TimeSpan.FromMinutes(600), _sessions.GetTotalPlaytime(game.Id));
        Assert.Equal(0, second.GamesUpdated);
        Assert.Equal(TimeSpan.FromMinutes(600), _sessions.GetTotalPlaytime(game.Id));
    }

    [Fact]
    public void Import_SubtractsTimeAlreadyTrackedByPenguin()
    {
        var game = AddSteamGame("10");
        var start = DateTime.UtcNow.AddHours(-3);
        _sessions.Add(new GameSession { GameId = game.Id, StartedAt = start, EndedAt = start.AddMinutes(100) });
        var steamDir = WriteLocalConfig("1", ("10", 600));

        new SteamPlaytimeImporter(_games, _sessions, steamDir).Import();

        Assert.Equal(TimeSpan.FromMinutes(600), _sessions.GetTotalPlaytime(game.Id));
        Assert.Equal(TimeSpan.FromMinutes(100), _sessions.GetTrackedPlaytime(game.Id));
    }

    [Fact]
    public void Import_WhenPenguinTrackedMoreThanSteam_AddsNothing_AndTakesMaxAcrossAccounts()
    {
        var more = AddSteamGame("10");
        var other = AddSteamGame("20");
        var start = DateTime.UtcNow.AddHours(-5);
        _sessions.Add(new GameSession { GameId = more.Id, StartedAt = start, EndedAt = start.AddMinutes(300) });
        WriteLocalConfig("1", ("10", 100), ("20", 50));
        var steamDir = WriteLocalConfig("2", ("20", 90));

        new SteamPlaytimeImporter(_games, _sessions, steamDir).Import();

        Assert.Equal(TimeSpan.FromMinutes(300), _sessions.GetTotalPlaytime(more.Id));
        Assert.Equal(TimeSpan.FromMinutes(90), _sessions.GetTotalPlaytime(other.Id));
    }

    [Fact]
    public void Import_WithoutSteamFolder_ReportsNotFound()
    {
        var result = new SteamPlaytimeImporter(_games, _sessions, Path.Combine(_dir, "nao-existe")).Import();

        Assert.False(result.SteamFound);
    }

    [Fact]
    public void ResetAndDelete_AlsoClearImportedTime()
    {
        var game = AddSteamGame("10");
        _sessions.SetImportedPlaytime(game.Id, TimeSpan.FromHours(5));

        _sessions.DeleteByGame(game.Id);
        Assert.Equal(TimeSpan.Zero, _sessions.GetTotalPlaytime(game.Id));

        _sessions.SetImportedPlaytime(game.Id, TimeSpan.FromHours(5));
        _sessions.DeleteAll();
        Assert.Equal(TimeSpan.Zero, _sessions.GetTotalPlaytime(game.Id));
    }
}
