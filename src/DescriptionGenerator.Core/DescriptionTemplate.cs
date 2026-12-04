using System.Text.RegularExpressions;

namespace DescriptionGenerator.Core;

/// <summary>How a piece of a rendered description should be treated by the UI.</summary>
public enum SpanKind
{
    /// <summary>Fixed text from the format (e.g. the word "TO").</summary>
    Text,
    /// <summary>A value the engineer typed.</summary>
    Value,
    /// <summary>A required variable that has not been filled in yet, shown as its [NAME].</summary>
    Missing,
    /// <summary>A value the engineer typed that is not acceptable (for example text in a number-only variable).</summary>
    Invalid,
}

/// <summary>What the template needs to know about one variable to render it right now.</summary>
/// <param name="Text">The finished text for the variable (a number already joined to its unit, for example), or blank.</param>
/// <param name="IsOptional">Whether a blank value is allowed (and the variable simply dropped).</param>
/// <param name="IsInvalid">True when <paramref name="Text"/> is something the engineer typed that must be corrected.</param>
public readonly record struct VariableInput(string? Text, bool IsOptional, bool IsInvalid = false);

public readonly record struct DescriptionSpan(string Text, SpanKind Kind);

public sealed record TemplateVariable(string Name, bool IsOptional);

/// <summary>
/// One Art_Name_Compl format such as <c>[TYPE] [INTERFACE A] TO [INTERFACE B] [OPT. MISC]</c>.
/// <list type="bullet">
/// <item><c>[NAME]</c> is a required variable; <c>[OPT. NAME]</c> is optional.</item>
/// <item>Anything outside brackets is fixed text and is always included.</item>
/// <item>Blank optional variables are dropped; blank required ones render as their <c>[NAME]</c>.</item>
/// <item>Runs of whitespace collapse to a single space and the ends are trimmed.</item>
/// </list>
/// </summary>
public sealed class DescriptionTemplate
{
    private abstract record Part;
    private sealed record TextPart(string Text) : Part;
    private sealed record VariablePart(string Name, bool IsOptional) : Part;

