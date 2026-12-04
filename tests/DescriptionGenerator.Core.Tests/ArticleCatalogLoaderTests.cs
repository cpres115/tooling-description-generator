using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

public sealed class ArticleCatalogLoaderTests : TempFileTest
{
    private static readonly object?[] ArticleHeader = ["Article_Name", "Enabled", "Variant", "Description_Format", "Examples", "Comments"];
    private static readonly object?[] VariableHeader = ["Article_Name", "Variable", "Description"];

    private string Workbook(object?[][] articles, object?[][] variables, string articlesSheet = "Articles", string variablesSheet = "Variables")
    {
        var path = TempPath(".xlsx");
        TestWorkbook.Write(path, (articlesSheet, articles), (variablesSheet, variables));
        return path;
    }

    [Fact]
    public void Load_ReadsArticlesVariablesAndExamples()
    {
        var path = Workbook(
            [ArticleHeader, ["ACTUATOR", "Enabled", null, "[TYPE] [DRIVE] [OPT. MISC]", "ACTUATOR LINEAR PNEUMATIC 16 x 50 mm\nACTUATOR ROTARY ELECTRIC 24 VDC", "a note"]],
            [VariableHeader, ["ACTUATOR", "TYPE", "LINEAR, ROTATIONAL"], ["ACTUATOR", "DRIVE", "ELECTRIC, ETC."], ["ACTUATOR", "MISC", "ANYTHING"]]);

        var catalog = ArticleCatalogLoader.Load(path);

        var actuator = Assert.Single(catalog.Articles);
        Assert.True(actuator.IsEnabled);
        var format = Assert.Single(actuator.Formats);
        Assert.Equal(["TYPE", "DRIVE", "MISC"], format.Template!.Variables.Select(v => v.Name));
        Assert.Equal(2, format.Examples.Count);
        Assert.Equal("a note", actuator.Comments);
        Assert.Equal("LINEAR, ROTATIONAL", actuator.GetVariableDescription("type"));
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void Load_OnlyEnabledArticlesAreSelectable_AndTheyAreSortedAlphabetically()
    {
        var path = Workbook(
            [ArticleHeader,
             ["CAP", "Enabled", null, "[TYPE]", null, null],
             ["BOLT", "Disabled", null, "TBD", null, "use SCREW"],
             ["ACTUATOR", "Enabled", null, "[TYPE]", null, null]],
            [VariableHeader, ["CAP", "TYPE", "t"], ["ACTUATOR", "TYPE", "t"]]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Equal(["ACTUATOR", "CAP"], catalog.EnabledArticles.Select(a => a.Name));
        Assert.Equal(3, catalog.Articles.Count);
    }

    [Theory]
    [InlineData("Enabled", true)]
    [InlineData("enabled", true)]
    [InlineData("TRUE", true)]
    [InlineData("Yes", true)]
    [InlineData("1", true)]
    [InlineData("Disabled", false)]
    [InlineData("FALSE", false)]
    [InlineData("No", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    public void Load_UnderstandsManyWaysOfWritingEnabled(string text, bool expected)
    {
        var path = Workbook([ArticleHeader, ["X", text, null, "TBD", null, null]], [VariableHeader]);

        Assert.Equal(expected, ArticleCatalogLoader.Load(path).Articles.Single().IsEnabled);
    }

    [Fact]
    public void Load_RealExcelBooleanCells_AreUnderstood()
    {
        // The original list stored Enabled as real TRUE/FALSE cells.
        var path = Workbook([ArticleHeader, ["ON", true, null, "[A]", null, null], ["OFF", false, null, "[A]", null, null]], [VariableHeader]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Equal(["ON"], catalog.EnabledArticles.Select(a => a.Name));
    }

    [Fact]
    public void Load_NumericEnabledCells_AreUnderstood()
    {
        var path = Workbook([ArticleHeader, ["ON", 1, null, "[A]", null, null], ["OFF", 0, null, "[A]", null, null]], [VariableHeader]);

        Assert.Equal(["ON"], ArticleCatalogLoader.Load(path).EnabledArticles.Select(a => a.Name));
    }

    [Fact]
    public void Load_UnrecognizedEnabledValue_IsTreatedAsDisabled_AndReported()
    {
        var path = Workbook([ArticleHeader, ["X", "Maybe", null, "[A]", null, null]], [VariableHeader]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Empty(catalog.EnabledArticles);
        Assert.Contains(catalog.Issues, i => i.Contains("Maybe") && i.Contains("row 2"));
    }

    [Fact]
    public void Load_ColumnsCanBeReordered_AndExtraColumnsAndASpacerRowAreTolerated()
    {
        var path = Workbook(
            [["Notes to self", "Description_Format", "Enabled", "Article_Name", "Variant"],
             ["x", "[A]", "Enabled", "FIRST", null],
             [null, null, null, null, null],
             ["y", "[B]", "Enabled", "SECOND", null]],
            [["Description", "Variable", "Article_Name"], ["help a", "A", "FIRST"], ["help b", "B", "SECOND"]]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Equal(["FIRST", "SECOND"], catalog.EnabledArticles.Select(a => a.Name));
        Assert.Equal("help b", catalog.Articles[1].GetVariableDescription("B"));
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void Load_HeadersMatchRegardlessOfCaseSpacesAndUnderscores_AndFormatIsAnAliasForDescriptionFormat()
    {
        var path = Workbook(
            [["article name", "ENABLED", "format"], ["X", "Enabled", "[A]"]],
            [["ARTICLE_NAME", "variable", "description"], ["X", "A", "h"]]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Equal("[A]", catalog.Articles.Single().Formats.Single().FormatText);
    }

    [Fact]
    public void Load_HeaderRowMayHaveTitleRowsAboveIt()
    {
        var path = Workbook(
            [["My list", null, null, null], [null, null, null, null], ArticleHeader.Take(4).ToArray(), ["X", "Enabled", null, "[A]"]],
            [VariableHeader, ["X", "A", "h"]]);

        Assert.Equal(["X"], ArticleCatalogLoader.Load(path).EnabledArticles.Select(a => a.Name));
    }

    [Fact]
    public void Load_SheetNamesMatchRegardlessOfCase()
    {
        var path = Workbook([ArticleHeader, ["X", "Enabled", null, "[A]", null, null]], [VariableHeader, ["X", "A", "h"]], articlesSheet: "articles", variablesSheet: "VARIABLES");

        Assert.Single(ArticleCatalogLoader.Load(path).Articles);
    }

    [Fact]
    public void Load_ArticleNamesDifferingOnlyInCaseOrSpacing_AreOneArticle()
    {
        var path = Workbook(
            [ArticleHeader, ["LASER  ETCHING FIXTURE", "Enabled", "A", "[X]", null, null], ["Laser Etching Fixture", "Enabled", "B", "[Y]", null, null]],
            [VariableHeader, ["laser etching fixture", "X", "x"], ["LASER ETCHING FIXTURE", "Y", "y"]]);

        var article = Assert.Single(ArticleCatalogLoader.Load(path).Articles);

        Assert.Equal("LASER ETCHING FIXTURE", article.Name);
        Assert.Equal(2, article.Formats.Count);
    }

    [Fact]
    public void Load_ArticleWithVariants_OffersOneFormatPerEnabledRow()
    {
        var path = Workbook(
            [ArticleHeader,
             ["CABLE SHUTOFF", "Enabled", "STANDARD", "STD [FOOTPRINT]", null, null],
             ["CABLE SHUTOFF", "Enabled", "CUSTOM", "CUS [PROJECT]", null, null],
             ["CABLE SHUTOFF", "Disabled", "MODIFIED", "MOD [FOOTPRINT]", null, null]],
            [VariableHeader, ["CABLE SHUTOFF", "FOOTPRINT", "f"], ["CABLE SHUTOFF", "PROJECT", "p"]]);

        var article = Assert.Single(ArticleCatalogLoader.Load(path).Articles);

        Assert.Equal(["STANDARD", "CUSTOM"], article.EnabledFormats.Select(f => f.VariantLabel));
        Assert.Equal(3, article.Formats.Count);
    }

    // ---- data check -------------------------------------------------------------------------------

    [Fact]
    public void DataCheck_FlagsAFormatVariableWithNoDescription()
    {
        var path = Workbook([ArticleHeader, ["X", "Enabled", null, "[A] [B]", null, null]], [VariableHeader, ["X", "A", "h"]]);

        var issues = ArticleCatalogLoader.Load(path).Issues;

        Assert.Contains(issues, i => i.Contains("[B]") && i.Contains("no description"));
    }

    [Fact]
    public void DataCheck_FlagsADescribedVariableThatNoFormatUses_AndStillOffersIt()
    {
        var path = Workbook([ArticleHeader, ["X", "Enabled", null, "[A]", null, null]], [VariableHeader, ["X", "A", "h"], ["X", "TYPO", "h"]]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Contains(catalog.Issues, i => i.Contains("TYPO") && i.Contains("added to the end"));
        // It is not dropped: it appears after the placed variables, optional because nothing says it must be filled in.
        var variables = catalog.Articles[0].Formats[0].Variables;
        Assert.Equal(["A", "TYPO"], variables.Select(v => v.Name));
        Assert.True(variables[1].IsOptional);
    }

    [Fact]
    public void DataCheck_FlagsAVariablesRowForAnUnknownArticle()
    {
        var path = Workbook([ArticleHeader, ["X", "Enabled", null, "[A]", null, null]], [VariableHeader, ["X", "A", "h"], ["Y", "A", "h"]]);

        Assert.Contains(ArticleCatalogLoader.Load(path).Issues, i => i.Contains("\"Y\"") && i.Contains("Variables row 3"));
    }

    [Theory]
    [InlineData("TBD")]
    [InlineData("N/A")]
    [InlineData("")]
    public void DataCheck_FlagsAnEnabledArticleWithNoFormat(string format)
    {
        var path = Workbook([ArticleHeader, ["X", "Enabled", null, format, null, null]], [VariableHeader]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Contains(catalog.Issues, i => i.StartsWith("X is Enabled but has no description format"));
        Assert.False(catalog.Articles.Single().EnabledFormats.Single().HasTemplate);
    }

    [Fact]
    public void DataCheck_DoesNotNagAboutDisabledRowsThatAreStillUnfinished()
    {
        var path = Workbook(
            [ArticleHeader, ["WIP", "Disabled", null, "[A] [B]", null, null], ["BOLT", "Disabled", null, "N/A", null, null]],
            [VariableHeader, ["WIP", "STALE", "h"]]);

        Assert.Empty(ArticleCatalogLoader.Load(path).Issues);
    }

    [Fact]
    public void DataCheck_FlagsDuplicateRows_AndKeepsTheFirst()
    {
        var path = Workbook(
            [ArticleHeader, ["X", "Enabled", null, "[A]", null, null], ["x", "Enabled", null, "[B]", null, null]],
            [VariableHeader, ["X", "A", "h"]]);

        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Equal("[A]", catalog.Articles.Single().Formats.Single().FormatText);
        Assert.Contains(catalog.Issues, i => i.Contains("row 3") && i.Contains("row 2"));
    }

    [Fact]
    public void DataCheck_FlagsMixedBlankAndLabelledVariants()
    {
        var path = Workbook(
            [ArticleHeader, ["X", "Enabled", null, "[A]", null, null], ["X", "Enabled", "SPECIAL", "[A]", null, null]],
            [VariableHeader, ["X", "A", "h"]]);

        Assert.Contains(ArticleCatalogLoader.Load(path).Issues, i => i.Contains("Variant label"));
    }

    [Fact]
    public void DataCheck_FlagsUnbalancedBracketsInAnEnabledFormat()
    {
        var path = Workbook([ArticleHeader, ["X", "Enabled", null, "[A] [B", null, null]], [VariableHeader, ["X", "A", "h"]]);

        Assert.Contains(ArticleCatalogLoader.Load(path).Issues, i => i.Contains("bracket"));
    }

    // ---- unreadable files -------------------------------------------------------------------------

    [Fact]
    public void Load_MissingFile_ThrowsAFriendlyException()
    {
        var ex = Assert.Throws<CatalogLoadException>(() => ArticleCatalogLoader.Load(TempPath(".xlsx")));

        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public void Load_MissingSheet_NamesTheSheetsThatWereFound()
    {
        var path = Workbook([ArticleHeader], [VariableHeader], articlesSheet: "Sheet1");

        var ex = Assert.Throws<CatalogLoadException>(() => ArticleCatalogLoader.Load(path));

        Assert.Contains("\"Articles\"", ex.Message);
        Assert.Contains("\"Sheet1\"", ex.Message);
    }

    [Fact]
    public void Load_MissingRequiredColumn_SaysWhichColumns()
    {
        var path = Workbook([["Article_Name", "Enabled"], ["X", "Enabled"]], [VariableHeader]);

        var ex = Assert.Throws<CatalogLoadException>(() => ArticleCatalogLoader.Load(path));

        Assert.Contains("Description_Format", ex.Message);
    }

    [Fact]
    public void Load_NotAnXlsx_ThrowsAFriendlyException()
    {
        var path = TempPath(".xlsx");
        File.WriteAllText(path, "this is not a workbook");

        Assert.Throws<CatalogLoadException>(() => ArticleCatalogLoader.Load(path));
    }

    [Fact]
    public void Load_WorksWhileAnotherProcessHasTheFileOpenForWriting_AsExcelDoes()
    {
        var path = Workbook([ArticleHeader, ["X", "Enabled", null, "[A]", null, null]], [VariableHeader, ["X", "A", "h"]]);

        using var excelLike = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        var catalog = ArticleCatalogLoader.Load(path);

        Assert.Single(catalog.Articles);
    }
}
