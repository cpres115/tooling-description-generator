using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

/// <summary>
/// The Type column of the Variables sheet (Text / Number / Toggle), the Text_If_Yes column, the capital-letters rule and
/// the Article_Name + description length.
/// </summary>
public sealed class VariableTypeTests : TempFileTest
{
    private static readonly object?[] ArticleHeader = ["Article_Name", "Enabled", "Variant", "Description_Format", "Examples", "Comments"];
    private static readonly object?[] Header = ["Article_Name", "Variable", "Required", "Type", "Units", "Text_If_Yes", "Description", "Variant"];

    private ArticleCatalog Load(object?[][] articles, object?[][] variables)
    {
        var path = TempPath(".xlsx");
        TestWorkbook.Write(path, ("Articles", articles), ("Variables", variables));
        return ArticleCatalogLoader.Load(path);
    }

    /// <summary>An article "X" with the given format and Variables rows (each row: Variable, Required, Type, Units, Text_If_Yes).</summary>
    private ArticleCatalog One(string format, params object?[][] rows)
        => Load([ArticleHeader, ["X", "Enabled", null, format, null, null]],
                [Header, .. rows.Select(r => new object?[] { "X", r[0], r[1], r[2], r[3], r[4], "help", null })]);

    private static VariableSpec Spec(ArticleCatalog catalog, string name) => catalog.Articles[0].Formats[0].Variables.Single(v => v.Name == name);

    // ---- reading the Type column ---------------------------------------------------------------------------

    [Theory]
    [InlineData("Text", VariableKind.Text)]
    [InlineData("String", VariableKind.Text)]
    [InlineData("Strings", VariableKind.Text)]
    [InlineData("Number", VariableKind.Number)]
    [InlineData("With Units", VariableKind.Number)]
    [InlineData("float", VariableKind.Number)]
    [InlineData("Toggle", VariableKind.Toggle)]
    [InlineData("Yes/No", VariableKind.Toggle)]
    [InlineData("  toggle ", VariableKind.Toggle)]
    public void TypeNamesAreRecognized_RegardlessOfCaseAndSpelling(string typeCell, VariableKind expected)
    {
        var catalog = One("[A]", ["A", "No", typeCell, "Inch (in)", "CUS"]);

        Assert.Equal(expected, Spec(catalog, "A").Kind);
    }

    [Fact]
    public void ABlankType_MeansText()
    {
        var catalog = One("[A]", ["A", "Yes", null, null, null]);

        Assert.Equal(VariableKind.Text, Spec(catalog, "A").Kind);
        Assert.Empty(catalog.Issues);
    }

    [Fact]
    public void AnUnknownType_IsTreatedAsText_AndFlagged()
    {
        var catalog = One("[A]", ["A", "Yes", "Gizmo", null, null]);

        Assert.Equal(VariableKind.Text, Spec(catalog, "A").Kind);
        Assert.Contains(catalog.Issues, i => i.Contains("Gizmo") && i.Contains("Text, Number, Toggle or Dropdown"));
    }

    [Fact]
    public void TheOlderNumberRequiredColumn_StillMeansNumber_WhenThereIsNoTypeValue()
    {
        var path = TempPath(".xlsx");
        TestWorkbook.Write(path,
            ("Articles", [ArticleHeader, ["X", "Enabled", null, "[A] [B]", null, null]]),
            ("Variables", [["Article_Name", "Variable", "Required", "Number_Required", "Units", "Description"],
                           ["X", "A", "Yes", "Yes", "Inch (in)", "a"], ["X", "B", "Yes", "No", null, "b"]]));

        var format = ArticleCatalogLoader.Load(path).Articles[0].Formats[0];

        Assert.Equal(VariableKind.Number, format.Variables[0].Kind);
        Assert.Equal(VariableKind.Text, format.Variables[1].Kind);
    }

    [Fact]
    public void ATypeValue_BeatsTheOlderNumberRequiredColumn()
    {
        var path = TempPath(".xlsx");
        TestWorkbook.Write(path,
            ("Articles", [ArticleHeader, ["X", "Enabled", null, "[A]", null, null]]),
            ("Variables", [["Article_Name", "Variable", "Required", "Number_Required", "Type", "Description"], ["X", "A", "Yes", "Yes", "Text", "a"]]));

        Assert.Equal(VariableKind.Text, ArticleCatalogLoader.Load(path).Articles[0].Formats[0].Variables[0].Kind);
    }

