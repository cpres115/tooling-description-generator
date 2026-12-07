using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

/// <summary>
/// The Dropdown type and the Lists sheet it reads from, and the Text_After column (text such as "OD" that the app adds after
/// a value so the engineer does not have to type it).
/// </summary>
public sealed class DropdownAndLabelTests : TempFileTest
{
    private static readonly object?[] ArticleHeader = ["Article_Name", "Enabled", "Variant", "Description_Format", "Examples", "Comments"];
    private static readonly object?[] Header = ["Article_Name", "Variable", "Required", "Type", "Units", "List", "Text_If_Yes", "Text_After", "Description", "Variant"];

    private static readonly object?[][] MaterialLists =
    [
        ["Material", "Finish"],
        ["Stainless Steel", "Black Oxide"],
        ["Aluminum", null],
        [null, "Anodized"],
        ["  Brass  ", null],
    ];

    private ArticleCatalog Load(object?[][] articles, object?[][] variables, object?[][]? lists)
    {
        var path = TempPath(".xlsx");
        if (lists is null)
            TestWorkbook.Write(path, ("Articles", articles), ("Variables", variables));
        else
            TestWorkbook.Write(path, ("Articles", articles), ("Variables", variables), ("Lists", lists));
        return ArticleCatalogLoader.Load(path);
    }

    /// <summary>
    /// An article "X" with the given format and Variables rows. Each row is
    /// Variable, Required, Type, Units, List, Text_If_Yes, Text_After.
    /// </summary>
    private ArticleCatalog One(string format, object?[][]? lists, params object?[][] rows)
        => Load([ArticleHeader, ["X", "Enabled", null, format, null, null]],
                [Header, .. rows.Select(r => new object?[] { "X", r[0], r[1], r[2], r[3], r[4], r[5], r[6], "help", null })],
                lists);

    private static VariableSpec Spec(ArticleCatalog catalog, string name) => catalog.Articles[0].Formats[0].Variables.Single(v => v.Name == name);

    private static DescriptionDraft Draft(ArticleCatalog catalog) => new(catalog.Articles[0]);

    // ---- reading the Type column -----------------------------------------------------------------------------

    [Theory]
    [InlineData("Dropdown")]
    [InlineData("  dropdown ")]
    [InlineData("Drop-down")]
    [InlineData("Drop down list")]
    [InlineData("Pick list")]
    public void DropdownNames_AreRecognized(string typeCell)
        => Assert.Equal(VariableKind.Dropdown, ArticleCatalogLoader.ParseKind(typeCell));

    // ---- the Lists sheet --------------------------------------------------------------------------------------

