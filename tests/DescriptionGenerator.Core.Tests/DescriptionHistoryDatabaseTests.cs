using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

public sealed class DescriptionHistoryDatabaseTests : TempFileTest
{
    [Fact]
    public void Add_StoresAnEntry_AndGetAllReturnsItWithEveryField()
    {
        var db = new DescriptionHistoryDatabase(TempPath(".db"));

        var added = db.Add("ACTUATOR", "", "LINEAR PNEUMATIC", "Jane Doe", isOverride: false);
        var all = db.GetAll();

        var entry = Assert.Single(all);
        Assert.Equal(added.Id, entry.Id);
        Assert.Equal("ACTUATOR", entry.ArticleName);
        Assert.Equal("LINEAR PNEUMATIC", entry.Description);
        Assert.Equal("Jane Doe", entry.EngineerName);
        Assert.False(entry.IsOverride);
        Assert.Equal(DateTimeKind.Utc, entry.CreatedAtUtc.Kind);
        Assert.InRange(entry.CreatedAtUtc, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public void GetAll_ReturnsNewestFirst()
    {
        var db = new DescriptionHistoryDatabase(TempPath(".db"));
        db.Add("A", "", "first", "e", false);
        db.Add("B", "", "second", "e", false);
        db.Add("C", "", "third", "e", false);

        Assert.Equal(["third", "second", "first"], db.GetAll().Select(e => e.Description));
    }

    [Fact]
    public void Add_RecordsVariantAndOverrideFlag()
    {
        var db = new DescriptionHistoryDatabase(TempPath(".db"));

        db.Add("CABLE SHUTOFF", "CLASS: STANDARD (STD)", "STD A 0.250 in", "e", false);
        db.Add("BASE", "", "HAND MADE", "e", true);
        var all = db.GetAll();

        Assert.True(all[0].IsOverride);
        Assert.Equal("CLASS: STANDARD (STD)", all[1].Variant);
    }

    [Fact]
    public void Entries_SurviveReopeningTheDatabase()
    {
        var path = TempPath(".db");
        new DescriptionHistoryDatabase(path).Add("A", "", "kept", "e", false);

        var reopened = new DescriptionHistoryDatabase(path);

        Assert.Equal("kept", Assert.Single(reopened.GetAll()).Description);
    }

    [Fact]
    public void TextWithQuotesAndUnicode_RoundTripsExactly()
    {
        var db = new DescriptionHistoryDatabase(TempPath(".db"));
        const string text = "COVER Ø2.0 in \"CUS\" 3DP; DROP TABLE Descriptions;--";

        db.Add("COVER", "", text, "Zoë O'Brien", false);

        var entry = db.GetAll().Single();
        Assert.Equal(text, entry.Description);
        Assert.Equal("Zoë O'Brien", entry.EngineerName);
    }

    [Fact]
    public void TheDatabaseFileIsNotLockedAfterUse_SoItCanBeDeletedOrCopied()
    {
        var path = TempPath(".db");
        var db = new DescriptionHistoryDatabase(path);
        db.Add("A", "", "x", "e", false);
        db.GetAll();

        File.Delete(path); // would throw if a pooled connection still held the file open

        Assert.False(File.Exists(path));
    }
}