    private static readonly Regex TokenPattern = new(@"\[([^\[\]]*)\]", RegexOptions.Compiled);
    private static readonly Regex OptionalPrefix = new(@"^(?:OPT\.\s*|OPTIONAL\s+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    private readonly List<Part> _parts;

    public string Source { get; }

    /// <summary>Distinct variables in the order they first appear. A variable is optional only if every occurrence is.</summary>
    public IReadOnlyList<TemplateVariable> Variables { get; }

    /// <summary>Problems found while parsing (unbalanced brackets, empty [] tokens). The template is still usable.</summary>
    public IReadOnlyList<string> Problems { get; }

    private DescriptionTemplate(string source, List<Part> parts, List<string> problems)
    {
        Source = source;
        _parts = parts;
        Problems = problems;

        var variables = new List<TemplateVariable>();
        foreach (var part in parts.OfType<VariablePart>())
        {
            var index = variables.FindIndex(v => KeyOf(v.Name) == KeyOf(part.Name));
            if (index < 0)
                variables.Add(new TemplateVariable(part.Name, part.IsOptional));
            else if (!part.IsOptional && variables[index].IsOptional)
                variables[index] = variables[index] with { IsOptional = false };
        }
        Variables = variables;
    }

    /// <summary>Case- and spacing-insensitive identity for a variable name.</summary>
    public static string KeyOf(string name) => Whitespace.Replace(name, " ").Trim().ToUpperInvariant();

    /// <summary>Collapses all whitespace (including line breaks) to single spaces and trims.</summary>
    public static string Clean(string? text) => text is null ? string.Empty : Whitespace.Replace(text, " ").Trim();

    public static DescriptionTemplate Parse(string? format)
    {
        var source = format ?? string.Empty;
        var parts = new List<Part>();
        var problems = new List<string>();

        var cursor = 0;
        foreach (Match match in TokenPattern.Matches(source))
        {
            AddText(source[cursor..match.Index]);
            cursor = match.Index + match.Length;

            var name = Clean(match.Groups[1].Value);
            var isOptional = OptionalPrefix.IsMatch(name);
            name = Clean(OptionalPrefix.Replace(name, string.Empty));
            if (name.Length == 0)
            {
                problems.Add($"The format \"{Clean(source)}\" contains an empty variable \"{match.Value}\".");
                continue;
            }
            parts.Add(new VariablePart(name, isOptional));
        }
        AddText(source[cursor..]);

        return new DescriptionTemplate(source, parts, problems);

        void AddText(string text)
        {
            if (text.Length == 0)
                return;
            if (text.Contains('[') || text.Contains(']'))
            {
                var message = $"The format \"{Clean(source)}\" has a bracket without a matching partner.";
                if (!problems.Contains(message))
                    problems.Add(message);
            }
            parts.Add(new TextPart(text));
        }
    }

    /// <summary>
    /// Builds the description from the current values, treating each variable as optional or required exactly as
    /// the format's own notation says. <paramref name="getValue"/> may return null/blank for "not filled in".
    /// </summary>
    public IReadOnlyList<DescriptionSpan> Render(Func<string, string?> getValue)
        => RenderEntries(name => new VariableInput(getValue(name), NotationIsOptional(name)));

    /// <summary>True when every variable the format's own notation calls required has a non-blank value.</summary>
    public bool IsComplete(Func<string, string?> getValue)
        => AreEntriesComplete(name => new VariableInput(getValue(name), NotationIsOptional(name)));

    /// <summary>
    /// Builds the description when the caller decides for itself what each variable currently contributes - used by
    /// the app, where the Variables sheet (not just the format's notation) says what is required and how numbers are written.
    /// </summary>
    public IReadOnlyList<DescriptionSpan> RenderEntries(Func<string, VariableInput> getInput)
    {
        var raw = new List<DescriptionSpan>();
        foreach (var part in _parts)
        {
            switch (part)
            {
                case TextPart text:
                    raw.Add(new DescriptionSpan(text.Text, SpanKind.Text));
                    break;
                case VariablePart variable:
                    var input = getInput(variable.Name);
                    var value = Clean(input.Text);
                    if (value.Length > 0)
                        raw.Add(new DescriptionSpan(value, input.IsInvalid ? SpanKind.Invalid : SpanKind.Value));
                    else if (!input.IsOptional)
                        raw.Add(new DescriptionSpan($"[{variable.Name}]", SpanKind.Missing));
                    break;
            }
        }
        return NormalizeSpacing(raw);
    }

    /// <summary>True when no entry is invalid and every non-optional variable has a value.</summary>
    public bool AreEntriesComplete(Func<string, VariableInput> getInput)
    {
        foreach (var variable in Variables)
        {
            var input = getInput(variable.Name);
            if (input.IsInvalid || (!input.IsOptional && Clean(input.Text).Length == 0))
                return false;
        }
        return true;
    }

    private bool NotationIsOptional(string name)
        => Variables.FirstOrDefault(v => KeyOf(v.Name) == KeyOf(name))?.IsOptional ?? false;

    /// <summary>
    /// The format as text, with each variable written as <c>[NAME]</c> (required) or <c>[OPT. NAME]</c> (optional)
    /// according to <paramref name="isOptional"/> - so what is displayed always matches how the variable really behaves.
    /// </summary>
    public string ToNotation(Func<string, bool> isOptional)
    {
        var text = new System.Text.StringBuilder();
        foreach (var part in _parts)
        {
            switch (part)
            {
                case TextPart literal:
                    text.Append(literal.Text);
                    break;
                case VariablePart variable:
                    text.Append(isOptional(variable.Name) ? $"[OPT. {variable.Name}]" : $"[{variable.Name}]");
                    break;
            }
        }
        return Clean(text.ToString());
    }

    /// <summary>
    /// A copy of this template with extra optional variables added at the end, in the order given. Used for variables
    /// listed on the Variables sheet that no format places: they still appear, at the end, until the maintainer places them.
    /// Names already in the template are skipped.
    /// </summary>
    public DescriptionTemplate WithVariablesAppended(IEnumerable<string> names)
    {
        var parts = new List<Part>(_parts);
        var known = Variables.Select(v => KeyOf(v.Name)).ToHashSet();
        var appended = new System.Text.StringBuilder();
        foreach (var raw in names)
        {
            var name = Clean(raw);
            if (name.Length == 0 || !known.Add(KeyOf(name)))
                continue;
            parts.Add(new TextPart(" "));
            parts.Add(new VariablePart(name, IsOptional: true));
            appended.Append($" [OPT. {name}]");
        }
        return new DescriptionTemplate(Source + appended, parts, [.. Problems]);
    }

    public static string Flatten(IEnumerable<DescriptionSpan> spans) => string.Concat(spans.Select(s => s.Text));

    /// <summary>Collapses whitespace across span boundaries so a dropped optional variable leaves no double space.</summary>
    private static List<DescriptionSpan> NormalizeSpacing(List<DescriptionSpan> raw)
    {
        var result = new List<DescriptionSpan>();
        var previousEndsWithSpace = true; // nothing yet, so a leading space is trimmed

        foreach (var span in raw)
        {
            var text = Whitespace.Replace(span.Text, " ");
            if (previousEndsWithSpace)
                text = text.TrimStart();
            if (text.Length == 0)
                continue;

            result.Add(span with { Text = text });
            previousEndsWithSpace = text.EndsWith(' ');
        }

        // Trim trailing space from the end of the whole description.
        while (result.Count > 0)
        {
            var last = result[^1];
            var trimmed = last.Text.TrimEnd();
            if (trimmed.Length == 0)
                result.RemoveAt(result.Count - 1);
            else
            {
                result[^1] = last with { Text = trimmed };
                break;
            }
        }
        return result;
    }
}
