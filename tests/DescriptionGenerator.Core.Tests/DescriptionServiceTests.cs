using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

public sealed class DescriptionServiceTests : TempFileTest
{
    private static readonly object?[] ArticleHeader = ["Article_Name", "Enabled", "Variant", "Description_Format"];
    private static readonly object?[] VariableHeader = ["Article_Name", "Variable", "Description"];

    private (DescriptionService Service, string Workbook, string Engineers) Create(params object?[][] articleRows)
    {
        var workbook = TempPath(".xlsx");
        TestWorkbook.Write(workbook, ("Articles", [ArticleHeader, .. articleRows]), ("Variables", [VariableHeader]));
        var engineers = TempPath(".txt");
        File.WriteAllLines(engineers, ["Jane Doe"]);
        return (new DescriptionService(workbook, engineers, TempPath(".db")), workbook, engineers);
    }

    [Fact]
    public void LoadsBothDataFilesOnStartup()
    {
        var (service, _, _) = Create(["ACTUATOR", "Enabled", null, "[TYPE]"]);

        Assert.Null(service.LoadError);
        Assert.Equal(["ACTUATOR"], service.Catalog.EnabledArticles.Select(a => a.Name));
        Assert.Equal(["Jane Doe"], service.Engineers);
    }

    [Fact]
    public void Reload_IsANoOpWhileNothingChanged()
    {
        var (service, _, _) = Create(["ACTUATOR", "Enabled", null, "[TYPE]"]);

        Assert.Equal(ReloadOutcome.Unchanged, service.Reload());
    }

    [Fact]
    public void Reload_PicksUpAnEditedWorkbook()
    {
        var (service, workbook, _) = Create(["ACTUATOR", "Enabled", null, "[TYPE]"]);

        TestWorkbook.Write(workbook, ("Articles", [ArticleHeader, ["ACTUATOR", "Enabled", null, "[TYPE]"], ["CAP", "Enabled", null, "[TYPE] [FITS]"]]), ("Variables", [VariableHeader]));
        File.SetLastWriteTimeUtc(workbook, DateTime.UtcNow.AddMinutes(5)); // make the change unmistakable on coarse-timestamp file systems

        Assert.Equal(ReloadOutcome.Reloaded, service.Reload());
        Assert.Equal(["ACTUATOR", "CAP"], service.Catalog.EnabledArticles.Select(a => a.Name));
    }

    [Fact]
    public void Reload_PicksUpAnEditedEngineerList()
    {
        var (service, _, engineers) = Create(["ACTUATOR", "Enabled", null, "[TYPE]"]);

        File.WriteAllLines(engineers, ["Jane Doe", "New Hire"]);
        File.SetLastWriteTimeUtc(engineers, DateTime.UtcNow.AddMinutes(5));

        Assert.Equal(ReloadOutcome.Reloaded, service.Reload());
        Assert.Equal(["Jane Doe", "New Hire"], service.Engineers);
    }

    [Fact]
    public void Reload_WhenTheNewFileIsBroken_KeepsTheLastGoodDataAndReportsTheProblem()
    {
        var (service, workbook, _) = Create(["ACTUATOR", "Enabled", null, "[TYPE]"]);

        File.WriteAllText(workbook, "half-saved garbage");
        File.SetLastWriteTimeUtc(workbook, DateTime.UtcNow.AddMinutes(5));

        Assert.Equal(ReloadOutcome.Failed, service.Reload());
        Assert.NotNull(service.LoadError);
        Assert.Equal(["ACTUATOR"], service.Catalog.EnabledArticles.Select(a => a.Name));
    }

    [Fact]
    public void Reload_RecoversOnceTheFileIsFixed()
    {
        var (service, workbook, _) = Create(["ACTUATOR", "Enabled", null, "[TYPE]"]);
        File.WriteAllText(workbook, "garbage");
        File.SetLastWriteTimeUtc(workbook, DateTime.UtcNow.AddMinutes(5));
        service.Reload();

        TestWorkbook.Write(workbook, ("Articles", [ArticleHeader, ["CAP", "Enabled", null, "[TYPE]"]]), ("Variables", [VariableHeader]));
        File.SetLastWriteTimeUtc(workbook, DateTime.UtcNow.AddMinutes(10));

        Assert.Equal(ReloadOutcome.Reloaded, service.Reload());
        Assert.Null(service.LoadError);
        Assert.Equal(["CAP"], service.Catalog.EnabledArticles.Select(a => a.Name));
    }

    [Fact]
    public void ForcedReload_RereadsEvenWhenNothingChanged()
    {
        var (service, _, _) = Create(["ACTUATOR", "Enabled", null, "[TYPE]"]);

        Assert.Equal(ReloadOutcome.Reloaded, service.Reload(force: true));
    }

    [Fact]
    public void MissingWorkbook_DoesNotCrashStartup_ItReportsTheError()
    {
        var engineers = TempPath(".txt");
        File.WriteAllLines(engineers, ["Jane Doe"]);

        var service = new DescriptionService(TempPath(".xlsx"), engineers, TempPath(".db"));

        Assert.Contains("not found", service.LoadError);
        Assert.Empty(service.Catalog.EnabledArticles);
        Assert.Equal(["Jane Doe"], service.Engineers);
    }

    [Fact]
    public void Save_WritesTheFinalTextToHistory_AttributedToTheEngineer()
    {
        var (service, _, _) = Create(["ACTUATOR", "Enabled", null, "[TYPE] [OPT. MISC]"]);
        var draft = new DescriptionDraft(service.Catalog.EnabledArticles.Single());
        draft.SetValue("TYPE", "LINEAR");

        service.Save(draft, "Jane Doe");

        var entry = Assert.Single(service.GetHistory());
        Assert.Equal("ACTUATOR", entry.ArticleName);
        Assert.Equal("LINEAR", entry.Description);
        Assert.Equal("Jane Doe", entry.EngineerName);
    }
}
