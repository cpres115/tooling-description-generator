namespace DescriptionGenerator.Core;

/// <summary>
/// The "everything is upper case" rule for Art_Name_Compl. What a person types is written in capitals. Text the workbook
/// supplies (the fixed words of a format, a number's unit such as the "in" in <c>1.500 in</c>, a toggle's Text_If_Yes, the
/// entries of a drop-down list, the Text_After label) is written exactly as it appears there, so the maintainer decides its
/// case. These helpers capitalize what a person types and leave everything else alone.
/// </summary>
public static class TextCasing
{
    /// <summary>Upper-cases text (culture-independent). The micro sign µ is left as it is: upper-casing it would turn it into the Greek capital Mu.</summary>
    public static string ToUpper(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        if (!text.Any(char.IsLower))
            return text;

        var result = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
            result.Append(c == 'µ' ? c : char.ToUpperInvariant(c));
        return result.ToString();
    }

    /// <summary>
    /// For a text box the person is editing: upper-cases only what was newly typed or pasted, and leaves the rest as it was.
    /// This keeps the units that were put in by the app (when Override Text starts from the built description) in their
    /// own case, while anything the person types is capitals. <paramref name="before"/> is the text before the edit.
    /// </summary>
    public static string UppercaseInserted(string? before, string? after)
    {
        before ??= string.Empty;
        after ??= string.Empty;

        var prefix = 0;
        var shortest = Math.Min(before.Length, after.Length);
        while (prefix < shortest && before[prefix] == after[prefix])
            prefix++;

        var suffix = 0;
        while (suffix < shortest - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
            suffix++;

        var inserted = after.Substring(prefix, after.Length - prefix - suffix);
        return after[..prefix] + ToUpper(inserted) + after[(after.Length - suffix)..];
    }
}
