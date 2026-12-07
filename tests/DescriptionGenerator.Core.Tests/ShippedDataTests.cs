using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

/// <summary>
/// Loads the real data/article_names.xlsx that ships with the app. These tests guard the conversion of the
/// original Excel list: the same Article_Names are enabled, the data check is clean, and filling in the
/// variables reproduces the examples the original list gave.
/// </summary>
public sealed class ShippedDataTests
{
    private static readonly Lazy<ArticleCatalog> Catalog = new(() =>
        ArticleCatalogLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "article_names.xlsx")));

    private static readonly string[] ExpectedEnabled =
    [
        "ACTUATOR", "ADAPTOR", "ASSEMBLY FIXTURE", "BASE", "BEARING", "BLANK", "BRACKET", "CABLE SHUTOFF", "CAP",
        "CLAMP", "COIL MANDREL TOOL", "CORD GRIP", "COVER", "CRIMP DIE", "CRIMP TOOL", "ENCLOSURE", "FACE PLATE",
        "FITTING", "HAND TOOL",
    ];

    [Fact]
    public void TheOriginal19EnabledArticleNamesAreEnabled_AndNothingElseIs()
    {
        Assert.Equal(ExpectedEnabled, Catalog.Value.EnabledArticles.Select(a => a.Name));
    }

    [Fact]
    public void TheListKeepsEveryArticleName_EnabledOrNot()
    {
        Assert.Equal(126, Catalog.Value.Articles.Count);
        Assert.Contains(Catalog.Value.Articles, a => a.Name == "BOLT" && !a.IsEnabled);
        Assert.Contains(Catalog.Value.Articles, a => a.Name == "WIRE" && !a.IsEnabled);
    }

    [Fact]
    public void TheDataCheckIsClean()
    {
        Assert.Empty(Catalog.Value.Issues);
    }

    [Fact]
    public void EveryEnabledArticle_HasAFormat_AndHelpTextForEveryVariable()
    {
        foreach (var article in Catalog.Value.EnabledArticles)
        {
            foreach (var format in article.EnabledFormats)
            {
                Assert.True(format.HasTemplate, $"{article.Name} has no format");
                foreach (var variable in format.Template!.Variables)
                    Assert.False(string.IsNullOrEmpty(article.GetVariableDescription(variable.Name)), $"{article.Name} [{variable.Name}] has no help text");
            }
        }
    }

    [Fact]
    public void CableShutoffAndCrimpDie_OfferTheirVariants()
    {
        var shutoff = Catalog.Value.EnabledArticles.Single(a => a.Name == "CABLE SHUTOFF");
        var die = Catalog.Value.EnabledArticles.Single(a => a.Name == "CRIMP DIE");

        Assert.Equal(["CLASS: STANDARD (STD)", "CLASS: MODIFIED (MOD)", "CLASS: CUSTOM (CUS)"], shutoff.EnabledFormats.Select(f => f.VariantLabel));
        Assert.Equal(["DESIGNED/MANUFACTURED BY FISCHER", "DESIGNED/MANUFACTURED EXTERNALLY"], die.EnabledFormats.Select(f => f.VariantLabel));
    }

    [Fact]
    public void Disabled_IncompleteArticles_KeepTheirNotesInComments()
    {
        var cavity = Catalog.Value.Articles.Single(a => a.Name == "CAVITY INSERT");

        Assert.False(cavity.IsEnabled);
        Assert.Contains("INCOMPLETE", cavity.Comments);
        Assert.Contains("REPLACES CAVITY AND MOLD OF SHAPE", cavity.Comments);
    }

    [Fact]
    public void TheProposedAdditionsStayDisabled_AndAreMarkedAsNotYetInWindchill()
    {
        foreach (var name in new[] { "CABLE", "FRAME", "GAUGE", "MOTOR", "PLATE", "PROBE", "RAIL", "SHAFT", "SWITCH", "THREADED INSERT", "WIRE" })
        {
            var article = Catalog.Value.Articles.Single(a => a.Name == name);
            Assert.False(article.IsEnabled, name);
            Assert.Contains("NOT IN CURRENT WINDCHILL LIST", article.Comments);
        }
    }

    // The examples below are copied from the original Excel list (column E, "ARTICLE_NAME + ART_NAME_COMPL").
    // Each row fills in the variables an engineer would type and expects the example's text - now in capitals (the app
    // forces upper case), except a unit the app inserts itself after a number, which keeps its own case ("0.375 in").
    // A number variable is entered as the number plus a chosen unit, and a toggle (CUSTOM) is switched on instead of typing "CUS".
    public static TheoryData<string, string?, string, string[]> OriginalExamples => new()
    {
        { "ACTUATOR", null, "ACTUATOR LINEAR PNEUMATIC 16 x 50 mm", ["TYPE=LINEAR", "DRIVE=PNEUMATIC", "MISC=16 x 50 mm"] },
        { "ACTUATOR", null, "ACTUATOR ROTARY ELECTRIC 24 VDC", ["TYPE=ROTARY", "DRIVE=ELECTRIC", "MISC=24 VDC"] },
        { "ADAPTOR", null, "ADAPTOR THREAD M8 TO 1/4-20", ["TYPE=THREAD", "INTERFACE A=M8", "INTERFACE B=1/4-20"] },
        { "ADAPTOR", null, "ADAPTOR CONNECTOR M12 TO M8 CUS", ["TYPE=CONNECTOR", "INTERFACE A=M12", "INTERFACE B=M8", "CUSTOM=CUS"] },
        { "ASSEMBLY FIXTURE", null, "ASSEMBLY FIXTURE SOLDERING A10-000-1234", ["USE CASE=SOLDERING", "APPLICATION=A10-000-1234"] },
        { "BLANK", null, "BLANK MP11ZL08 XXX XXX Z1AS", ["APPLICATION=MP11ZL08 XXX XXX Z1AS"] },
        { "BRACKET", null, "BRACKET SENSOR CUS 3DP", ["TYPE=SENSOR", "CUSTOM=CUS", "BUILD TYPE=3DP"] },
        { "CABLE SHUTOFF", "CLASS: STANDARD (STD)", "CABLE SHUTOFF STD A 0.250 in", ["FOOTPRINT=A", "SHUTOFF DIAMETER=0.250 in"] },
        { "CABLE SHUTOFF", "CLASS: MODIFIED (MOD)", "CABLE SHUTOFF MOD B DUAL EXIT .175 in x2", ["FOOTPRINT=B", "MODIFICATION=DUAL EXIT", "SHUTOFF DIAMETER=.175 in x2"] },
        { "CABLE SHUTOFF", "CLASS: CUSTOM (CUS)", "CABLE SHUTOFF CUS A10-000-9999", ["PROJECT=A10-000-9999"] },
        { "CAP", null, "CAP PROTECTIVE MINIMAX 08 PLUG", ["TYPE=PROTECTIVE", "FITS=MINIMAX 08", "MISC=PLUG"] },
        { "CLAMP", null, "CLAMP TOGGLE 750 N HORIZONTAL", ["TYPE=TOGGLE", "SIZE=750 N", "MISC=HORIZONTAL"] },
        { "CLAMP", null, "CLAMP CABLE 6.5 mm CUS 3DP", ["TYPE=CABLE", "SIZE=6.5 mm", "CUSTOM=CUS", "BUILD TYPE=3DP"] },
        { "COIL MANDREL TOOL", null, "COIL MANDREL TOOL 0.375 in", ["MANDREL DIAMETER=0.375 in"] },
        { "CORD GRIP", null, "CORD GRIP 4-8 mm", ["CABLE RANGE=4-8 mm"] },
        { "COVER", null, "COVER 300 x 200 mm CUS MACH", ["DIMENSIONS=300 x 200 mm", "CUSTOM=CUS", "BUILD TYPE=MACH"] },
        { "COVER", null, "COVER Ø2.0 in CUS 3DP", ["DIMENSIONS=Ø2.0 in", "CUSTOM=CUS", "BUILD TYPE=3DP"] },
        { "CRIMP DIE", "DESIGNED/MANUFACTURED BY FISCHER", "CRIMP DIE FERRULE 8.15 mm HEX", ["TYPE=FERRULE", "WIRE RANGE/DIE WIDTH=8.15 mm", "PROFILE=HEX"] },
        { "CRIMP DIE", "DESIGNED/MANUFACTURED EXTERNALLY", "CRIMP DIE DMC X132", ["MANUFACTURER=DMC", "MANUFACTURER PN=X132"] },
        { "CRIMP TOOL", null, "CRIMP TOOL MIL-SPEC M22520/5-01", ["MANUFACTURER=MIL-SPEC", "MANUFACTURER PN=M22520/5-01"] },
        { "FACE PLATE", null, "FACE PLATE TST-1001", ["APPLICATION=TST-1001"] },
        { "FITTING", null, "FITTING 1/2 in MALE QUICK-DIS TO MALE NPTF", ["SIZE=1/2 in", "CONNECTION A=MALE QUICK-DIS", "CONNECTION B=MALE NPTF"] },
        { "HAND TOOL", null, "HAND TOOL SCREWDRIVER PHILIPS NO.2", ["TYPE=SCREWDRIVER", "SUBTYPE=PHILIPS", "DRIVE/SIZE=NO.2"] },
        { "ASSEMBLY FIXTURE", null, "ASSEMBLY FIXTURE CRIMPING PCB-000-123", ["USE CASE=CRIMPING", "APPLICATION=PCB-000-123"] },
        { "BLANK", null, "BLANK A10-000-9999", ["APPLICATION=A10-000-9999"] },
        { "COIL MANDREL TOOL", null, "COIL MANDREL TOOL 2 mm", ["MANDREL DIAMETER=2 mm"] },
        // Deliberately NOT here: the original list's other HAND TOOL example, "HAND TOOL NEEDLE-NOSE PLIERS 6 in". It puts
        // the subtype before the type, which contradicts the format ([TYPE] [OPT. SUBTYPE] ... gives "PLIERS NEEDLE-NOSE 6 in").
        // That is an inconsistency in the original list to be resolved by its owner, not something to paper over here.
    };

    [Theory]
    [MemberData(nameof(OriginalExamples))]
    public void FillingInTheVariables_ReproducesTheOriginalListsExample(string articleName, string? variant, string expectedFullExample, string[] entries)
    {
        var article = Catalog.Value.EnabledArticles.Single(a => a.Name == articleName);
        var draft = new DescriptionDraft(article);
        if (variant is not null)
            draft.SelectFormat(article.EnabledFormats.Single(f => f.VariantLabel == variant));

        var expected = expectedFullExample.ToUpperInvariant();
        foreach (var entry in entries)
        {
            var split = entry.IndexOf('=');
            var name = entry[..split];
            var value = entry[(split + 1)..];

            var spec = draft.Variables.Single(v => v.Name == name);
            if (spec.IsToggle)
            {
                // The example text is what the toggle writes when it is Yes.
                Assert.Equal(spec.YesText, value);
                draft.SetToggle(name, true);
                continue;
            }
            if (spec.IsNumeric)
            {
                // A number variable takes the number only; its unit is picked from the dropdown. The examples are written
                // the way the finished description reads ("2 mm"), so split that back into number + unit.
                var space = value.IndexOf(' ');
                var symbol = value[(space + 1)..];
                draft.SetUnit(name, spec.Units.Single(u => u.Symbol == symbol));
                // The unit is inserted by the app, so it is the one part that stays as written (not in capitals).
                expected = expected.Replace(value.ToUpperInvariant(), value);
                value = value[..space];
            }
            draft.SetValue(name, value);
        }

        Assert.True(draft.CanSave, $"{articleName}: not complete - preview is \"{draft.PreviewText}\"");
        Assert.Equal(expected, $"{articleName} {draft.FinalText}");
    }

    [Fact]
    public void NoFormatInTheFileUsesOptNotation_TheRequiredColumnDecidesInstead()
    {
        foreach (var article in Catalog.Value.Articles)
            foreach (var format in article.Formats)
                Assert.DoesNotContain("OPT.", format.FormatText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheRequiredColumn_DecidesWhichVariablesAreOptional()
    {
        var actuator = Catalog.Value.EnabledArticles.Single(a => a.Name == "ACTUATOR").EnabledFormats[0];
        var optional = actuator.Variables.Where(v => v.IsOptional).Select(v => v.Name);

        Assert.Equal(["MISC"], optional);
        Assert.Equal("[TYPE] [DRIVE] [OPT. MISC]", actuator.DisplayFormat);
    }

    [Fact]
    public void TheSixSingleMeasurementVariables_AreNumbersWithInchAndMillimeterUnits()
    {
        var expected = new[]
        {
            ("COIL MANDREL TOOL", "MANDREL DIAMETER"), ("GAUGE", "SIZE"),
            ("RAIL", "LENGTH"), ("SHAFT", "DIAMETER"), ("SHAFT", "LENGTH"), ("THREADED INSERT", "LENGTH"),
        };

        var withUnits = Catalog.Value.Articles
            .SelectMany(a => a.Definitions.Where(d => d.Kind == VariableKind.Number && d.Units is { Count: > 0 }).Select(d => (a.Name, d.Name)))
            .OrderBy(x => x.Item1).ThenBy(x => x.Item2)
            .ToList();
        Assert.Equal(expected.OrderBy(x => x.Item1).ThenBy(x => x.Item2), withUnits);

        foreach (var (article, variable) in expected)
        {
            var definition = Catalog.Value.Articles.Single(a => a.Name == article).Definitions.Single(d => d.Name == variable);
            Assert.Equal(["Inch (in)", "Millimeter (mm)"], definition.Units!.Select(u => u.Display));
            Assert.Equal(["in", "mm"], definition.Units!.Select(u => u.Symbol));
        }
    }

    [Fact]
    public void BearingsOdAndId_AreNumbersWithNoUnitOfTheirOwn_AndNothingElseIsANumberWithoutUnits()
    {
        var plainNumbers = Catalog.Value.Articles
            .SelectMany(a => a.Definitions.Where(d => d.Kind == VariableKind.Number && d.Units is not { Count: > 0 }).Select(d => (a.Name, d.Name)))
            .OrderBy(x => x.Item2)
            .ToList();

        Assert.Equal([("BEARING", "ID"), ("BEARING", "OD")], plainNumbers);
    }

    [Fact]
    public void ANumberVariable_TakesTheNumberAndTheChosenUnit_AndRejectsOtherText()
    {
        var article = Catalog.Value.EnabledArticles.Single(a => a.Name == "COIL MANDREL TOOL");
        var draft = new DescriptionDraft(article);
        draft.SelectFormat(article.EnabledFormats[0]);
        var diameter = draft.Variables.Single(v => v.Name == "MANDREL DIAMETER");

        draft.SetValue("MANDREL DIAMETER", "0.375");
        Assert.Equal("0.375 in", draft.FinalText); // inches is the first unit, so it is used unless another is picked

        draft.SetUnit("MANDREL DIAMETER", diameter.Units.Single(u => u.Symbol == "mm"));
        Assert.Equal("0.375 mm", draft.FinalText);
        Assert.True(draft.CanSave);

        draft.SetValue("MANDREL DIAMETER", "about 1.5");
        Assert.False(draft.CanSave);
        Assert.NotNull(draft.GetProblem(diameter));
    }

    [Fact]
    public void ShutoffDiameter_IsRequiredForStandardAndModified_ButOptionalForCustom()
    {
        var shutoff = Catalog.Value.EnabledArticles.Single(a => a.Name == "CABLE SHUTOFF");
        bool IsOptional(string variant) => shutoff.EnabledFormats.Single(f => f.VariantLabel == variant)
            .Variables.Single(v => v.Name == "SHUTOFF DIAMETER").IsOptional;

        Assert.False(IsOptional("CLASS: STANDARD (STD)"));
        Assert.False(IsOptional("CLASS: MODIFIED (MOD)"));
        Assert.True(IsOptional("CLASS: CUSTOM (CUS)"));
    }

    [Fact]
    public void EveryCustomVariable_IsAYesNoToggle_ThatAddsCUS()
    {
        var withCustom = Catalog.Value.Articles.Where(a => a.Definitions.Any(d => d.Name == "CUSTOM")).ToList();
        Assert.Equal(9, withCustom.Count);

        foreach (var article in withCustom)
        {
            var definition = article.Definitions.Single(d => d.Name == "CUSTOM");
            Assert.Equal(VariableKind.Toggle, definition.Kind);
            Assert.Equal("CUS", definition.YesText);
        }
    }

    [Fact]
    public void ACustomToggle_WritesCUSWhereTheVariableSits_OnlyWhenSwitchedOn()
    {
        var article = Catalog.Value.EnabledArticles.Single(a => a.Name == "BRACKET");
        var draft = new DescriptionDraft(article);
        draft.SelectFormat(article.EnabledFormats[0]);
        draft.SetValue("TYPE", "sensor");
        draft.SetValue("BUILD TYPE", "3dp");

        Assert.True(draft.CanSave); // a toggle left at No does not block saving
        Assert.Equal("SENSOR 3DP", draft.FinalText);

        draft.SetToggle("CUSTOM", true);
        Assert.Equal("SENSOR CUS 3DP", draft.FinalText);

        draft.SetToggle("CUSTOM", false);
        Assert.Equal("SENSOR 3DP", draft.FinalText);
    }

    [Fact]
    public void WhatTheEngineerTypesIsInCapitals_ButTextFromTheWorkbookKeepsItsCase()
    {
        var article = Catalog.Value.EnabledArticles.Single(a => a.Name == "BEARING");
        var draft = new DescriptionDraft(article);
        draft.SelectFormat(article.EnabledFormats[0]);
        draft.SetValue("TYPE", "ball, sealed");
        draft.SetValue("OD", "1.500");
        draft.SetValue("ID", "10");
        draft.SetValue("UNITS", "Millimeters");
        draft.SetValue("MISC", "ok");

        // The lowercase x between the measurements, the OD / ID labels and the unit come from the workbook and are not typed.
        Assert.Equal("BALL, SEALED 1.500 OD x 10 ID (mm) OK", draft.FinalText);
    }

    [Fact]
    public void TheBearingDescription_WritesTheUnitOnce_AfterTheOdAndId()
    {
        var article = Catalog.Value.EnabledArticles.Single(a => a.Name == "BEARING");
        var draft = new DescriptionDraft(article);
        draft.SelectFormat(article.EnabledFormats[0]);

        Assert.Equal("[TYPE] [OD] x [ID] [UNITS] [OPT. MISC]", draft.Format!.DisplayFormat);
        Assert.Equal(["TYPE", "OD", "ID", "UNITS", "MISC"], draft.Variables.Select(v => v.Name));
        Assert.Equal("OD", draft.Variables.Single(v => v.Name == "OD").TextAfter);
        Assert.Equal("ID", draft.Variables.Single(v => v.Name == "ID").TextAfter);

        // The engineer types the type and the two numbers, then picks the unit. Nothing else is typed.
        draft.SetValue("TYPE", "roller");
        draft.SetValue("OD", ".250");
        draft.SetValue("ID", ".120");
        Assert.False(draft.CanSave); // the unit has to be picked
        Assert.Equal("ROLLER .250 OD x .120 ID [UNITS]", draft.PreviewText);

        draft.SetValue("UNITS", "Inches");
        Assert.Equal("ROLLER .250 OD x .120 ID (in)", draft.FinalText);

        draft.SetValue("UNITS", "Millimeters");
        Assert.Equal("ROLLER .250 OD x .120 ID (mm)", draft.FinalText);
    }

    [Fact]
    public void TheBearingUnits_AreADropdownThatShowsInchesAndMillimeters_AndWritesTheUnitInBrackets()
    {
        var article = Catalog.Value.EnabledArticles.Single(a => a.Name == "BEARING");
        var units = article.EnabledFormats[0].Variables.Single(v => v.Name == "UNITS");

        Assert.Equal(VariableKind.Dropdown, units.Kind);
        Assert.False(units.IsOptional);
        Assert.Equal(["Inches", "Millimeters"], units.Choices.Select(c => c.Display));
        Assert.Equal(["(in)", "(mm)"], units.Choices.Select(c => c.Text));
    }

    [Fact]
    public void TheBearingMeasurements_CannotHaveAUnitTypedIn()
    {
        var article = Catalog.Value.EnabledArticles.Single(a => a.Name == "BEARING");
        var draft = new DescriptionDraft(article);
        draft.SelectFormat(article.EnabledFormats[0]);
        draft.SetValue("OD", ".250 in");

        Assert.NotNull(draft.GetProblem(draft.Variables.Single(v => v.Name == "OD")));
    }

    [Fact]
    public void TheBearingExampleInTheFile_ShowsTheUnitAtTheEnd()
    {
        var bearing = Catalog.Value.EnabledArticles.Single(a => a.Name == "BEARING");

        Assert.Equal(["BEARING BALL .250 OD x .120 ID (in)"], bearing.EnabledFormats[0].Examples);
    }

    [Fact]
    public void TheOnlyDropdownInTheFile_IsBearingsUnits_AndTheOtherListsAreNotInUseYet()
    {
        // Bearing Type and Hand Tool Type are on the Lists sheet to be switched on (Type = Dropdown, List = the list's name).
        // Nothing uses them in the shipped file, because a dropdown offers only what is on its list and both lists in the
        // source end in "ETC.".
        var dropdowns = Catalog.Value.Articles
            .SelectMany(a => a.Definitions.Where(d => d.Kind == VariableKind.Dropdown).Select(d => (a.Name, d.Name, d.ListName)))
            .ToList();

        Assert.Equal([("BEARING", "UNITS", "Units")], dropdowns);
        Assert.Empty(Catalog.Value.Issues);
    }

    [Fact]
    public void EveryExampleInTheFile_StartsWithItsOwnArticleName()
    {
        // The examples are shown as ARTICLE_NAME + ART_NAME_COMPL, so each must begin with its Article_Name.
        foreach (var article in Catalog.Value.EnabledArticles)
            foreach (var example in article.EnabledFormats.SelectMany(f => f.Examples))
                Assert.StartsWith(article.Name + " ", example);
    }
}
