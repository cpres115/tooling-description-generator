using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

/// <summary>
/// The Variables sheet drives which variables an engineer sees and how each behaves: variables added to or removed from
/// the workbook must be picked up, and the Required / Number_Required / Units columns must be honoured.
/// </summary>
public sealed class VariableSettingsTests : TempFileTest
{
    private static readonly object?[] ArticleHeader = ["Article_Name", "Enabled", "Variant", "Description_Format", "Examples", "Comments"];
    private static readonly object?[] FullHeader = ["Article_Name", "Variable", "Required", "Number_Required", "Units", "Description", "Variant"];

    private ArticleCatalog Load(object?[][] articles, object?[][] variables)
    {
        var path = TempPath(".xlsx");
        TestWorkbook.Write(path, ("Articles", articles), ("Variables", variables));
        return ArticleCatalogLoader.Load(path);
    }

    private static string[] Names(DescriptionFormat format) => format.Variables.Select(v => v.Name).ToArray();

    // ---- variables added to / removed from the workbook --------------------------------------------------

    [Fact]
    public void AddingAVariableToTheFormatAndTheSheet_ShowsItWhereTheFormatPutsIt()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A] [NEW] [B]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null], ["X", "NEW", "No", null, null, "n", null], ["X", "B", "Yes", null, null, "b", null]]);

        Assert.Empty(catalog.Issues);
        Assert.Equal(["A", "NEW", "B"], Names(catalog.Articles[0].Formats[0]));
    }

    [Fact]
    public void AddingAVariablesRowOnly_ShowsItAtTheEnd_OptionalByDefault_AndSaysSo()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A] [B]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null], ["X", "B", "Yes", null, null, "b", null], ["X", "COLOR", null, null, null, "c", null]]);

        var format = catalog.Articles[0].Formats[0];
        Assert.Equal(["A", "B", "COLOR"], Names(format));
        Assert.True(format.Variables[2].IsOptional);
        Assert.Equal("[A] [B] [OPT. COLOR]", format.DisplayFormat);
        Assert.Contains(catalog.Issues, i => i.Contains("COLOR") && i.Contains("no format places it"));

        // ...and it really is part of the description.
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("A", "1");
        draft.SetValue("B", "2");
        draft.SetValue("COLOR", "RED");
        Assert.Equal("1 2 RED", draft.FinalText);
    }

    [Fact]
    public void AnAppendedVariableCanBeMadeRequired()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null], ["X", "COLOR", "Yes", null, null, "c", null]]);

        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("A", "1");
        Assert.False(draft.CanSave);
        draft.SetValue("COLOR", "RED");
        Assert.True(draft.CanSave);
    }

    [Fact]
    public void RemovingAVariableFromTheFormatAndTheSheet_MakesItDisappear()
    {
        var before = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A] [B]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null], ["X", "B", "Yes", null, null, "b", null]]);
        var after = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null]]);

        Assert.Equal(["A", "B"], Names(before.Articles[0].Formats[0]));
        Assert.Equal(["A"], Names(after.Articles[0].Formats[0]));
        Assert.Empty(after.Issues);
    }

    [Fact]
    public void RemovingTheVariablesRowOnly_KeepsTheVariableAndFlagsTheMissingDescription()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A] [B]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null]]);

        Assert.Equal(["A", "B"], Names(catalog.Articles[0].Formats[0]));
        Assert.Contains(catalog.Issues, i => i.Contains("[B]") && i.Contains("no description"));
    }

    [Fact]
    public void TheFormatDecidesTheOrder_NotTheOrderOfTheVariablesSheet()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[C] [A] [B]", null, null]],
            [FullHeader, ["X", "A", null, null, null, "a", null], ["X", "B", null, null, null, "b", null], ["X", "C", null, null, null, "c", null]]);

        Assert.Equal(["C", "A", "B"], Names(catalog.Articles[0].Formats[0]));
    }

    [Fact]
    public void ColumnsCanBeInAnyOrder_AndExtraColumnsAreIgnored()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A]", null, null]],
            [["My notes", "Units", "Description", "Number_Required", "Variable", "Required", "Article_Name"],
             ["ignore me", "Inch (in); Millimeter (mm)", "outer diameter", "Yes", "A", "Yes", "X"]]);

        var spec = Assert.Single(catalog.Articles[0].Formats[0].Variables);
        Assert.Equal("outer diameter", spec.Description);
        Assert.True(spec.IsNumeric);
        Assert.False(spec.IsOptional);
        Assert.Equal(["Inch (in)", "Millimeter (mm)"], spec.Units.Select(u => u.Display));
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void ASheetWithoutTheNewColumns_StillLoads_AndFollowsTheFormatNotation()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A] [OPT. B]", null, null]],
            [["Article_Name", "Variable", "Description"], ["X", "A", "a"], ["X", "B", "b"]]);

        var format = catalog.Articles[0].Formats[0];
        Assert.False(format.Variables[0].IsOptional);
        Assert.True(format.Variables[1].IsOptional);
        Assert.All(format.Variables, v => Assert.False(v.IsNumeric));
        Assert.Empty(catalog.Issues);
    }

    // ---- variants -----------------------------------------------------------------------------------------

    private static readonly object?[][] TwoVariants =
    [
        ArticleHeader,
        ["X", "Enabled", "ONE", "[A] [SHARED]", null, null],
        ["X", "Enabled", "TWO", "[B] [SHARED]", null, null],
    ];

    [Fact]
    public void AVariableOnlyOneVariantPlaces_IsNotAddedToTheOtherVariant()
    {
        var catalog = Load(TwoVariants,
            [FullHeader, ["X", "A", null, null, null, "a", null], ["X", "B", null, null, null, "b", null], ["X", "SHARED", null, null, null, "s", null]]);

        Assert.Equal(["A", "SHARED"], Names(catalog.Articles[0].Formats[0]));
        Assert.Equal(["B", "SHARED"], Names(catalog.Articles[0].Formats[1]));
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void AGeneralVariablesRowNoFormatPlaces_IsAddedToEveryVariant()
    {
        var catalog = Load(TwoVariants,
            [FullHeader, ["X", "A", null, null, null, "a", null], ["X", "B", null, null, null, "b", null], ["X", "SHARED", null, null, null, "s", null], ["X", "EXTRA", null, null, null, "e", null]]);

        Assert.Equal(["A", "SHARED", "EXTRA"], Names(catalog.Articles[0].Formats[0]));
        Assert.Equal(["B", "SHARED", "EXTRA"], Names(catalog.Articles[0].Formats[1]));
        Assert.Single(catalog.Issues, i => i.Contains("EXTRA"));
    }

    [Fact]
    public void AVariantRow_OverridesOnlyTheCellsItFills_ForItsOwnVariant()
    {
        var catalog = Load(TwoVariants,
            [FullHeader,
             ["X", "A", "Yes", null, null, "a", null],
             ["X", "B", "Yes", null, null, "b", null],
             ["X", "SHARED", "Yes", null, null, "shared help", null],
             ["X", "SHARED", "No", null, null, null, "TWO"]]);

        var one = catalog.Articles[0].Formats[0].Variables.Single(v => v.Name == "SHARED");
        var two = catalog.Articles[0].Formats[1].Variables.Single(v => v.Name == "SHARED");
        Assert.False(one.IsOptional);
        Assert.True(two.IsOptional);
        Assert.Equal("shared help", two.Description); // inherited: the variant row left it blank
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void DataCheck_FlagsAVariantRowThatMatchesNoVariant_OrAVariableThatVariantDoesNotUse()
    {
        var catalog = Load(TwoVariants,
            [FullHeader,
             ["X", "A", null, null, null, "a", null],
             ["X", "B", null, null, null, "b", null],
             ["X", "SHARED", null, null, null, "s", null],
             ["X", "SHARED", "No", null, null, null, "THREE"],
             ["X", "B", "No", null, null, null, "ONE"]]);

        Assert.Contains(catalog.Issues, i => i.Contains("Variables row 5") && i.Contains("THREE"));
        Assert.Contains(catalog.Issues, i => i.Contains("Variables row 6") && i.Contains("[B]") && i.Contains("ONE"));
    }

    // ---- Required ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Yes", false)]
    [InlineData("TRUE", false)]
    [InlineData("1", false)]
    [InlineData("Required", false)]
    [InlineData("No", true)]
    [InlineData("false", true)]
    [InlineData("Optional", true)]
    public void TheRequiredColumn_DecidesWhetherAVariableMustBeFilled(string cell, bool expectOptional)
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A]", null, null]],
            [FullHeader, ["X", "A", cell, null, null, "a", null]]);

        Assert.Equal(expectOptional, catalog.Articles[0].Formats[0].Variables[0].IsOptional);
    }

    [Fact]
    public void TheRequiredColumnBeatsTheFormatNotation_AndAnOptPrefixThatContradictsItIsFlagged()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[OPT. A] [B]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null], ["X", "B", "No", null, null, "b", null]]);

        var variables = catalog.Articles[0].Formats[0].Variables;
        Assert.False(variables[0].IsOptional); // [OPT. A] but Required = Yes
        Assert.True(variables[1].IsOptional);  // [B] but Required = No (an ordinary use of the toggle: no warning)
        Assert.Equal("[A] [OPT. B]", catalog.Articles[0].Formats[0].DisplayFormat);
        Assert.Contains(catalog.Issues, i => i.Contains("[OPT. A]") && i.Contains("Required is Yes"));
        Assert.DoesNotContain(catalog.Issues, i => i.Contains("[B]"));
    }

    [Fact]
    public void ABlankRequiredCell_FollowsTheFormatNotation()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A] [OPT. B]", null, null]],
            [FullHeader, ["X", "A", null, null, null, "a", null], ["X", "B", null, null, null, "b", null]]);

        var variables = catalog.Articles[0].Formats[0].Variables;
        Assert.False(variables[0].IsOptional);
        Assert.True(variables[1].IsOptional);
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void AnUnrecognizedRequiredValue_IsFlagged_AndTreatedAsBlank()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[OPT. A]", null, null]],
            [FullHeader, ["X", "A", "maybe", null, null, "a", null]]);

        Assert.True(catalog.Articles[0].Formats[0].Variables[0].IsOptional);
        Assert.Contains(catalog.Issues, i => i.Contains("Variables row 2") && i.Contains("maybe"));
    }

    [Fact]
    public void TogglingRequired_ChangesWhetherSaveIsAllowed()
    {
        var required = Load([ArticleHeader, ["X", "Enabled", null, "[A] [B]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null], ["X", "B", "Yes", null, null, "b", null]]);
        var optional = Load([ArticleHeader, ["X", "Enabled", null, "[A] [B]", null, null]],
            [FullHeader, ["X", "A", "Yes", null, null, "a", null], ["X", "B", "No", null, null, "b", null]]);

        var strict = new DescriptionDraft(required.Articles[0]);
        strict.SetValue("A", "1");
        var relaxed = new DescriptionDraft(optional.Articles[0]);
        relaxed.SetValue("A", "1");

        Assert.False(strict.CanSave);
        Assert.True(relaxed.CanSave);
        Assert.Equal("1", relaxed.FinalText);
    }

    // ---- numbers and units -----------------------------------------------------------------------------------------

    private static ArticleName WithNumber(string? units = "Inch (in); Millimeter (mm)", string required = "Yes")
    {
        var path = Path.Combine(Path.GetTempPath(), $"descgen_{Guid.NewGuid():N}.xlsx");
        try
        {
            TestWorkbook.Write(path,
                ("Articles", [ArticleHeader, ["X", "Enabled", null, "[TYPE] [OD] [OPT. MISC]", null, null]]),
                ("Variables", [FullHeader,
                    ["X", "TYPE", "Yes", null, null, "t", null],
                    ["X", "OD", required, "Yes", units, "outer diameter", null],
                    ["X", "MISC", "No", null, null, "m", null]]));
            return ArticleCatalogLoader.Load(path).Articles[0];
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ANumberVariable_OffersTheListedUnits_FirstOneSelectedByDefault()
    {
        var article = WithNumber();
        var spec = article.Formats[0].Variables.Single(v => v.Name == "OD");

        Assert.True(spec.IsNumeric);
        Assert.Equal([("Inch (in)", "in"), ("Millimeter (mm)", "mm")], spec.Units.Select(u => (u.Display, u.Symbol)));

        var draft = new DescriptionDraft(article);
        Assert.Equal("in", draft.GetUnit(spec)!.Symbol);
    }

    [Fact]
    public void ANumberIsWrittenWithItsUnit_AndTheEngineerCanChangeTheUnit()
    {
        var article = WithNumber();
        var spec = article.Formats[0].Variables.Single(v => v.Name == "OD");
        var draft = new DescriptionDraft(article);
        draft.SetValue("TYPE", "BALL");

        draft.SetValue("OD", "1.500");
        Assert.Equal("BALL 1.500 in", draft.FinalText);

        draft.SetUnit("OD", spec.Units[1]);
        Assert.Equal("BALL 1.500 mm", draft.FinalText);
    }

    [Theory]
    [InlineData("1.500")]
    [InlineData(".175")]
    [InlineData("-20")]
    [InlineData("  12  ")]
    [InlineData("0")]
    public void APlainNumberIsAccepted(string typed)
    {
        var draft = new DescriptionDraft(WithNumber());
        draft.SetValue("TYPE", "BALL");
        draft.SetValue("OD", typed);

        Assert.True(draft.CanSave);
        Assert.Null(draft.GetProblem(draft.Variables.Single(v => v.Name == "OD")));
    }

    [Theory]
    [InlineData("1.5 in")]
    [InlineData("abc")]
    [InlineData("1,5")]
    [InlineData("1.")]
    [InlineData("1/2")]
    [InlineData("1.2.3")]
    [InlineData("--1")]
    public void ANonNumberIsRejected_FlaggedInThePreview_AndStopsSave(string typed)
    {
        var draft = new DescriptionDraft(WithNumber());
        draft.SetValue("TYPE", "BALL");
        draft.SetValue("OD", typed);

        var spec = draft.Variables.Single(v => v.Name == "OD");
        Assert.False(draft.CanSave);
        Assert.NotNull(draft.GetProblem(spec));
        Assert.Contains(draft.Render(), s => s.Kind == SpanKind.Invalid && s.Text == typed.Trim().ToUpperInvariant());
    }

    [Fact]
    public void AnOptionalNumberLeftBlank_IsDroppedWithoutAStrayUnit_ButMustBeValidIfFilled()
    {
        var article = WithNumber(required: "No");
        var draft = new DescriptionDraft(article);
        draft.SetValue("TYPE", "BALL");

        Assert.True(draft.CanSave);
        Assert.Equal("BALL", draft.FinalText);

        draft.SetValue("OD", "oops");
        Assert.False(draft.CanSave);

        draft.SetValue("OD", "2");
        Assert.Equal("BALL 2 in", draft.FinalText);
    }

    [Fact]
    public void ARequiredNumberLeftBlank_ShowsAsMissing()
    {
        var draft = new DescriptionDraft(WithNumber());
        draft.SetValue("TYPE", "BALL");

        Assert.False(draft.CanSave);
        Assert.Contains(draft.Render(), s => s.Kind == SpanKind.Missing && s.Text == "[OD]");
    }

    [Fact]
    public void ANumberWithNoUnits_IsWrittenAsTyped()
    {
        var draft = new DescriptionDraft(WithNumber(units: null));
        draft.SetValue("TYPE", "BALL");
        draft.SetValue("OD", "7");

        Assert.Equal("BALL 7", draft.FinalText);
        Assert.Null(draft.GetUnit(draft.Variables.Single(v => v.Name == "OD")));
    }

    [Fact]
    public void TheChosenUnit_IsRememberedPerVariable_AcrossVariants()
    {
        var path = TempPath(".xlsx");
        TestWorkbook.Write(path,
            ("Articles", [ArticleHeader, ["X", "Enabled", "ONE", "[OD]", null, null], ["X", "Enabled", "TWO", "[OD] [ID]", null, null]]),
            ("Variables", [FullHeader, ["X", "OD", "Yes", "Yes", "Inch (in); Millimeter (mm)", "od", null], ["X", "ID", "Yes", "Yes", "Inch (in); Millimeter (mm)", "id", null]]));
        var article = ArticleCatalogLoader.Load(path).Articles[0];
        var draft = new DescriptionDraft(article);

        draft.SelectFormat(article.Formats[0]);
        draft.SetValue("OD", "5");
        draft.SetUnit("OD", draft.Variables[0].Units[1]);
        draft.SelectFormat(article.Formats[1]);
        draft.SetValue("ID", "3");

        Assert.Equal("5 mm 3 in", draft.FinalText);
    }

    [Fact]
    public void UnitsOnAVariableThatIsNotANumber_AreIgnoredAndFlagged()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[A]", null, null]],
            [FullHeader, ["X", "A", "Yes", "No", "Inch (in)", "a", null]]);

        var spec = catalog.Articles[0].Formats[0].Variables[0];
        Assert.False(spec.IsNumeric);
        Assert.Empty(spec.Units);
        Assert.Contains(catalog.Issues, i => i.Contains("Variables row 2") && i.Contains("Units") && i.Contains("Type is not Number"));
    }

    [Fact]
    public void ProblemsInRowsOfDisabledArticles_AreNotReported()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Disabled", null, "[A]", null, null]],
            [FullHeader, ["X", "A", "maybe", "perhaps", "Inch ()", "a", null]]);

        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void OverrideSeed_LeavesOutAnInvalidNumber()
    {
        var draft = new DescriptionDraft(WithNumber());
        draft.SetValue("TYPE", "BALL");
        draft.SetValue("OD", "1.5 in");

        draft.SetOverride(true);

        Assert.Equal("BALL", draft.OverrideText);
    }

    // ---- unit list parsing --------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Inch (in); Millimeter (mm)")]
    [InlineData("Inch (in), Millimeter (mm)")]
    [InlineData("Inch (in) | Millimeter (mm)")]
    [InlineData("Inch (in)\nMillimeter (mm)")]
    [InlineData("  Inch (in) ;; Millimeter (mm) ; ")]
    public void ParseList_AcceptsSemicolons_Commas_Bars_AndLineBreaks(string cell)
    {
        var units = UnitOption.ParseList(cell, out var problems);

        Assert.Empty(problems);
        Assert.Equal([("Inch (in)", "in"), ("Millimeter (mm)", "mm")], units.Select(u => (u.Display, u.Symbol)));
    }

    [Fact]
    public void ParseList_AUnitWithoutBrackets_IsUsedAsItStands()
    {
        var units = UnitOption.ParseList("mm; lb", out _);

        Assert.Equal([("mm", "mm"), ("lb", "lb")], units.Select(u => (u.Display, u.Symbol)));
    }

    [Fact]
    public void ParseList_ACommaInsideBrackets_DoesNotSplit()
    {
        var unit = Assert.Single(UnitOption.ParseList("Micron (um, micro)", out _));

        Assert.Equal("um, micro", unit.Symbol);
    }

    [Fact]
    public void ParseList_SkipsDuplicatesAndEmptyBrackets_WithAProblemEach()
    {
        var units = UnitOption.ParseList("Inch (in); Inches (IN); Foot ()", out var problems);

        Assert.Equal(["in"], units.Select(u => u.Symbol));
        Assert.Equal(2, problems.Count);
    }

    [Theory]
    [InlineData("in", "1.5", "1.5 in")]
    [InlineData("mm", "1.5", "1.5 mm")]
    [InlineData("°", "45", "45°")]
    [InlineData("%", "10", "10%")]
    public void Attach_PutsALetterUnitAfterASpace_AndASymbolDirectlyAfterTheNumber(string symbol, string number, string expected)
        => Assert.Equal(expected, new UnitOption(symbol, symbol).Attach(number));
}
