namespace DescriptionGenerator.Core;

/// <summary>
/// The in-progress description on the builder screen: which format is chosen, what the engineer has typed
/// for each variable (and which unit they picked for numbers), and the Override Text state. The UI reads everything
/// it displays from here.
/// </summary>
public sealed class DescriptionDraft
{
    private readonly Dictionary<string, string> _values = new();
    private readonly Dictionary<string, UnitOption> _units = new();
    private readonly HashSet<string> _toggledOn = new();
    private string _overrideText = string.Empty;

    /// <summary>
    /// A description is flagged once the Article_Name, a space and the Art_Name_Compl add up to more than this many characters
    /// (the combined string is what has to stay short).
    /// </summary>
    public const int FullStringWarningLength = 40;

    public DescriptionDraft(ArticleName article)
    {
        Article = article;
        AvailableFormats = article.EnabledFormats;
        Format = AvailableFormats.Count == 1 ? AvailableFormats[0] : null;

        // With no usable format there is nothing to fill in, so the engineer can only type a description.
        if (AvailableFormats.Count > 0 && AvailableFormats.All(f => !f.HasTemplate))
            IsOverride = true;
    }

    public ArticleName Article { get; }

    /// <summary>The Enabled rows for this Article_Name. More than one means the engineer must choose.</summary>
    public IReadOnlyList<DescriptionFormat> AvailableFormats { get; }

    /// <summary>The chosen format; null until the engineer picks one when there are several.</summary>
    public DescriptionFormat? Format { get; private set; }

    /// <summary>True when the engineer must pick a variant before any entry boxes can be shown.</summary>
    public bool NeedsFormatChoice => AvailableFormats.Count > 1;

    /// <summary>True when no format with variables exists, so Override Text is the only way to enter a description.</summary>
    public bool OverrideIsMandatory => AvailableFormats.All(f => !f.HasTemplate);

    public bool IsOverride { get; private set; }

    /// <summary>
    /// The custom text typed while Override Text is on. Kept if the engineer toggles it off and on again. Whatever is newly
    /// typed or pasted is turned into capitals; text that was already there (such as the units the app inserted) is left alone.
    /// </summary>
    public string OverrideText
    {
        get => _overrideText;
        set => _overrideText = TextCasing.UppercaseInserted(_overrideText, value);
    }

    private DescriptionTemplate? Template => Format?.EffectiveTemplate;

    /// <summary>The variables of the chosen format, in order, with their Required / number / unit settings. Empty until a format is chosen.</summary>
    public IReadOnlyList<VariableSpec> Variables => Format?.Variables ?? [];

    public void SelectFormat(DescriptionFormat? format)
    {
        if (format is not null && !AvailableFormats.Contains(format))
            throw new ArgumentException("That format does not belong to this Article_Name.", nameof(format));
        Format = format;
    }

    /// <summary>Values are remembered by variable name, so switching variants keeps what was typed for shared variables.</summary>
    public void SetValue(string variableName, string? value)
        => _values[DescriptionTemplate.KeyOf(variableName)] = value ?? string.Empty;

    public string GetValue(string variableName)
        => _values.TryGetValue(DescriptionTemplate.KeyOf(variableName), out var value) ? value : string.Empty;

    /// <summary>Switches a Toggle variable on or off (kept when switching variants, like typed values).</summary>
    public void SetToggle(string variableName, bool on)
    {
        var key = DescriptionTemplate.KeyOf(variableName);
        if (on)
            _toggledOn.Add(key);
        else
            _toggledOn.Remove(key);
    }

    public bool GetToggle(string variableName) => _toggledOn.Contains(DescriptionTemplate.KeyOf(variableName));

    /// <summary>Remembers the unit chosen for a number variable (like typed values, kept when switching variants).</summary>
    public void SetUnit(string variableName, UnitOption unit)
        => _units[DescriptionTemplate.KeyOf(variableName)] = unit;

    /// <summary>The unit currently chosen for a number variable: the engineer's pick, else the first one on offer.</summary>
    public UnitOption? GetUnit(VariableSpec variable)
    {
        if (!variable.HasUnits)
            return null;
        return _units.TryGetValue(DescriptionTemplate.KeyOf(variable.Name), out var chosen) && variable.Units.Contains(chosen)
            ? chosen
            : variable.Units[0];
    }

    /// <summary>
    /// What one variable contributes to the description right now. What the engineer types is turned into capitals; text the
    /// workbook supplies is written exactly as it is there (a number's unit, a toggle's Text_If_Yes, a drop-down entry, the
    /// Text_After label). A text variable contributes what was typed. A number variable contributes the number joined to its
    /// unit ("1.500 in") when it has a Units list, or just the number when it does not - or, if what was typed is not a plain
    /// number, the typed text flagged as invalid. A toggle contributes its Text_If_Yes when it is on, and nothing when it is
    /// off. A drop-down contributes the text of the chosen entry (which may differ from the name it is shown under: the
    /// entry <c>Inches =&gt; (in)</c> is picked as "Inches" and writes "(in)"). When the variable
    /// has a Text_After, that follows the value ("1.500 in OD") - but only while there is a value.
    /// </summary>
    public VariableInput GetInput(VariableSpec variable)
    {
        if (variable.IsToggle)
            return new VariableInput(GetToggle(variable.Name) ? DescriptionTemplate.Clean(variable.YesText) : string.Empty, IsOptional: true);

        var raw = DescriptionTemplate.Clean(GetValue(variable.Name));
        if (raw.Length == 0)
            return new VariableInput(string.Empty, variable.IsOptional);

        if (variable.IsDropdown)
        {
            // What is kept for a drop-down is the entry's shown name; what goes into the description is the text it writes.
            var choice = variable.Choices.FirstOrDefault(c => string.Equals(c.Display, raw, StringComparison.OrdinalIgnoreCase));
            return choice is null
                ? new VariableInput(raw, variable.IsOptional, IsInvalid: true)
                : new VariableInput(WithTextAfter(variable, choice.Text), variable.IsOptional);
        }

        var typed = TextCasing.ToUpper(raw);
        if (!variable.IsNumeric)
            return new VariableInput(WithTextAfter(variable, typed), variable.IsOptional);

        if (!VariableSpec.IsValidNumber(typed))
            return new VariableInput(typed, variable.IsOptional, IsInvalid: true);

        var unit = GetUnit(variable);
        return new VariableInput(WithTextAfter(variable, unit is null ? typed : unit.Attach(typed)), variable.IsOptional);
    }

