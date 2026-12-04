using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

public sealed class DescriptionDraftTests
{
    private static ArticleName Article(string name, params (string Variant, string Format, bool Enabled)[] rows)
        => new(name,
            rows.Select((r, i) => new DescriptionFormat(r.Variant, r.Format, r.Enabled, [], string.Empty, i + 2)).ToList(),
            new Dictionary<string, string>());

    private static ArticleName Simple(string format = "[TYPE] [DRIVE] [OPT. MISC]") => Article("ACTUATOR", ("", format, true));

    [Fact]
    public void SaveIsDisabled_UntilEveryRequiredVariableIsFilled()
    {
        var draft = new DescriptionDraft(Simple());
        Assert.False(draft.CanSave);

        draft.SetValue("TYPE", "LINEAR");
        Assert.False(draft.CanSave);

        draft.SetValue("DRIVE", "   ");
        Assert.False(draft.CanSave);

        draft.SetValue("DRIVE", "PNEUMATIC");
        Assert.True(draft.CanSave);
    }

    [Fact]
    public void OptionalVariableDoesNotBlockSaving_AndIsDroppedWhenBlank()
    {
        var draft = new DescriptionDraft(Simple());
        draft.SetValue("TYPE", "LINEAR");
        draft.SetValue("DRIVE", "PNEUMATIC");

        Assert.Equal("LINEAR PNEUMATIC", draft.FinalText);

        draft.SetValue("MISC", "16 x 50 mm");
        Assert.Equal("LINEAR PNEUMATIC 16 X 50 MM", draft.FinalText);
    }

    [Fact]
    public void FinalText_ThrowsWhileIncomplete()
    {
        Assert.Throws<InvalidOperationException>(() => new DescriptionDraft(Simple()).FinalText);
    }

    [Fact]
    public void PreviewShowsMissingRequiredNames_WhileEditing()
    {
        var draft = new DescriptionDraft(Simple());
        draft.SetValue("TYPE", "LINEAR");

        Assert.Equal("LINEAR [DRIVE]", draft.PreviewText);
    }

    [Fact]
    public void ArticleWithOneFormat_IsPreselected_AndNeedsNoChoice()
    {
        var draft = new DescriptionDraft(Simple());

        Assert.False(draft.NeedsFormatChoice);
        Assert.NotNull(draft.Format);
        Assert.Equal(3, draft.Variables.Count);
    }

    [Fact]
    public void ArticleWithSeveralFormats_ShowsNoBoxesUntilOneIsChosen_AndCannotBeSaved()
    {
        var draft = new DescriptionDraft(Article("CABLE SHUTOFF", ("STANDARD", "STD [FOOTPRINT]", true), ("CUSTOM", "CUS [PROJECT]", true)));

        Assert.True(draft.NeedsFormatChoice);
        Assert.Null(draft.Format);
        Assert.Empty(draft.Variables);
        Assert.False(draft.CanSave);
    }

    [Fact]
    public void ChoosingAVariant_ChangesTheVariablesAndTheFixedText()
    {
        var article = Article("CABLE SHUTOFF", ("STANDARD", "STD [FOOTPRINT] [OPT. MISC]", true), ("CUSTOM", "CUS [PROJECT]", true));
        var draft = new DescriptionDraft(article);

        draft.SelectFormat(article.Formats[0]);
        draft.SetValue("FOOTPRINT", "A");
        Assert.Equal("STD A", draft.FinalText);
        Assert.Equal("STANDARD", draft.VariantLabel);

        draft.SelectFormat(article.Formats[1]);
        Assert.False(draft.CanSave);
        draft.SetValue("PROJECT", "A10-000-9999");
        Assert.Equal("CUS A10-000-9999", draft.FinalText);
        Assert.Equal("CUSTOM", draft.VariantLabel);
    }