    [Fact]
    public void TheColumnsCanBeInAnyOrder()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", null, "[CUSTOM]", null, null]],
            [["Text_If_Yes", "Description", "Variable", "Type", "Article_Name"], ["CUS", "d", "CUSTOM", "Toggle", "X"]]);

        var spec = Spec(catalog, "CUSTOM");
        Assert.True(spec.IsToggle);
        Assert.Equal("CUS", spec.YesText);
    }

    // ---- toggles ---------------------------------------------------------------------------------------------

    [Fact]
    public void AToggle_IsAlwaysOptional_ShowsAsOptInTheFormat_AndNeverBlocksSaving()
    {
        var catalog = One("[A] [CUSTOM]", ["A", "Yes", "Text", null, null], ["CUSTOM", "Yes", "Toggle", null, "CUS"]);
        var format = catalog.Articles[0].Formats[0];

        Assert.True(Spec(catalog, "CUSTOM").IsOptional);   // even though Required says Yes - a toggle has no "unfilled" state
        Assert.Equal("[A] [OPT. CUSTOM]", format.DisplayFormat);

        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("A", "one");
        Assert.True(draft.CanSave);
        Assert.Equal("ONE", draft.FinalText);
    }

    [Fact]
    public void ASwitchedOnToggle_WritesItsTextWhereTheVariableSits()
    {
        var catalog = One("[A] [CUSTOM] [B]", ["A", "Yes", "Text", null, null], ["CUSTOM", "No", "Toggle", null, "CUS"], ["B", "Yes", "Text", null, null]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("A", "one");
        draft.SetValue("B", "two");
        Assert.Equal("ONE TWO", draft.FinalText);

        draft.SetToggle("CUSTOM", true);

        Assert.Equal("ONE CUS TWO", draft.FinalText);
        Assert.True(draft.GetToggle("custom")); // names are matched without regard to case
        Assert.Contains(draft.Render(), s => s.Kind == SpanKind.Value && s.Text == "CUS");
    }

    [Fact]
    public void EachToggleHasItsOwnText()
    {
        var catalog = One("[CUSTOM] [PROTOTYPE]", ["CUSTOM", "No", "Toggle", null, "CUS"], ["PROTOTYPE", "No", "Toggle", null, "PROTO"]);
        var draft = new DescriptionDraft(catalog.Articles[0]);

        draft.SetToggle("PROTOTYPE", true);
        Assert.Equal("PROTO", draft.FinalText);

        draft.SetToggle("CUSTOM", true);
        Assert.Equal("CUS PROTO", draft.FinalText);
    }

    [Fact]
    public void AToggleWithNothingElseOn_LeavesTheDescriptionEmpty_SoThereIsNothingToSave()
    {
        var catalog = One("[CUSTOM]", ["CUSTOM", "No", "Toggle", null, "CUS"]);
        var draft = new DescriptionDraft(catalog.Articles[0]);

        Assert.False(draft.CanSave);

        draft.SetToggle("CUSTOM", true);
        Assert.True(draft.CanSave);
        Assert.Equal("CUS", draft.FinalText);
    }

    [Fact]
    public void SwitchingAToggleOn_CountsAsInput_ForTheDiscardWarning()
    {
        var catalog = One("[A] [CUSTOM]", ["A", "Yes", "Text", null, null], ["CUSTOM", "No", "Toggle", null, "CUS"]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        Assert.False(draft.HasInput);

        draft.SetToggle("CUSTOM", true);

        Assert.True(draft.HasInput);
    }

    [Fact]
    public void ATogglesText_IsWrittenExactlyAsItIsOnTheSheet()
    {
        var catalog = One("[A] [CUSTOM]", ["A", "Yes", "Text", null, null], ["CUSTOM", "No", "Toggle", null, "cus"]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("A", "x");
        draft.SetToggle("CUSTOM", true);

        Assert.Equal("X cus", draft.FinalText); // typed text is capitals; text from the sheet keeps the sheet's case
    }

    [Fact]
    public void AVariantRow_CanGiveAToggleADifferentText()
    {
        var catalog = Load(
            [ArticleHeader, ["X", "Enabled", "ONE", "[CUSTOM]", null, null], ["X", "Enabled", "TWO", "[CUSTOM]", null, null]],
            [Header,
             ["X", "CUSTOM", "No", "Toggle", null, "CUS", "h", null],
             ["X", "CUSTOM", null, null, null, "SPECIAL", null, "TWO"]]);
        var article = catalog.Articles[0];

        var one = article.Formats[0].Variables[0];
        var two = article.Formats[1].Variables[0];
        Assert.Equal("CUS", one.YesText);
        Assert.Equal("SPECIAL", two.YesText);
        Assert.True(two.IsToggle); // the variant row left Type blank, so it inherits Toggle
    }

    // ---- Data check ---------------------------------------------------------------------------------------------

    [Fact]
    public void AToggleWithoutText_IsFlagged()
    {
        var catalog = One("[CUSTOM]", ["CUSTOM", "No", "Toggle", null, null]);

        Assert.Contains(catalog.Issues, i => i.Contains("CUSTOM") && i.Contains("Text_If_Yes is blank"));
    }

    [Fact]
    public void TextIfYesOnANonToggle_IsFlagged()
    {
        var catalog = One("[A]", ["A", "Yes", "Text", null, "CUS"]);

        Assert.Contains(catalog.Issues, i => i.Contains("Text_If_Yes") && i.Contains("not Toggle"));
    }

    [Fact]
    public void RequiredYesOnAToggle_IsFlaggedAsIgnored()
    {
        var catalog = One("[CUSTOM]", ["CUSTOM", "Yes", "Toggle", null, "CUS"]);

        Assert.Contains(catalog.Issues, i => i.Contains("Required is Yes on a Toggle"));
    }

    [Fact]
    public void UnitsOnAToggle_AreFlaggedAsIgnored()
    {
        var catalog = One("[CUSTOM]", ["CUSTOM", "No", "Toggle", "Inch (in)", "CUS"]);

        Assert.Contains(catalog.Issues, i => i.Contains("Units") && i.Contains("Type is not Number"));
    }

    [Fact]
    public void AWellFormedToggleAndNumber_ProduceNoIssues()
    {
        var catalog = One("[SIZE] [CUSTOM]", ["SIZE", "Yes", "Number", "Inch (in); Millimeter (mm)", null], ["CUSTOM", "No", "Toggle", null, "CUS"]);

        Assert.Empty(catalog.Issues);
    }

    // ---- capital letters ---------------------------------------------------------------------------------------

    [Fact]
    public void TypedText_IsInCapitals_ButFixedTextInTheFormatKeepsItsCase()
    {
        var catalog = One("[A] to [B]", ["A", "Yes", "Text", null, null], ["B", "Yes", "Text", null, null]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("A", "m8 thread");
        draft.SetValue("B", "1/4-20");

        Assert.Equal("M8 THREAD to 1/4-20", draft.FinalText);
        Assert.Equal("m8 thread", draft.GetValue("A")); // what was typed is kept as typed; capitals are applied to the description
    }

    [Fact]
    public void TheUnitAnAppInserts_KeepsItsOwnCase_ButTheRestIsInCapitals()
    {
        var catalog = One("[TYPE] [SIZE] [MISC]",
            ["TYPE", "Yes", "Text", null, null],
            ["SIZE", "Yes", "Number", "Inch (in); Millimeter (mm)", null],
            ["MISC", "No", "Text", null, null]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("TYPE", "ball");
        draft.SetValue("SIZE", "1.5");
        draft.SetValue("MISC", "sealed 2 mm");

        Assert.Equal("BALL 1.5 in SEALED 2 MM", draft.FinalText);

        draft.SetUnit("SIZE", Spec(catalog, "SIZE").Units[1]);
        Assert.Equal("BALL 1.5 mm SEALED 2 MM", draft.FinalText);
    }

    [Fact]
    public void TheMicroSign_IsNotTurnedIntoAGreekCapital()
    {
        Assert.Equal("10 µM", TextCasing.ToUpper("10 µm"));
    }

    [Theory]
    [InlineData("", "a", "A")]                      // typing the first letter
    [InlineData("AB", "ABc", "ABC")]                // typing at the end
    [InlineData("AC", "AbC", "ABC")]                // typing in the middle
    [InlineData("AA", "AaA", "AAA")]                // typing next to the same letter
    [InlineData("1.5 in", "1.5 in x", "1.5 in X")]  // text already there (the app's unit) is left alone
    [InlineData("1.5 in", "ball 1.5 in", "BALL 1.5 in")]
    [InlineData("ABC", "AC", "AC")]                 // deleting changes nothing
    [InlineData("1.5 in", "1.5 in", "1.5 in")]
    public void OnlyNewlyTypedText_IsTurnedIntoCapitals(string before, string after, string expected)
        => Assert.Equal(expected, TextCasing.UppercaseInserted(before, after));

    [Fact]
    public void PastedText_IsTurnedIntoCapitals_InOneGo()
        => Assert.Equal("1.5 in SEALED, M8", TextCasing.UppercaseInserted("1.5 in", "1.5 in sealed, m8"));

    [Fact]
    public void OverrideText_TypedByTheEngineer_IsForcedToCapitals_ButTheSeededUnitIsKept()
    {
        var catalog = One("[SIZE] [MISC]", ["SIZE", "Yes", "Number", "Inch (in)", null], ["MISC", "No", "Text", null, null]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("SIZE", "1.5");

        draft.SetOverride(true);
        Assert.Equal("1.5 in", draft.OverrideText); // started from what was built, unit as inserted

        draft.OverrideText = "1.5 in sealed";
        Assert.Equal("1.5 in SEALED", draft.OverrideText);
        Assert.Equal("1.5 in SEALED", draft.FinalText);

        draft.OverrideText = "special " + draft.OverrideText;
        Assert.Equal("SPECIAL 1.5 in SEALED", draft.OverrideText);
    }

    // ---- Article_Name + description length -------------------------------------------------------------------------

    [Fact]
    public void TheLengthCountsTheArticleName_ASpace_AndTheDescription()
    {
        var catalog = One("[A]", ["A", "Yes", "Text", null, null]);
        var draft = new DescriptionDraft(catalog.Articles[0]); // the article is called "X"
        draft.SetValue("A", "ball 1 in");

        Assert.Equal("X".Length + 1 + "BALL 1 IN".Length, draft.FullStringLength);
    }

    [Fact]
    public void BeforeAnythingIsTyped_OnlyTheArticleNameCounts_AndPlaceholdersAreNotCounted()
    {
        var catalog = Load(
            [ArticleHeader, ["BEARING", "Enabled", null, "[TYPE] [OD]", null, null]],
            [Header, ["BEARING", "TYPE", "Yes", "Text", null, null, "t", null], ["BEARING", "OD", "Yes", "Text", null, null, "o", null]]);
        var draft = new DescriptionDraft(catalog.Articles[0]);

        Assert.Equal(7, draft.FullStringLength);

        draft.SetValue("TYPE", "ball");
        Assert.Equal("BEARING BALL".Length, draft.FullStringLength); // [OD] is still a placeholder, so it adds nothing
    }

    [Theory]
    [InlineData(32, false)]   // BEARING (7) + space + 32 = 40
    [InlineData(33, true)]    // 41
    public void TheWarningAppears_OnlyAboveFortyCharacters(int descriptionLength, bool tooLong)
    {
        var catalog = Load(
            [ArticleHeader, ["BEARING", "Enabled", null, "[TYPE]", null, null]],
            [Header, ["BEARING", "TYPE", "Yes", "Text", null, null, "t", null]]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetValue("TYPE", new string('a', descriptionLength));

        Assert.Equal(7 + 1 + descriptionLength, draft.FullStringLength);
        Assert.Equal(tooLong, draft.FullStringIsTooLong);
        Assert.Equal(40, DescriptionDraft.FullStringWarningLength);
    }

    [Fact]
    public void WhenOverridingTheLengthCountsTheCustomText()
    {
        var catalog = One("[A]", ["A", "Yes", "Text", null, null]);
        var draft = new DescriptionDraft(catalog.Articles[0]);
        draft.SetOverride(true);
        draft.OverrideText = new string('b', 45);

        Assert.Equal(1 + 1 + 45, draft.FullStringLength);
        Assert.True(draft.FullStringIsTooLong);
    }
}