    [Fact]
    public void ADropdown_TakesItsChoicesFromTheNamedColumnOfTheListsSheet_InOrder()
    {
        var catalog = One("[MATERIAL]", MaterialLists, ["MATERIAL", "Yes", "Dropdown", null, "Material", null, null]);

        var spec = Spec(catalog, "MATERIAL");
        Assert.Equal(VariableKind.Dropdown, spec.Kind);
        Assert.True(spec.IsDropdown);
        Assert.Equal(["Stainless Steel", "Aluminum", "Brass"], spec.Choices.Select(c => c.Display)); // blank cells skipped, entries trimmed
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void AnotherList_OnTheSameSheet_IsIndependent()
    {
        var catalog = One("[FINISH]", MaterialLists, ["FINISH", "No", "Dropdown", null, "Finish", null, null]);

        Assert.Equal(["Black Oxide", "Anodized"], Spec(catalog, "FINISH").Choices.Select(c => c.Display));
    }

    [Fact]
    public void TheListNameIsMatched_IgnoringCaseAndSpacing()
    {
        var catalog = One("[M]", [["Part Material"], ["Steel"]], ["M", "Yes", "Dropdown", null, "  part   MATERIAL ", null, null]);

        Assert.Equal(["Steel"], Spec(catalog, "M").Choices.Select(c => c.Display));
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void TwoVariables_CanShareOneList()
    {
        var catalog = One("[A] [B]", MaterialLists,
            ["A", "Yes", "Dropdown", null, "Material", null, null],
            ["B", "No", "Dropdown", null, "Material", null, null]);

        Assert.Equal(Spec(catalog, "A").Choices, Spec(catalog, "B").Choices);
    }

    [Fact]
    public void ARepeatedEntry_IsIgnored_AndFlagged()
    {
        var catalog = One("[M]", [["Material"], ["Steel"], ["STEEL"], ["Brass"]], ["M", "Yes", "Dropdown", null, "Material", null, null]);

        Assert.Equal(["Steel", "Brass"], Spec(catalog, "M").Choices.Select(c => c.Display));
        Assert.Contains(catalog.Issues, i => i.Contains("Lists sheet") && i.Contains("Material") && i.Contains("more than once"));
    }

    [Fact]
    public void TwoListsWithTheSameName_UseTheFirst_AndFlagIt()
    {
        var catalog = One("[M]", [["Material", "material"], ["Steel", "Plastic"]], ["M", "Yes", "Dropdown", null, "Material", null, null]);

        Assert.Equal(["Steel"], Spec(catalog, "M").Choices.Select(c => c.Display));
        Assert.Contains(catalog.Issues, i => i.Contains("two lists called"));
    }

    [Fact]
    public void AListsSheet_WithTitleRowsAboveTheHeader_StillWorks()
    {
        var catalog = One("[M]", [[null, null], ["Material"], ["Steel"]], ["M", "Yes", "Dropdown", null, "Material", null, null]);

        Assert.Equal(["Steel"], Spec(catalog, "M").Choices.Select(c => c.Display));
    }

    // ---- problems the Data check reports --------------------------------------------------------------------------

    [Fact]
    public void ADropdown_WithAnUnknownList_IsShownAsATextBox_AndFlagged()
    {
        var catalog = One("[M]", MaterialLists, ["M", "Yes", "Dropdown", null, "Metals", null, null]);

        Assert.Equal(VariableKind.Text, Spec(catalog, "M").Kind);
        Assert.Contains(catalog.Issues, i => i.Contains("\"Metals\"") && i.Contains("not found") && i.Contains("Material") && i.Contains("Finish"));
    }

    [Fact]
    public void ADropdown_WithNoListsSheetAtAll_IsShownAsATextBox_AndFlagged()
    {
        var catalog = One("[M]", null, ["M", "Yes", "Dropdown", null, "Material", null, null]);

        Assert.Equal(VariableKind.Text, Spec(catalog, "M").Kind);
        Assert.Contains(catalog.Issues, i => i.Contains("not found") && i.Contains("no Lists sheet"));
    }

    [Fact]
    public void ADropdown_WithABlankList_IsShownAsATextBox_AndFlagged()
    {
        var catalog = One("[M]", MaterialLists, ["M", "Yes", "Dropdown", null, null, null, null]);

        Assert.Equal(VariableKind.Text, Spec(catalog, "M").Kind);
        Assert.Contains(catalog.Issues, i => i.Contains("Dropdown") && i.Contains("List is blank"));
    }

    [Fact]
    public void ADropdown_WhoseListHasNoEntries_IsShownAsATextBox_AndFlagged()
    {
        var catalog = One("[M]", [["Material", "Other"], [null, "x"]], ["M", "Yes", "Dropdown", null, "Material", null, null]);

        Assert.Equal(VariableKind.Text, Spec(catalog, "M").Kind);
        Assert.Contains(catalog.Issues, i => i.Contains("\"Material\"") && i.Contains("no entries"));
    }

    [Fact]
    public void AListOnAVariableThatIsNotADropdown_IsIgnored_AndFlagged()
    {
        var catalog = One("[M]", MaterialLists, ["M", "Yes", "Text", null, "Material", null, null]);

        Assert.Equal(VariableKind.Text, Spec(catalog, "M").Kind);
        Assert.Empty(Spec(catalog, "M").Choices);
        Assert.Contains(catalog.Issues, i => i.Contains("List is filled in") && i.Contains("not Dropdown"));
    }

    [Fact]
    public void ListProblems_OnADisabledArticle_AreNotReported()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Disabled", null, "[M]", null, null]],
            [Header, ["X", "M", "Yes", "Dropdown", null, "Missing", null, null, "h", null]],
            MaterialLists);

        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void ACleanWorkbook_WithLists_HasNoIssues()
    {
        var catalog = One("[M] [F]", MaterialLists,
            ["M", "Yes", "Dropdown", null, "Material", null, null],
            ["F", "No", "Dropdown", null, "Finish", null, null]);

        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void AVariantRow_CanPointAtADifferentList()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", "ONE", "[M]", null, null], ["X", "Enabled", "TWO", "[M]", null, null]],
            [Header,
             ["X", "M", "Yes", "Dropdown", null, "Material", null, null, "h", null],
             ["X", "M", null, null, null, "Finish", null, null, null, "TWO"]],
            MaterialLists);
        var article = catalog.Articles[0];

        Assert.Equal(["Stainless Steel", "Aluminum", "Brass"], article.Formats[0].Variables[0].Choices.Select(c => c.Display));
        Assert.Equal(["Black Oxide", "Anodized"], article.Formats[1].Variables[0].Choices.Select(c => c.Display));
    }