    private static string WithTextAfter(VariableSpec variable, string value)
    {
        var after = DescriptionTemplate.Clean(variable.TextAfter);
        return after.Length == 0 ? value : $"{value} {after}";
    }

    /// <summary>A short message to show under a variable whose entry cannot be used (not a plain number, not on the list); null when it is fine.</summary>
    public string? GetProblem(VariableSpec variable)
    {
        if (!GetInput(variable).IsInvalid)
            return null;
        return variable.IsDropdown
            ? "Pick one of the entries from the list."
            : "Enter the number only (for example 1.500)" + (variable.HasUnits ? " - pick the unit from the list." : ".");
    }

    private VariableInput InputFor(string variableName)
    {
        var key = DescriptionTemplate.KeyOf(variableName);
        var spec = Variables.FirstOrDefault(v => DescriptionTemplate.KeyOf(v.Name) == key);
        return spec is null ? new VariableInput(GetValue(variableName), IsOptional: false) : GetInput(spec);
    }

    /// <summary>
    /// Turns Override Text on or off. Turning it on starts the custom text from whatever has been built so far
    /// (unfilled required variables left out) - but only if the engineer has not already typed custom text.
    /// </summary>
    public void SetOverride(bool on)
    {
        if (on == IsOverride)
            return;
        if (!on && OverrideIsMandatory)
            return;

        IsOverride = on;
        if (on && OverrideText.Length == 0)
            // Drop the [NAME] placeholders, then tidy the gaps they leave behind.
            _overrideText = DescriptionTemplate.Clean(DescriptionTemplate.Flatten(Render().Where(s => s.Kind is SpanKind.Text or SpanKind.Value)));
    }

    /// <summary>The preview: variable values substituted in, unfilled required variables shown as [NAME], entries that need fixing flagged.</summary>
    public IReadOnlyList<DescriptionSpan> Render()
        // Fixed text from the format is written as it stands there, like every other piece of text the workbook supplies;
        // what the engineer types is already in capitals (see GetInput).
        => Template?.RenderEntries(InputFor) ?? [];

    /// <summary>The text the preview box should show right now, in either mode.</summary>
    public string PreviewText => IsOverride ? DescriptionTemplate.Clean(OverrideText) : DescriptionTemplate.Flatten(Render());

    /// <summary>True when Save and Copy should be enabled.</summary>
    public bool CanSave
    {
        get
        {
            if (IsOverride)
                return DescriptionTemplate.Clean(OverrideText).Length > 0;
            return Template is not null && Template.AreEntriesComplete(InputFor) && DescriptionTemplate.Flatten(Render()).Length > 0;
        }
    }

    /// <summary>True when the engineer has typed anything (used to confirm before discarding work).</summary>
    public bool HasInput
        => _values.Values.Any(v => DescriptionTemplate.Clean(v).Length > 0) || _toggledOn.Count > 0 || DescriptionTemplate.Clean(OverrideText).Length > 0;

    /// <summary>The finished Art_Name_Compl text, ready to copy and save.</summary>
    public string FinalText
    {
        get
        {
            if (!CanSave)
                throw new InvalidOperationException("The description is not complete yet.");
            return PreviewText;
        }
    }

    /// <summary>
    /// The Art_Name_Compl as far as it is built, for counting: placeholders for variables not yet filled in and entries that
    /// still need fixing are left out, so the count only reflects text that will really be in the description.
    /// </summary>
    private string BuiltText
        => IsOverride
            ? DescriptionTemplate.Clean(OverrideText)
            : DescriptionTemplate.Clean(DescriptionTemplate.Flatten(Render().Where(s => s.Kind is not (SpanKind.Missing or SpanKind.Invalid))));

    /// <summary>
    /// The number of characters in Article_Name + " " + Art_Name_Compl (just the Article_Name until the description has any text).
    /// </summary>
    public int FullStringLength
    {
        get
        {
            var built = BuiltText;
            return built.Length == 0 ? Article.Name.Length : Article.Name.Length + 1 + built.Length;
        }
    }

    /// <summary>True when <see cref="FullStringLength"/> is more than <see cref="FullStringWarningLength"/>.</summary>
    public bool FullStringIsTooLong => FullStringLength > FullStringWarningLength;

    /// <summary>The variant label to record in history (blank when the Article_Name has one format, or when overriding).</summary>
    public string VariantLabel => IsOverride ? string.Empty : Format?.VariantLabel ?? string.Empty;
}
