using Microsoft.Data.Sqlite;
using Penguin.Core.Entities;
using Penguin.Infrastructure.Persistence;
using Xunit;

namespace Penguin.Tests;

public class TagRepositoryTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}.db");
    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    private (TagRepository tags, ScreenshotRepository screenshots, Screenshot first, Screenshot second) Setup()
    {
        DatabaseInitializer.Initialize(ConnectionString);
        var games = new GameRepository(ConnectionString);
        var screenshots = new ScreenshotRepository(ConnectionString);

        var game = new Game { Name = "A Short Hike", Platform = Platform.Steam, PlatformGameId = "1" };
        games.Upsert(game);

        var first = new Screenshot { GameId = game.Id, TakenAt = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc), FilePath = @"C:\shots\1.png" };
        var second = new Screenshot { GameId = game.Id, TakenAt = new DateTime(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc), FilePath = @"C:\shots\2.png" };
        screenshots.Add(first);
        screenshots.Add(second);

        return (new TagRepository(ConnectionString), screenshots, first, second);
    }

    [Fact]
    public void Add_ThenGetAll_ReturnsTagsAlphabetically_IgnoringCase()
    {
        var (tags, _, _, _) = Setup();
        tags.Add(new Tag { Name = "paisagem", Color = "#3B82F6" });
        tags.Add(new Tag { Name = "Boss fight", Color = "#E0558A" });

        var all = tags.GetAll();

        Assert.Equal(new[] { "Boss fight", "paisagem" }, all.Select(t => t.Name));
        Assert.Equal("#E0558A", all[0].Color);
    }

    [Fact]
    public void Add_DuplicateNameDifferingOnlyInCase_Throws()
    {
        var (tags, _, _, _) = Setup();
        tags.Add(new Tag { Name = "Paisagem", Color = "#3B82F6" });

        Assert.Throws<SqliteException>(() => tags.Add(new Tag { Name = "paisagem", Color = "#E0558A" }));
    }

    [Fact]
    public void Update_ChangesNameAndColor()
    {
        var (tags, _, _, _) = Setup();
        var tag = new Tag { Name = "bug", Color = "#3B82F6" };
        tags.Add(tag);

        tag.Name = "bug engraçado";
        tag.Color = "#1F9D6B";
        tags.Update(tag);

        var reloaded = tags.GetAll().Single();
        Assert.Equal("bug engraçado", reloaded.Name);
        Assert.Equal("#1F9D6B", reloaded.Color);
    }

    [Fact]
    public void AddToScreenshots_IsIdempotent_AndGetAssignmentsGroupsByScreenshot()
    {
        var (tags, _, first, second) = Setup();
        var tagA = new Tag { Name = "a", Color = "#3B82F6" };
        var tagB = new Tag { Name = "b", Color = "#E0558A" };
        tags.Add(tagA);
        tags.Add(tagB);

        tags.AddToScreenshots(tagA.Id, new[] { first.Id, second.Id });
        tags.AddToScreenshots(tagA.Id, new[] { first.Id });
        tags.AddToScreenshots(tagB.Id, new[] { first.Id });

        var assignments = tags.GetAssignments();

        Assert.Equal(2, assignments[first.Id].Count);
        Assert.Contains(tagA.Id, assignments[first.Id]);
        Assert.Contains(tagB.Id, assignments[first.Id]);
        Assert.Equal(new[] { tagA.Id }, assignments[second.Id]);
    }

    [Fact]
    public void RemoveFromScreenshots_OnlyRemovesTheGivenLinks()
    {
        var (tags, _, first, second) = Setup();
        var tag = new Tag { Name = "a", Color = "#3B82F6" };
        tags.Add(tag);
        tags.AddToScreenshots(tag.Id, new[] { first.Id, second.Id });

        tags.RemoveFromScreenshots(tag.Id, new[] { first.Id });

        var assignments = tags.GetAssignments();
        Assert.False(assignments.ContainsKey(first.Id));
        Assert.Equal(new[] { tag.Id }, assignments[second.Id]);
    }

    [Fact]
    public void Delete_RemovesTheTagAndItsLinks_ButNotTheScreenshots()
    {
        var (tags, screenshots, first, _) = Setup();
        var tag = new Tag { Name = "a", Color = "#3B82F6" };
        tags.Add(tag);
        tags.AddToScreenshots(tag.Id, new[] { first.Id });

        tags.Delete(tag.Id);

        Assert.Empty(tags.GetAll());
        Assert.Empty(tags.GetAssignments());
        Assert.Equal(2, screenshots.GetAll().Count);
    }

    [Fact]
    public void DeletingAScreenshot_RemovesItsTagLinks()
    {
        var (tags, screenshots, first, second) = Setup();
        var tag = new Tag { Name = "a", Color = "#3B82F6" };
        tags.Add(tag);
        tags.AddToScreenshots(tag.Id, new[] { first.Id, second.Id });

        screenshots.Delete(first.Id);

        var assignments = tags.GetAssignments();
        Assert.False(assignments.ContainsKey(first.Id));
        Assert.True(assignments.ContainsKey(second.Id));
        Assert.Single(tags.GetAll());
    }

    [Fact]
    public void DeletingAGamesScreenshots_RemovesTheirTagLinks()
    {
        var (tags, screenshots, first, second) = Setup();
        var tag = new Tag { Name = "a", Color = "#3B82F6" };
        tags.Add(tag);
        tags.AddToScreenshots(tag.Id, new[] { first.Id, second.Id });

        screenshots.DeleteByGame(first.GameId);

        Assert.Empty(tags.GetAssignments());
    }
}