    // ---- using a dropdown ------------------------------------------------------------------------------------------

    [Fact]
    public void ThePickedEntry_GoesIntoTheDescription_ExactlyAsItIsOnTheList()
    {
        var catalog = One("[TYPE] [MATERIAL]", MaterialLists,
            ["TYPE", "Yes", "Text", null, null, null, null],
            ["MATERIAL", "Yes", "Dropdown", null, "Material", null, null]);
        var draft = Draft(catalog);
        draft.SetValue("TYPE", "plate");
        draft.SetValue("MATERIAL", "Stainless Steel");

        Assert.Equal("PLATE Stainless Steel", draft.FinalText); // typed text is capitals; the list entry keeps the list's case
    }

    [Fact]
    public void ARequiredDropdown_MustBePickedBeforeSaving()
    {
        var catalog = One("[MATERIAL]", MaterialLists, ["MATERIAL", "Yes", "Dropdown", null, "Material", null, null]);
        var draft = Draft(catalog);

        Assert.False(draft.CanSave);
        Assert.Equal("[MATERIAL]", draft.PreviewText);

        draft.SetValue("MATERIAL", "Brass");
        Assert.True(draft.CanSave);

        draft.SetValue("MATERIAL", string.Empty);
        Assert.False(draft.CanSave);
    }

    [Fact]
    public void AnOptionalDropdown_LeftBlank_IsDropped()
    {
        var catalog = One("[TYPE] [FINISH] [MISC]", MaterialLists,
            ["TYPE", "Yes", "Text", null, null, null, null],
            ["FINISH", "No", "Dropdown", null, "Finish", null, null],
            ["MISC", "No", "Text", null, null, null, null]);
        var draft = Draft(catalog);
        draft.SetValue("TYPE", "cap");
        draft.SetValue("MISC", "m8");

        Assert.Equal("CAP M8", draft.FinalText);

        draft.SetValue("FINISH", "Anodized");
        Assert.Equal("CAP Anodized M8", draft.FinalText);
    }

    [Fact]
    public void AValueNotOnTheList_IsRefused()
    {
        var catalog = One("[MATERIAL]", MaterialLists, ["MATERIAL", "Yes", "Dropdown", null, "Material", null, null]);
        var draft = Draft(catalog);
        draft.SetValue("MATERIAL", "Titanium");

        Assert.False(draft.CanSave);
        Assert.Equal("Pick one of the entries from the list.", draft.GetProblem(Spec(catalog, "MATERIAL")));
        Assert.Contains(draft.Render(), s => s.Kind == SpanKind.Invalid && s.Text == "Titanium");
    }

