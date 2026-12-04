using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

public sealed class HistoryExamplesTests : TempFileTest
{
    private DescriptionHistoryDatabase NewDatabase() => new(TempPath(".db"));

    [Fact]
    public void NothingSavedYet_GivesNoExamples()
    {
        var examples = NewDatabase().GetExamples("BEARING", string.Empty, 10);

        Assert.Empty(examples.Entries);
        Assert.Equal(0, examples.TotalDistinct);
    }

    [Fact]
    public void OnlyTheChosenArticleName_IsReturned_NewestFirst()
    {
        var db = NewDatabase();
        db.Add("BEARING", "", "BALL 1 in", "A", false);
        db.Add("CAP", "", "DUST M8", "B", false);
        db.Add("BEARING", "", "ROLLER 2 in", "C", false);

        var examples = db.GetExamples("bearing", string.Empty, 10); // article names match regardless of case

        Assert.Equal(["ROLLER 2 in", "BALL 1 in"], examples.Entries.Select(e => e.Description));
        Assert.Equal(2, examples.TotalDistinct);
    }

    [Fact]
    public void TheSameDescriptionSavedTwice_IsListedOnce_ByItsLatestSave()
    {
        var db = NewDatabase();
        db.Add("BEARING", "", "BALL 1 in", "First", false);
        db.Add("BEARING", "", "ROLLER 2 in", "Second", false);
        db.Add("BEARING", "", "ball 1 IN", "Third", false);

        var examples = db.GetExamples("BEARING", string.Empty, 10);

        Assert.Equal(2, examples.TotalDistinct);
        Assert.Equal(["ball 1 IN", "ROLLER 2 in"], examples.Entries.Select(e => e.Description));
        Assert.Equal("Third", examples.Entries[0].EngineerName);
    }

    [Fact]
    public void TheLimitCapsTheList_ButTheTotalStillCountsEverything()
    {
        var db = NewDatabase();
        for (var i = 1; i <= 8; i++)
            db.Add("BEARING", "", $"BALL {i} in", "A", false);

        var examples = db.GetExamples("BEARING", string.Empty, 3);

        Assert.Equal(["BALL 8 in", "BALL 7 in", "BALL 6 in"], examples.Entries.Select(e => e.Description));
        Assert.Equal(8, examples.TotalDistinct);
    }

    [Fact]
    public void ChoosingAVariant_ShowsOnlyThatVariantsDescriptions()
    {
        var db = NewDatabase();
        db.Add("CABLE SHUTOFF", "CLASS: STANDARD (STD)", "STD A 0.250 in", "A", false);
        db.Add("CABLE SHUTOFF", "CLASS: MODIFIED (MOD)", "MOD B DUAL EXIT .175 in", "A", false);

        var standard = db.GetExamples("CABLE SHUTOFF", "CLASS: STANDARD (STD)", 10);
        var all = db.GetExamples("CABLE SHUTOFF", string.Empty, 10);

        Assert.Equal(["STD A 0.250 in"], standard.Entries.Select(e => e.Description));
        Assert.Equal(2, all.TotalDistinct);
    }

    [Fact]
    public void OverrideEntries_AreIncluded_AndMarkedAsSuch()
    {
        var db = NewDatabase();
        db.Add("BEARING", "", "BALL, SPECIAL 1.5 in OD", "A", isOverride: true);

        var entry = Assert.Single(db.GetExamples("BEARING", string.Empty, 10).Entries);

        Assert.True(entry.IsOverride);
    }

    [Fact]
    public void TheService_UsesTheDraftsArticleAndChosenVariant()
    {
        var articles = TempPath(".xlsx");
        TestWorkbook.Write(articles,
            ("Articles", [
                ["Article_Name", "Enabled", "Variant", "Description_Format", "Examples", "Comments"],
                ["X", "Enabled", "ONE", "[A]", null, null],
                ["X", "Enabled", "TWO", "[A]", null, null]]),
            ("Variables", [["Article_Name", "Variable", "Description"], ["X", "A", "a"]]));
        var service = new DescriptionService(articles, TempPath(".txt"), TempPath(".db"));
        var article = service.Catalog.Articles[0];

        var draft = new DescriptionDraft(article);
        draft.SelectFormat(article.Formats[0]);
        draft.SetValue("A", "ALPHA");
        service.Save(draft, "Eng");
        draft.SelectFormat(article.Formats[1]);
        draft.SetValue("A", "BETA");
        service.Save(draft, "Eng");

        Assert.Equal(["BETA"], service.GetExamples(draft).Entries.Select(e => e.Description));
        draft.SelectFormat(article.Formats[0]);
        Assert.Equal(["ALPHA"], service.GetExamples(draft).Entries.Select(e => e.Description));
    }
}
