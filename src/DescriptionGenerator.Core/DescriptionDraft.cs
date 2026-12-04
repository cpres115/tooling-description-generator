namespace DescriptionGenerator.Core;

/// <summary>
/// The in-progress description on the builder screen: which format is chosen, what the engineer has typed
/// for each variable, and the Master Override state. The UI reads everything it displays from here.
/// </summary>
public sealed class DescriptionDraft
{
    private readonly Dictionary<string, string> _values = new();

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

    /// <summary>True when no format with variables exists, so Master Override is the only way to enter a description.</summary>
    public bool OverrideIsMandatory => AvailableFormats.All(f => !f.HasTemplate);

    public bool IsOverride { get; private set; }

    /// <summary>The custom text typed while Master Override is on. Kept if the engineer toggles it off and on again.</summary>
    public string OverrideText { get; set; } = string.Empty;

    private DescriptionTemplate? Template => Format?.Template;

    /// <summary>The variables of the chosen format, in order. Empty until a format is chosen.</summary>
    public IReadOnlyList<TemplateVariable> Variables => Template?.Variables ?? [];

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

    /// <summary>
    /// Turns Master Override on or off. Turning it on starts the custom text from whatever has been built so far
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
            OverrideText = DescriptionTemplate.Clean(DescriptionTemplate.Flatten(Render().Where(s => s.Kind != SpanKind.Missing)));
    }

    /// <summary>The preview: variable values substituted in, unfilled required variables shown as [NAME].</summary>
    public IReadOnlyList<DescriptionSpan> Render()
        => Template?.Render(GetValue) ?? [];

    /// <summary>The text the preview box should show right now, in either mode.</summary>
    public string PreviewText => IsOverride ? DescriptionTemplate.Clean(OverrideText) : DescriptionTemplate.Flatten(Render());

    /// <summary>True when Save and Copy should be enabled.</summary>
    public bool CanSave
    {
        get
        {
            if (IsOverride)
                return DescriptionTemplate.Clean(OverrideText).Length > 0;
            return Template is not null && Template.IsComplete(GetValue) && DescriptionTemplate.Flatten(Render()).Length > 0;
        }
    }

    /// <summary>True when the engineer has typed anything (used to confirm before discarding work).</summary>
    public bool HasInput
        => _values.Values.Any(v => DescriptionTemplate.Clean(v).Length > 0) || DescriptionTemplate.Clean(OverrideText).Length > 0;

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

    /// <summary>The variant label to record in history (blank when the Article_Name has one format, or when overriding).</summary>
    public string VariantLabel => IsOverride ? string.Empty : Format?.VariantLabel ?? string.Empty;
}