    [Fact]
    public void AnEntryOnTheList_IsFoundWhateverItsCase_AndWrittenAsListed()
    {
        var catalog = One("[MATERIAL]", MaterialLists, ["MATERIAL", "Yes", "Dropdown", null, "Material", null, null]);
        var draft = Draft(catalog);
        draft.SetValue("MATERIAL", "stainless   STEEL");

        Assert.True(draft.CanSave);
        Assert.Equal("Stainless Steel", draft.FinalText);
        Assert.Null(draft.GetProblem(Spec(catalog, "MATERIAL")));
    }

    [Fact]
    public void ADropdownEntry_CountsTowardsTheFullStringLength()
    {
        var catalog = One("[MATERIAL]", MaterialLists, ["MATERIAL", "Yes", "Dropdown", null, "Material", null, null]);
        var draft = Draft(catalog);
        draft.SetValue("MATERIAL", "Aluminum");

        Assert.Equal("X".Length + 1 + "Aluminum".Length, draft.FullStringLength);
    }

    // ---- Text_After ------------------------------------------------------------------------------------------------

    [Fact]
    public void TextAfter_FollowsANumberAndItsUnit()
    {
        var catalog = One("[OD]", null, ["OD", "Yes", "Number", "Inch (in); Millimeter (mm)", null, null, "OD"]);
        var draft = Draft(catalog);
        draft.SetValue("OD", ".250");

        Assert.Equal(".250 in OD", draft.FinalText);

        draft.SetUnit("OD", Spec(catalog, "OD").Units[1]);
        Assert.Equal(".250 mm OD", draft.FinalText);
    }

    [Fact]
    public void TextAfter_IsNotShown_UntilThereIsAValue()
    {
        var catalog = One("[OD] x [ID]", null,
            ["OD", "Yes", "Number", "Inch (in)", null, null, "OD"],
            ["ID", "Yes", "Number", "Inch (in)", null, null, "ID"]);
        var draft = Draft(catalog);

        Assert.Equal("[OD] x [ID]", draft.PreviewText);

        draft.SetValue("OD", ".250");
        Assert.Equal(".250 in OD x [ID]", draft.PreviewText);
        Assert.False(draft.CanSave);
    }

    [Fact]
    public void TextAfter_IsNotShown_WhileTheNumberIsNotValid()
    {
        var catalog = One("[OD]", null, ["OD", "Yes", "Number", "Inch (in)", null, null, "OD"]);
        var draft = Draft(catalog);
        draft.SetValue("OD", "1.5 in");

        Assert.Equal("1.5 IN", draft.PreviewText);
        Assert.False(draft.CanSave);
    }

    [Fact]
    public void TextAfter_OnAnOptionalVariable_IsDroppedWithIt()
    {
        var catalog = One("[TYPE] [LENGTH] [MISC]", null,
            ["TYPE", "Yes", "Text", null, null, null, null],
            ["LENGTH", "No", "Number", "Inch (in)", null, null, "LONG"],
            ["MISC", "No", "Text", null, null, null, null]);
        var draft = Draft(catalog);
        draft.SetValue("TYPE", "rod");

        Assert.Equal("ROD", draft.FinalText);

        draft.SetValue("LENGTH", "6");
        Assert.Equal("ROD 6 in LONG", draft.FinalText);
    }

    [Fact]
    public void TextAfter_KeepsTheCaseWrittenOnTheSheet()
    {
        var catalog = One("[OD]", null, ["OD", "Yes", "Number", "Inch (in)", null, null, "Od"]);
        var draft = Draft(catalog);
        draft.SetValue("OD", "2");

        Assert.Equal("2 in Od", draft.FinalText);
    }

    [Fact]
    public void TextAfter_CanFollowTypedTextAndADropdown()
    {
        var catalog = One("[SIZE] [MATERIAL]", MaterialLists,
            ["SIZE", "Yes", "Text", null, null, null, "DIA"],
            ["MATERIAL", "Yes", "Dropdown", null, "Material", null, "GRADE"]);
        var draft = Draft(catalog);
        draft.SetValue("SIZE", "m8");
        draft.SetValue("MATERIAL", "Brass");

        Assert.Equal("M8 DIA Brass GRADE", draft.FinalText);
    }

