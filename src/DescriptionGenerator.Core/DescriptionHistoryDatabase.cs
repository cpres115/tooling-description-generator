using Microsoft.Data.Sqlite;

namespace DescriptionGenerator.Core;

/// <summary>SQLite-backed log of every description an engineer has saved.</summary>
public sealed class DescriptionHistoryDatabase
{
    private readonly string _connectionString;

    public DescriptionHistoryDatabase(string databaseFilePath)
    {
        var directory = Path.GetDirectoryName(databaseFilePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseFilePath,
            // No connection pool: every call opens and closes the file, so nothing keeps it locked (the file
            // may live on a shared drive, and an IT backup or a copy should never find it held open).
            Pooling = false,
            // If another engineer is writing at the same moment, wait for them instead of failing.
            DefaultTimeout = 30,
        }.ToString();
        Initialize();
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void Initialize()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS Descriptions (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ArticleName TEXT NOT NULL,
                Variant TEXT NOT NULL DEFAULT '',
                Description TEXT NOT NULL,
                EngineerName TEXT NOT NULL,
                CreatedAtUtc TEXT NOT NULL,
                IsOverride INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS IX_Descriptions_ArticleName ON Descriptions (ArticleName);
            """;
        command.ExecuteNonQuery();
    }

    public DescriptionEntry Add(string articleName, string variant, string description, string engineerName, bool isOverride)
    {
        var createdAtUtc = DateTime.UtcNow;

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO Descriptions (ArticleName, Variant, Description, EngineerName, CreatedAtUtc, IsOverride)
            VALUES ($article, $variant, $description, $engineer, $created, $override);
            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue("$article", articleName);
        command.Parameters.AddWithValue("$variant", variant);
        command.Parameters.AddWithValue("$description", description);
        command.Parameters.AddWithValue("$engineer", engineerName);
        command.Parameters.AddWithValue("$created", createdAtUtc.ToString("o"));
        command.Parameters.AddWithValue("$override", isOverride ? 1 : 0);
        var id = Convert.ToInt32((long)command.ExecuteScalar()!);

        return new DescriptionEntry(id, articleName, variant, description, engineerName, createdAtUtc, isOverride);
    }

    /// <summary>Every saved description, newest first.</summary>
    public IReadOnlyList<DescriptionEntry> GetAll()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT Id, ArticleName, Variant, Description, EngineerName, CreatedAtUtc, IsOverride FROM Descriptions ORDER BY Id DESC";

        var results = new List<DescriptionEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new DescriptionEntry(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                DateTime.Parse(reader.GetString(5), null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime(),
                reader.GetInt32(6) != 0));
        }
        return results;
    }
}
