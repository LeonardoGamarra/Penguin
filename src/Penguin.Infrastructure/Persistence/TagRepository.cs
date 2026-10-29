using Microsoft.Data.Sqlite;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;

namespace Penguin.Infrastructure.Persistence;

public class TagRepository : ITagRepository
{
    private readonly string _connectionString;

    public TagRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public IReadOnlyList<Tag> GetAll()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, color FROM tags ORDER BY name COLLATE NOCASE;";

        using var reader = command.ExecuteReader();
        var tags = new List<Tag>();
        while (reader.Read())
            tags.Add(new Tag { Id = Guid.Parse(reader.GetString(0)), Name = reader.GetString(1), Color = reader.GetString(2) });

        return tags;
    }

    public void Add(Tag tag)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO tags (id, name, color) VALUES ($id, $name, $color);";
        command.Parameters.AddWithValue("$id", tag.Id.ToString());
        command.Parameters.AddWithValue("$name", tag.Name);
        command.Parameters.AddWithValue("$color", tag.Color);

        command.ExecuteNonQuery();
    }

    public void Update(Tag tag)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE tags SET name = $name, color = $color WHERE id = $id;";
        command.Parameters.AddWithValue("$id", tag.Id.ToString());
        command.Parameters.AddWithValue("$name", tag.Name);
        command.Parameters.AddWithValue("$color", tag.Color);

        command.ExecuteNonQuery();
    }

    public void Delete(Guid tagId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM screenshot_tags WHERE tag_id = $id;
            DELETE FROM tags WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", tagId.ToString());

        command.ExecuteNonQuery();
    }

    public IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> GetAssignments()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT screenshot_id, tag_id FROM screenshot_tags;";

        using var reader = command.ExecuteReader();
        var assignments = new Dictionary<Guid, List<Guid>>();
        while (reader.Read())
        {
            var screenshotId = Guid.Parse(reader.GetString(0));
            if (!assignments.TryGetValue(screenshotId, out var tagIds))
                assignments[screenshotId] = tagIds = new List<Guid>();

            tagIds.Add(Guid.Parse(reader.GetString(1)));
        }

        return assignments.ToDictionary(p => p.Key, p => (IReadOnlyList<Guid>)p.Value);
    }

    public void AddToScreenshots(Guid tagId, IEnumerable<Guid> screenshotIds)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();

        foreach (var screenshotId in screenshotIds)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT OR IGNORE INTO screenshot_tags (screenshot_id, tag_id) VALUES ($screenshotId, $tagId);";
            command.Parameters.AddWithValue("$screenshotId", screenshotId.ToString());
            command.Parameters.AddWithValue("$tagId", tagId.ToString());
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void RemoveFromScreenshots(Guid tagId, IEnumerable<Guid> screenshotIds)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();

        foreach (var screenshotId in screenshotIds)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM screenshot_tags WHERE screenshot_id = $screenshotId AND tag_id = $tagId;";
            command.Parameters.AddWithValue("$screenshotId", screenshotId.ToString());
            command.Parameters.AddWithValue("$tagId", tagId.ToString());
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }
}