    [Fact]
    public void TextAfter_OnAToggle_IsIgnored_AndFlagged()
    {
        var catalog = One("[CUSTOM]", null, ["CUSTOM", "No", "Toggle", null, null, "CUS", "WHATEVER"]);
        var draft = Draft(catalog);
        draft.SetToggle("CUSTOM", true);

        Assert.Equal("CUS", draft.FinalText);
        Assert.Contains(catalog.Issues, i => i.Contains("Text_After") && i.Contains("Toggle"));
    }

    [Fact]
    public void AVariantRow_CanChangeTheTextAfter()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", "ONE", "[OD]", null, null], ["X", "Enabled", "TWO", "[OD]", null, null]],
            [Header,
             ["X", "OD", "Yes", "Number", "Inch (in)", null, null, "OD", "h", null],
             ["X", "OD", null, null, null, null, null, "DIA", null, "TWO"]],
            null);
        var article = catalog.Articles[0];

        Assert.Equal("OD", article.Formats[0].Variables[0].TextAfter);
        Assert.Equal("DIA", article.Formats[1].Variables[0].TextAfter);
    }

    [Fact]
    public void TextAfter_CountsTowardsTheFullStringLength()
    {
        var catalog = One("[OD]", null, ["OD", "Yes", "Number", "Inch (in)", null, null, "OD"]);
        var draft = Draft(catalog);
        draft.SetValue("OD", ".250");

        Assert.Equal("X ".Length + ".250 in OD".Length, draft.FullStringLength);
    }

    // ---- list entries that show one text and write another ("Inches => (in)") ----------------------------------------------

    private static readonly object?[][] UnitsList = [["Units"], ["Inches => (in)"], ["Millimeters => (mm)"]];

    [Fact]
    public void AnEntryWithAnArrow_IsShownUnderOneNameAndWritesOtherText()
    {
        var catalog = One("[UNITS]", UnitsList, ["UNITS", "Yes", "Dropdown", null, "Units", null, null]);
        var spec = Spec(catalog, "UNITS");

        Assert.Equal(["Inches", "Millimeters"], spec.Choices.Select(c => c.Display));
        Assert.Equal(["(in)", "(mm)"], spec.Choices.Select(c => c.Text));
        Assert.Empty(catalog.Issues);

        var draft = Draft(catalog);
        draft.SetValue("UNITS", "Inches");
        Assert.Equal("(in)", draft.FinalText);
        draft.SetValue("UNITS", "Millimeters");
        Assert.Equal("(mm)", draft.FinalText);
    }

    [Theory]
    [InlineData("Inches => (in)")]
    [InlineData("Inches=>(in)")]
    [InlineData("Inches -> (in)")]
    [InlineData("Inches --> (in)")]
    [InlineData("Inches ==> (in)")]
    [InlineData("Inches \u2192 (in)")]
    [InlineData("Inches \u21D2 (in)")]
    [InlineData("   Inches    =>    (in)   ")]
    public void TheArrowCanBeWrittenSeveralWays(string cell)
    {
        var choice = ListChoice.Parse(cell, out var problem);

        Assert.Null(problem);
        Assert.Equal(new ListChoice("Inches", "(in)"), choice);
    }

    [Fact]
    public void OnlyTheFirstArrowSplitsTheCell_SoTheWrittenTextMayContainAnotherOne()
    {
        var choice = ListChoice.Parse("Up => A -> B", out var problem);

        Assert.Null(problem);
        Assert.Equal(new ListChoice("Up", "A -> B"), choice);
    }

    [Fact]
    public void AnEntryWithoutAnArrow_ShowsAndWritesTheSameText()
    {
        var choice = ListChoice.Parse("  Stainless   Steel ", out var problem);

        Assert.Null(problem);
        Assert.Equal(new ListChoice("Stainless Steel", "Stainless Steel"), choice);
    }

    [Fact]
    public void ABlankCell_IsNotAnEntry()
        => Assert.Null(ListChoice.Parse("   ", out _));

    [Fact]
    public void AnArrowWithNothingAfterIt_WritesTheShownName_AndIsFlagged()
    {
        var catalog = One("[U]", [["Units"], ["Inches =>"], ["Millimeters => (mm)"]], ["U", "Yes", "Dropdown", null, "Units", null, null]);
        var spec = Spec(catalog, "U");

        Assert.Equal(["Inches", "(mm)"], spec.Choices.Select(c => c.Text));
        Assert.Contains(catalog.Issues, i => i.Contains("Units") && i.Contains("nothing after the arrow"));
    }

    [Fact]
    public void AnArrowWithNothingBeforeIt_IsSkipped_AndFlagged()
    {
        var catalog = One("[U]", [["Units"], ["=> (in)"], ["Millimeters => (mm)"]], ["U", "Yes", "Dropdown", null, "Units", null, null]);

        Assert.Equal(["Millimeters"], Spec(catalog, "U").Choices.Select(c => c.Display));
        Assert.Contains(catalog.Issues, i => i.Contains("nothing before the arrow"));
    }

    [Fact]
    public void TwoEntriesWithTheSameShownName_UseTheFirst_AndAreFlagged()
    {
        var catalog = One("[U]", [["Units"], ["Inches => (in)"], ["inches => in"]], ["U", "Yes", "Dropdown", null, "Units", null, null]);

        Assert.Equal(["(in)"], Spec(catalog, "U").Choices.Select(c => c.Text));
        Assert.Contains(catalog.Issues, i => i.Contains("more than once"));
    }

    [Fact]
    public void ThePickIsMadeByShownName_NotByTheWrittenText()
    {
        var catalog = One("[U]", UnitsList, ["U", "Yes", "Dropdown", null, "Units", null, null]);
        var draft = Draft(catalog);

        draft.SetValue("U", "inches"); // the case of the shown name does not matter
        Assert.Equal("(in)", draft.FinalText);

        draft.SetValue("U", "(in)"); // the written text is not a name on the list
        Assert.False(draft.CanSave);
        Assert.Equal("Pick one of the entries from the list.", draft.GetProblem(Spec(catalog, "U")));
    }

    [Fact]
    public void TheWrittenTextOfAnEntry_IsWhatCountsTowardsTheLength()
    {
        var catalog = One("[U]", UnitsList, ["U", "Yes", "Dropdown", null, "Units", null, null]);
        var draft = Draft(catalog);
        draft.SetValue("U", "Millimeters");

        Assert.Equal("X ".Length + "(mm)".Length, draft.FullStringLength);
    }

    [Fact]
    public void TheWrittenTextOfAnEntry_KeepsItsCase()
    {
        var catalog = One("[U]", [["Finish"], ["Black oxide => blk Ox"]], ["U", "Yes", "Dropdown", null, "Finish", null, null]);
        var draft = Draft(catalog);
        draft.SetValue("U", "Black oxide");

        Assert.Equal("blk Ox", draft.FinalText);
    }

    // ---- units as their own variable, written once after the last measurement -----------------------------------------

    private ArticleCatalog BearingWithAUnitsVariable()
        => One("[TYPE] [OD] x [ID] [UNITS] [MISC]", UnitsList,
            ["TYPE", "Yes", "Text", null, null, null, null],
            ["OD", "Yes", "Number", null, null, null, "OD"],
            ["ID", "Yes", "Number", null, null, null, "ID"],
            ["UNITS", "Yes", "Dropdown", null, "Units", null, null],
            ["MISC", "No", "Text", null, null, null, null]);

    [Fact]
    public void TheUnitIsWrittenOnce_AfterTheLastMeasurement()
    {
        var draft = Draft(BearingWithAUnitsVariable());
        draft.SetValue("TYPE", "roller");
        draft.SetValue("OD", ".250");
        draft.SetValue("ID", ".120");
        draft.SetValue("UNITS", "Inches");

        Assert.Equal("ROLLER .250 OD x .120 ID (in)", draft.FinalText);

        draft.SetValue("UNITS", "Millimeters");
        Assert.Equal("ROLLER .250 OD x .120 ID (mm)", draft.FinalText);
    }

    [Fact]
    public void TheUnitMustBePicked_BeforeTheDescriptionCanBeSaved()
    {
        var draft = Draft(BearingWithAUnitsVariable());
        draft.SetValue("TYPE", "ball");
        draft.SetValue("OD", ".250");
        draft.SetValue("ID", ".120");

        Assert.False(draft.CanSave);
        Assert.Equal("BALL .250 OD x .120 ID [UNITS]", draft.PreviewText);

        draft.SetValue("UNITS", "Inches");
        Assert.True(draft.CanSave);
    }

    [Fact]
    public void MiscInformation_FollowsTheUnit()
    {
        var draft = Draft(BearingWithAUnitsVariable());
        draft.SetValue("TYPE", "ball");
        draft.SetValue("OD", ".250");
        draft.SetValue("ID", ".120");
        draft.SetValue("UNITS", "Inches");
        draft.SetValue("MISC", "sealed");

        Assert.Equal("BALL .250 OD x .120 ID (in) SEALED", draft.FinalText);
    }

    [Fact]
    public void TheMeasurementBoxes_TakeOnlyNumbers_SoNoUnitIsTypedByHand()
    {
        var catalog = BearingWithAUnitsVariable();
        var od = Spec(catalog, "OD");
        var draft = Draft(catalog);
        draft.SetValue("OD", ".250 in");

        Assert.Equal(VariableKind.Number, od.Kind);
        Assert.False(od.HasUnits); // a number with no unit list of its own: the unit comes from the UNITS variable
        Assert.NotNull(draft.GetProblem(od));
        Assert.False(draft.CanSave);
    }

    [Fact]
    public void TheLabelsAppearWithTheirNumbers_AndTheUnitWaitsUntilPicked()
    {
        var draft = Draft(BearingWithAUnitsVariable());

        Assert.Equal("[TYPE] [OD] x [ID] [UNITS]", draft.PreviewText);

        draft.SetValue("OD", ".250");
        Assert.Equal("[TYPE] .250 OD x [ID] [UNITS]", draft.PreviewText);
    }

    [Fact]
    public void TheXBetweenTheMeasurements_KeepsTheCaseWrittenInTheFormat()
    {
        var draft = Draft(BearingWithAUnitsVariable());
        draft.SetValue("TYPE", "ball");
        draft.SetValue("OD", "1");
        draft.SetValue("ID", "2");
        draft.SetValue("UNITS", "Inches");

        Assert.Contains(" x ", draft.FinalText);
        Assert.DoesNotContain(" X ", draft.FinalText);
    }

    // ---- a unit list of a number's own still works ------------------------------------------------------------------------

    private ArticleCatalog BearingWithAUnitBesideEachNumber()
        => One("[TYPE] [OD] x [ID] [MISC]", null,
            ["TYPE", "Yes", "Text", null, null, null, null],
            ["OD", "Yes", "Number", "Inch (in); Millimeter (mm)", null, null, "OD"],
            ["ID", "Yes", "Number", "Inch (in); Millimeter (mm)", null, null, "ID"],
            ["MISC", "No", "Text", null, null, null, null]);

    [Fact]
    public void ANumbersOwnUnitList_StillWritesTheUnitBesideTheNumber()
    {
        var catalog = BearingWithAUnitBesideEachNumber();
        var draft = Draft(catalog);
        draft.SetValue("TYPE", "ball");
        draft.SetValue("OD", ".250");
        draft.SetValue("ID", ".120");
        draft.SetValue("MISC", "sealed");

        Assert.Equal("BALL .250 in OD x .120 in ID SEALED", draft.FinalText);

        draft.SetUnit("OD", Spec(catalog, "OD").Units[1]);
        Assert.Equal("BALL .250 mm OD x .120 in ID SEALED", draft.FinalText);
    }
}
