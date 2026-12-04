using DescriptionGenerator.Core;

namespace DescriptionGenerator.Core.Tests;

public sealed class DescriptionTemplateTests
{
    private static Func<string, string?> Values(params (string Name, string Value)[] pairs)
    {
        var map = pairs.ToDictionary(p => DescriptionTemplate.KeyOf(p.Name), p => p.Value);
        return name => map.GetValueOrDefault(DescriptionTemplate.KeyOf(name));
    }

    private static string Text(DescriptionTemplate t, Func<string, string?> values)
        => DescriptionTemplate.Flatten(t.Render(values));

    [Fact]
    public void Parse_FindsRequiredAndOptionalVariablesInOrder()
    {
        var t = DescriptionTemplate.Parse("[TYPE] [DRIVE] [OPT. MISC]");

        Assert.Equal(
            [new TemplateVariable("TYPE", false), new TemplateVariable("DRIVE", false), new TemplateVariable("MISC", true)],
            t.Variables);
    }

    [Theory]
    [InlineData("[OPT. MISC]")]
    [InlineData("[opt. misc]")]
    [InlineData("[OPT.MISC]")]
    [InlineData("[OPTIONAL MISC]")]
    [InlineData("[  OPT.   MISC  ]")]
    public void Parse_AcceptsTheOptionalPrefixInTheForms_ThatAreEasyToTypeByHand(string token)
    {
        var variable = Assert.Single(DescriptionTemplate.Parse(token).Variables);

        Assert.True(variable.IsOptional);
        Assert.Equal("MISC", variable.Name.ToUpperInvariant());
    }

    [Fact]
    public void Parse_DoesNotMistakeAVariableThatMerelyStartsWithOpt_ForOptional()
    {
        var variable = Assert.Single(DescriptionTemplate.Parse("[OPTICAL SIZE]").Variables);

        Assert.False(variable.IsOptional);
        Assert.Equal("OPTICAL SIZE", variable.Name);
    }

    [Fact]
    public void Parse_TrimsTrailingSpaceInsideBrackets_AsInTheOriginalHandToolFormat()
    {
        var t = DescriptionTemplate.Parse("[TYPE] [OPT. DRIVE/SIZE ] [OPT. MISC]");

        Assert.Equal("DRIVE/SIZE", t.Variables[1].Name);
    }

    [Fact]
    public void Parse_RepeatedVariable_IsOneVariable_AndRequiredIfAnyOccurrenceIsRequired()
    {
        var t = DescriptionTemplate.Parse("[SIZE] x [OPT. size]");

        var variable = Assert.Single(t.Variables);
        Assert.False(variable.IsOptional);
    }

    [Fact]
    public void Render_SubstitutesValues_AndKeepsFixedText()
    {
        var t = DescriptionTemplate.Parse("[TYPE] [INTERFACE A] TO [INTERFACE B] [OPT. CUSTOM] [OPT. MISC]");

        var text = Text(t, Values(("TYPE", "THREAD"), ("INTERFACE A", "M8"), ("INTERFACE B", "1/4-20")));

        Assert.Equal("THREAD M8 TO 1/4-20", text);
    }

    [Fact]
    public void Render_UnfilledRequiredVariableShowsItsName_AndUnfilledOptionalDisappears()
    {
        var t = DescriptionTemplate.Parse("[TYPE] [DRIVE] [OPT. MISC]");

        var spans = t.Render(Values(("TYPE", "LINEAR")));

        Assert.Equal("LINEAR [DRIVE]", DescriptionTemplate.Flatten(spans));
        Assert.Equal(
            [SpanKind.Value, SpanKind.Text, SpanKind.Missing],
            spans.Select(s => s.Kind));
    }

    [Fact]
    public void Render_DroppedOptionalInTheMiddleLeavesNoDoubleSpace()
    {
        var t = DescriptionTemplate.Parse("[A] [OPT. B] [C]");

        Assert.Equal("1 3", Text(t, Values(("A", "1"), ("C", "3"))));
    }

    [Fact]
    public void Render_TrimsValues_AndCollapsesInternalWhitespaceAndLineBreaks()
    {
        var t = DescriptionTemplate.Parse("[A] [B]");

        Assert.Equal("16 x 50 mm OK", Text(t, Values(("A", "  16   x\t50\r\nmm "), ("B", "OK"))));
    }

    [Fact]
    public void Render_WhitespaceOnlyValueCountsAsBlank()
    {
        var t = DescriptionTemplate.Parse("[A] [OPT. B]");

        Assert.Equal("X", Text(t, Values(("A", "X"), ("B", "   "))));
    }

    [Fact]
    public void Render_AdjacentVariablesWithoutSpaceStayJoined()
    {
        var t = DescriptionTemplate.Parse("[A]/[B]");

        Assert.Equal("5/8", Text(t, Values(("A", "5"), ("B", "8"))));
    }

    [Fact]
    public void Render_VariableNamesMatchRegardlessOfCase()
    {
        var t = DescriptionTemplate.Parse("[Type]");

        Assert.Equal("LINEAR", Text(t, Values(("TYPE", "LINEAR"))));
    }

    [Fact]
    public void Render_EverythingBlankAndOptional_IsEmpty()
    {
        var t = DescriptionTemplate.Parse("[OPT. A] [OPT. B]");

        Assert.Equal(string.Empty, Text(t, Values()));
    }

    [Fact]
    public void IsComplete_RequiresEveryRequiredVariable_ButNoOptionalOnes()
    {
        var t = DescriptionTemplate.Parse("[TYPE] [DRIVE] [OPT. MISC]");

        Assert.False(t.IsComplete(Values(("TYPE", "LINEAR"))));
        Assert.False(t.IsComplete(Values(("TYPE", "LINEAR"), ("DRIVE", "  "))));
        Assert.True(t.IsComplete(Values(("TYPE", "LINEAR"), ("DRIVE", "PNEUMATIC"))));
    }

    [Theory]
    [InlineData("[TYPE")]
    [InlineData("TYPE]")]
    [InlineData("[A] [[B]")]
    public void Parse_ReportsUnbalancedBrackets_ButStillWorks(string format)
    {
        var t = DescriptionTemplate.Parse(format);

        Assert.NotEmpty(t.Problems);
    }

    [Fact]
    public void Parse_ReportsEmptyVariable_AndIgnoresIt()
    {
        var t = DescriptionTemplate.Parse("[TYPE] [] [OPT.]");

        Assert.Equal(2, t.Problems.Count);
        Assert.Equal("TYPE", Assert.Single(t.Variables).Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("TBD")]
    [InlineData("N/A")]
    public void Parse_FormatWithNoVariables_HasNoVariables(string? format)
    {
        Assert.Empty(DescriptionTemplate.Parse(format).Variables);
    }
}