    [Fact]
    public void SwitchingVariants_KeepsWhatWasTypedForSharedVariables()
    {
        var article = Article("X", ("ONE", "[SIZE] [A]", true), ("TWO", "[SIZE] [B]", true));
        var draft = new DescriptionDraft(article);
        draft.SelectFormat(article.Formats[0]);
        draft.SetValue("SIZE", "5 mm");

        draft.SelectFormat(article.Formats[1]);

        Assert.Equal("5 mm", draft.GetValue("size"));   // what was typed is remembered as typed
        Assert.Equal("5 MM [B]", draft.PreviewText);    // the description itself is in capitals
    }

    [Fact]
    public void DisabledVariantsAreNotOffered()
    {
        var draft = new DescriptionDraft(Article("X", ("ON", "[A]", true), ("OFF", "[B]", false)));

        Assert.Single(draft.AvailableFormats);
        Assert.False(draft.NeedsFormatChoice);
        Assert.Equal("ON", draft.Format!.VariantLabel);
    }

    [Fact]
    public void SelectFormat_RejectsAFormatFromAnotherArticle()
    {
        var draft = new DescriptionDraft(Simple());
        var other = Article("OTHER", ("", "[A]", true)).Formats[0];

        Assert.Throws<ArgumentException>(() => draft.SelectFormat(other));
    }

    // ---- Master Override --------------------------------------------------------------------------

    [Fact]
    public void Override_CanSaveAnyNonBlankTextWithoutFillingVariables_AndIsRecorded()
    {
        var draft = new DescriptionDraft(Simple());
        draft.SetOverride(true);
        Assert.False(draft.CanSave);

        draft.OverrideText = "  CUSTOM   LINEAR ACTUATOR  ";

        Assert.True(draft.CanSave);
        Assert.Equal("CUSTOM LINEAR ACTUATOR", draft.FinalText);
        Assert.True(draft.IsOverride);
        Assert.Equal(string.Empty, draft.VariantLabel);
    }

    [Fact]
    public void Override_StartsFromWhatWasBuiltSoFar_WithoutPlaceholders()
    {
        var draft = new DescriptionDraft(Simple());
        draft.SetValue("TYPE", "LINEAR");

        draft.SetOverride(true);

        Assert.Equal("LINEAR", draft.OverrideText);
    }

    [Fact]
    public void Override_DoesNotClobberCustomTextAlreadyTyped_WhenToggledBackOn()
    {
        var draft = new DescriptionDraft(Simple());
        draft.SetOverride(true);
        draft.OverrideText = "MY TEXT";
        draft.SetOverride(false);
        draft.SetValue("TYPE", "LINEAR");

        draft.SetOverride(true);

        Assert.Equal("MY TEXT", draft.OverrideText);
    }

    [Fact]
    public void TurningOverrideOff_ReturnsToTheVariableBasedDescription()
    {
        var draft = new DescriptionDraft(Simple());
        draft.SetValue("TYPE", "LINEAR");
        draft.SetValue("DRIVE", "PNEUMATIC");
        draft.SetOverride(true);
        draft.OverrideText = "SOMETHING ELSE";

        draft.SetOverride(false);

        Assert.Equal("LINEAR PNEUMATIC", draft.FinalText);
        Assert.False(draft.IsOverride);
    }

    [Theory]
    [InlineData("TBD")]
    [InlineData("N/A")]
    [InlineData("")]
    public void ArticleWithNoFormat_ForcesOverride_AndCannotBeTurnedOff(string format)
    {
        var draft = new DescriptionDraft(Article("X", ("", format, true)));

        Assert.True(draft.IsOverride);
        Assert.True(draft.OverrideIsMandatory);

        draft.SetOverride(false);

        Assert.True(draft.IsOverride);
    }

    [Fact]
    public void HasInput_IsFalseUntilSomethingIsTyped()
    {
        var draft = new DescriptionDraft(Simple());
        Assert.False(draft.HasInput);

        draft.SetValue("TYPE", " ");
        Assert.False(draft.HasInput);

        draft.SetValue("TYPE", "LINEAR");
        Assert.True(draft.HasInput);
    }
}
