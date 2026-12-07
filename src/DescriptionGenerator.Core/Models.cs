namespace DescriptionGenerator.Core;

/// <summary>
/// One row of the Articles sheet: a single Art_Name_Compl format for an Article_Name. Most Article_Names
/// have exactly one; an Article_Name whose format depends on a choice has one per "variant".
/// </summary>
public sealed class DescriptionFormat
{
    public DescriptionFormat(string variantLabel, string formatText, bool isEnabled, IEnumerable<string> examples, string comments, int sourceRow)
    {
        VariantLabel = DescriptionTemplate.Clean(variantLabel);
        FormatText = DescriptionTemplate.Clean(formatText);
        IsEnabled = isEnabled;
        Examples = examples.Select(DescriptionTemplate.Clean).Where(e => e.Length > 0).ToList();
        Comments = DescriptionTemplate.Clean(comments);
        SourceRow = sourceRow;

        // TBD, N/A, blank or anything without a [variable] is "no format defined yet".
        var parsed = DescriptionTemplate.Parse(formatText);
        Template = parsed.Variables.Count > 0 ? parsed : null;

        // Until the Variables sheet has been applied (see ArticleName), a variable behaves as the format's notation says.
        Resolve(Template, Template?.Variables.Select(v => new VariableSpec(v.Name, v.IsOptional)).ToList() ?? [], []);
    }

    /// <summary>Blank for an Article_Name with a single format.</summary>
    public string VariantLabel { get; }
    public string FormatText { get; }
    public bool IsEnabled { get; }
    public IReadOnlyList<string> Examples { get; }
    public string Comments { get; }

    /// <summary>1-based row number on the Articles sheet, for messages.</summary>
    public int SourceRow { get; }

    /// <summary>The format exactly as written on the Articles sheet. Null when none is usable; the engineer must then use Override Text.</summary>
    public DescriptionTemplate? Template { get; }

    public bool HasTemplate => Template is not null;

    /// <summary>
    /// The template the app actually builds from: <see cref="Template"/> plus, at the end, any variables the Variables
    /// sheet lists that no format places. Null when there is no usable format.
    /// </summary>
    public DescriptionTemplate? EffectiveTemplate { get; private set; }

    /// <summary>The variables of this format in order, with the Required / number / unit settings from the Variables sheet applied.</summary>
    public IReadOnlyList<VariableSpec> Variables { get; private set; } = [];

    /// <summary>Variables added to the end because the Variables sheet lists them but no format places them.</summary>
    public IReadOnlyList<string> AppendedVariables { get; private set; } = [];

    /// <summary>The format as shown to people: each variable as [NAME] or [OPT. NAME] according to what it really is.</summary>
    public string DisplayFormat { get; private set; } = string.Empty;

    internal void Resolve(DescriptionTemplate? effective, IReadOnlyList<VariableSpec> variables, IReadOnlyList<string> appended)
    {
        EffectiveTemplate = effective;
        Variables = variables;
        AppendedVariables = appended;
        DisplayFormat = effective is null
            ? FormatText
            : effective.ToNotation(name => variables.First(v => DescriptionTemplate.KeyOf(v.Name) == DescriptionTemplate.KeyOf(name)).IsOptional);
    }

    public override string ToString() => VariantLabel.Length > 0 ? VariantLabel : "Standard";
}

public sealed class ArticleName
{
    private readonly List<VariableDefinition> _definitions;

    /// <summary>For callers that only have help text for each variable (name -> description).</summary>
    public ArticleName(string name, IReadOnlyList<DescriptionFormat> formats, Dictionary<string, string> variableDescriptions)
        : this(name, formats, variableDescriptions.Select(pair => new VariableDefinition(pair.Key, pair.Value)))
    {
    }

    public ArticleName(string name, IReadOnlyList<DescriptionFormat> formats, IEnumerable<VariableDefinition> variables)
    {
        Name = name;
        Formats = formats;
        _definitions = variables
            .Select(v => v with { Name = DescriptionTemplate.Clean(v.Name), Variant = DescriptionTemplate.Clean(v.Variant) })
            .Where(v => v.Name.Length > 0)
            .ToList();
        ResolveFormats();
    }

    public string Name { get; }

    /// <summary>Every row for this Article_Name, enabled or not, in file order.</summary>
    public IReadOnlyList<DescriptionFormat> Formats { get; }

    public IReadOnlyList<DescriptionFormat> EnabledFormats => Formats.Where(f => f.IsEnabled).ToList();

    /// <summary>An Article_Name is selectable when at least one of its rows is Enabled.</summary>
    public bool IsEnabled => Formats.Any(f => f.IsEnabled);

    public string Comments => string.Join(" | ", Formats.Select(f => f.Comments).Where(c => c.Length > 0).Distinct());

    /// <summary>Every row of the Variables sheet that belongs to this Article_Name, in sheet order.</summary>
    public IReadOnlyList<VariableDefinition> Definitions => _definitions;

    /// <summary>Help text for a variable (the general row, else any variant's), or null if the Variables sheet has none.</summary>
    public string? GetVariableDescription(string variableName)
    {
        var key = DescriptionTemplate.KeyOf(variableName);
        return _definitions
            .Where(d => DescriptionTemplate.KeyOf(d.Name) == key && !string.IsNullOrWhiteSpace(d.Description))
            .OrderBy(d => d.Variant.Length > 0)
            .Select(d => DescriptionTemplate.Clean(d.Description))
            .FirstOrDefault();
    }

    /// <summary>
    /// Works out, for every format, which variables it has and how each behaves. The format places the variables; the
    /// Variables sheet describes them. A row for the format's own variant overrides the general row field by field, so a
    /// shared variable can be required in one variant and optional in another. A variable that is listed on the sheet but
    /// placed by no format is not dropped - it is added to the end, so it is never silently lost.
    /// </summary>
    private void ResolveFormats()
    {
        string Key(string text) => DescriptionTemplate.KeyOf(text);

        var placedAnywhere = Formats
            .Where(f => f.Template is not null)
            .SelectMany(f => f.Template!.Variables)
            .Select(v => Key(v.Name))
            .ToHashSet();

        foreach (var format in Formats)
        {
            if (format.Template is null)
                continue;

            var variantKey = Key(format.VariantLabel);
            var extras = _definitions
                .Where(d => !placedAnywhere.Contains(Key(d.Name)) && (d.Variant.Length == 0 || Key(d.Variant) == variantKey))
                .GroupBy(d => Key(d.Name))
                .Select(g => g.First().Name)
                .ToList();

            var template = extras.Count > 0 ? format.Template.WithVariablesAppended(extras) : format.Template;
            var specs = template.Variables.Select(v => BuildSpec(v, variantKey)).ToList();
            format.Resolve(template, specs, extras);
        }
    }

    private VariableSpec BuildSpec(TemplateVariable placed, string variantKey)
    {
        var key = DescriptionTemplate.KeyOf(placed.Name);
        var general = _definitions.FirstOrDefault(d => DescriptionTemplate.KeyOf(d.Name) == key && d.Variant.Length == 0);
        var specific = variantKey.Length == 0
            ? null
            : _definitions.FirstOrDefault(d => DescriptionTemplate.KeyOf(d.Name) == key && DescriptionTemplate.KeyOf(d.Variant) == variantKey);

        var description = NonBlank(specific?.Description) ?? NonBlank(general?.Description);
        var required = specific?.Required ?? general?.Required;
        var kind = specific?.Kind ?? general?.Kind ?? VariableKind.Text;
        var units = specific?.Units is { Count: > 0 } own ? own : general?.Units ?? [];
        var yesText = NonBlank(specific?.YesText) ?? NonBlank(general?.YesText);
        var choices = specific?.Choices is { Count: > 0 } ownChoices ? ownChoices : general?.Choices ?? [];
        var textAfter = NonBlank(specific?.TextAfter) ?? NonBlank(general?.TextAfter);

        // A Dropdown whose list is missing or empty cannot offer anything to pick, so it is shown as a text box instead
        // (the Data check says why) rather than leaving a required variable that nobody can ever fill in.
        if (kind == VariableKind.Dropdown && choices.Count == 0)
            kind = VariableKind.Text;

        return new VariableSpec(
            placed.Name,
            // The Required column decides when it has a value; otherwise the format's [OPT. ...] notation does.
            // A Toggle is never "required": No is a valid answer and simply adds nothing.
            isOptional: kind == VariableKind.Toggle || (required is { } mustFill ? !mustFill : placed.IsOptional),
            description,
            kind,
            kind == VariableKind.Number ? units : [],
            kind == VariableKind.Toggle ? yesText : null,
            kind == VariableKind.Dropdown ? choices : [],
            kind == VariableKind.Toggle ? null : textAfter);
    }

    private static string? NonBlank(string? text)
    {
        var clean = DescriptionTemplate.Clean(text);
        return clean.Length == 0 ? null : clean;
    }

    public override string ToString() => Name;
}

/// <summary>One unit an engineer can choose for a number, e.g. "Inch (in)": shown as <see cref="Display"/>, written as <see cref="Symbol"/>.</summary>
public sealed record UnitOption(string Display, string Symbol)
{
    public override string ToString() => Display;

    /// <summary>Joins a number and this unit: "1.500" + in -> "1.500 in". Symbols such as ° or % sit directly against the number.</summary>
    public string Attach(string number)
        => Symbol.Length > 0 && !char.IsLetterOrDigit(Symbol[0]) ? number + Symbol : $"{number} {Symbol}";

    /// <summary>
    /// Reads a Units cell such as <c>Inch (in); Millimeter (mm)</c>. Entries are separated by semicolons, commas outside
    /// brackets, "|" or line breaks. The text in the last (...) is what is written into the description; an entry
    /// without brackets is used as it stands.
    /// </summary>
    public static IReadOnlyList<UnitOption> ParseList(string? text, out List<string> problems)
    {
        problems = [];
        var units = new List<UnitOption>();
        foreach (var entry in SplitEntries(text ?? string.Empty))
        {
            var display = DescriptionTemplate.Clean(entry);
            if (display.Length == 0)
                continue;

            var symbol = display;
            var open = display.LastIndexOf('(');
            if (open >= 0 && display.EndsWith(')'))
                symbol = DescriptionTemplate.Clean(display[(open + 1)..^1]);

            if (symbol.Length == 0)
            {
                problems.Add($"the unit \"{display}\" has nothing inside its brackets, so it was skipped");
                continue;
            }
            if (units.Any(u => string.Equals(u.Symbol, symbol, StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add($"the unit \"{symbol}\" is listed more than once; the repeat was skipped");
                continue;
            }
            units.Add(new UnitOption(display, symbol));
        }
        return units;
    }

    private static IEnumerable<string> SplitEntries(string text)
    {
        var depth = 0;
        var current = new System.Text.StringBuilder();
        foreach (var c in text)
        {
            if (c == '(') depth++;
            else if (c == ')') depth = Math.Max(0, depth - 1);

            if (c is ';' or '|' or '\r' or '\n' || (c == ',' && depth == 0))
            {
                yield return current.ToString();
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        yield return current.ToString();
    }
}

/// <summary>
/// One entry of a list on the Lists sheet: <see cref="Display"/> is what the engineer sees in the drop-down and
/// <see cref="Text"/> is what is written into the description when it is picked. Usually they are the same; an entry written
/// <c>Inches =&gt; (in)</c> shows "Inches" and writes "(in)".
/// </summary>
public sealed record ListChoice(string Display, string Text)
{
    private static readonly System.Text.RegularExpressions.Regex Arrow = new(@"\s*(?:=+>|-+>|\u2192|\u21D2|\u27F6)\s*", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A choice that shows and writes the same text.</summary>
    public static ListChoice Plain(string text) => new(text, text);

    public override string ToString() => Display;

    /// <summary>
    /// Reads one cell of a list. <c>Display =&gt; text</c> (an arrow written <c>=&gt;</c>, <c>-&gt;</c> or →) gives an entry that shows
    /// <c>Display</c> and writes <c>text</c>; a cell without an arrow shows and writes the cell as it stands. Null for a blank
    /// cell or one with nothing before the arrow. <paramref name="problem"/> says what was wrong, or is null.
    /// </summary>
    public static ListChoice? Parse(string? cell, out string? problem)
    {
        problem = null;
        var clean = DescriptionTemplate.Clean(cell);
        if (clean.Length == 0)
            return null;

        var arrow = Arrow.Match(clean);
        if (!arrow.Success)
            return Plain(clean);

        var display = DescriptionTemplate.Clean(clean[..arrow.Index]);
        var text = DescriptionTemplate.Clean(clean[(arrow.Index + arrow.Length)..]);
        if (display.Length == 0)
        {
            problem = $"\"{clean}\" has nothing before the arrow, so it was skipped";
            return null;
        }
        if (text.Length == 0)
        {
            problem = $"\"{clean}\" has nothing after the arrow, so \"{display}\" is written as it stands";
            return Plain(display);
        }
        return new ListChoice(display, text);
    }
}

/// <summary>What kind of entry a variable takes. Set per variable with the Type column of the Variables sheet.</summary>
public enum VariableKind
{
    /// <summary>Free text (the default).</summary>
    Text,
    /// <summary>A number the engineer types, usually with a unit chosen from a dropdown ("With Units").</summary>
    Number,
    /// <summary>A yes/no switch: Yes adds a fixed piece of text (such as "CUS") at the variable's place; No adds nothing.</summary>
    Toggle,
    /// <summary>A drop-down of ready-made entries, taken from one of the lists on the Lists sheet.</summary>
    Dropdown,
}

/// <summary>
/// How one variable of one format behaves, after the Variables sheet has been applied: its kind (text, number,
/// toggle or drop-down), whether it must be filled in, the units, Yes-text, choices or trailing text that go with it, and the help
/// text shown under its entry box.
/// </summary>
public sealed class VariableSpec
{
    private static readonly System.Text.RegularExpressions.Regex NumberPattern = new(@"^-?(\d+(\.\d+)?|\.\d+)$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public VariableSpec(
        string name,
        bool isOptional,
        string? description = null,
        VariableKind kind = VariableKind.Text,
        IReadOnlyList<UnitOption>? units = null,
        string? yesText = null,
        IReadOnlyList<ListChoice>? choices = null,
        string? textAfter = null)
    {
        Name = name;
        IsOptional = isOptional;
        Description = description;
        Kind = kind;
        Units = units ?? [];
        YesText = yesText ?? string.Empty;
        Choices = choices ?? [];
        TextAfter = textAfter ?? string.Empty;
    }

    public string Name { get; }
    public bool IsOptional { get; }
    public string? Description { get; }
    public VariableKind Kind { get; }

    /// <summary>True when the engineer must enter a number (a decimal value) rather than free text.</summary>
    public bool IsNumeric => Kind == VariableKind.Number;

    /// <summary>True for a yes/no switch.</summary>
    public bool IsToggle => Kind == VariableKind.Toggle;

    /// <summary>The units offered next to a number; empty for a number with no unit, or for any other kind.</summary>
    public IReadOnlyList<UnitOption> Units { get; }

    public bool HasUnits => Units.Count > 0;

    /// <summary>For a toggle: the text added to the description when it is switched to Yes (for example "CUS").</summary>
    public string YesText { get; }

    /// <summary>True for a drop-down of ready-made entries.</summary>
    public bool IsDropdown => Kind == VariableKind.Dropdown;

    /// <summary>For a drop-down: the entries the engineer can pick from, in list order.</summary>
    public IReadOnlyList<ListChoice> Choices { get; }

    /// <summary>
    /// Text the app writes straight after this variable's value whenever the variable has one (for example "OD" after a measurement,
    /// giving ".250 in OD"). Nothing is written while the variable is blank. Empty when not set.
    /// </summary>
    public string TextAfter { get; }

    /// <summary>A plain decimal: digits with an optional leading minus and an optional decimal part (<c>1.500</c>, <c>.175</c>, <c>-20</c>; not <c>1.</c>, <c>1,5</c> or <c>1.5 in</c>).</summary>
    public static bool IsValidNumber(string text) => NumberPattern.IsMatch(text);

    public override string ToString() => Name;
}

/// <summary>One row of the Variables sheet, as read. Blank cells are null so a variant's row can inherit from the general row.</summary>
/// <param name="Name">The variable's name as used inside the brackets of a format, without any OPT. prefix.</param>
/// <param name="Description">Help text for the entry box.</param>
/// <param name="Required">True = must be filled in, false = optional, null = follow the format's [OPT. ...] notation.</param>
/// <param name="Kind">The Type column: Text, Number, Toggle or Dropdown. Null = not set (inherit, else Text).</param>
/// <param name="Units">The units offered with a number, in order. Ignored unless the kind is Number.</param>
/// <param name="Variant">Blank = applies to every variant; otherwise only the Articles row with this Variant label.</param>
/// <param name="SourceRow">1-based row number on the Variables sheet, for messages.</param>
/// <param name="YesText">For a Toggle: the text added to the description when it is Yes (the Text_If_Yes column).</param>
/// <param name="ListName">For a Dropdown: the name of the list on the Lists sheet (the List column), as written.</param>
/// <param name="Choices">For a Dropdown: the entries of that list, already looked up (empty when the list is missing or empty).</param>
/// <param name="TextAfter">Text written right after the variable's value when it has one (the Text_After column).</param>
public sealed record VariableDefinition(
    string Name,
    string? Description = null,
    bool? Required = null,
    VariableKind? Kind = null,
    IReadOnlyList<UnitOption>? Units = null,
    string Variant = "",
    int SourceRow = 0,
    string? YesText = null,
    string? ListName = null,
    IReadOnlyList<ListChoice>? Choices = null,
    string? TextAfter = null);

/// <summary>Everything read from the data workbook, plus anything suspicious found while reading it.</summary>
public sealed class ArticleCatalog
{
    public static ArticleCatalog Empty { get; } = new(string.Empty, [], [], default, 0);

    public ArticleCatalog(string sourcePath, IReadOnlyList<ArticleName> articles, IReadOnlyList<string> issues, DateTime fileLastWriteUtc, long fileLength)
    {
        SourcePath = sourcePath;
        Articles = articles;
        Issues = issues;
        FileLastWriteUtc = fileLastWriteUtc;
        FileLength = fileLength;
    }

    public string SourcePath { get; }

    /// <summary>All Article_Names in file order (enabled and disabled).</summary>
    public IReadOnlyList<ArticleName> Articles { get; }

    /// <summary>Human-readable "data check" findings about the workbook; empty when it is clean.</summary>
    public IReadOnlyList<string> Issues { get; }

    public DateTime FileLastWriteUtc { get; }
    public long FileLength { get; }

    /// <summary>The Article_Names an engineer can pick, alphabetical.</summary>
    public IReadOnlyList<ArticleName> EnabledArticles
        => Articles.Where(a => a.IsEnabled).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
}

public sealed record DescriptionEntry(
    int Id,
    string ArticleName,
    string Variant,
    string Description,
    string EngineerName,
    DateTime CreatedAtUtc,
    bool IsOverride);

/// <summary>Previously saved descriptions for one Article_Name, newest first, each distinct description listed once.</summary>
/// <param name="Entries">At most the requested number of entries.</param>
/// <param name="TotalDistinct">How many distinct descriptions exist in all (can exceed <c>Entries.Count</c>).</param>
public sealed record HistoryExamples(IReadOnlyList<DescriptionEntry> Entries, int TotalDistinct)
{
    public static HistoryExamples None { get; } = new([], 0);
}

/// <summary>The data workbook could not be read at all (missing, locked, corrupt, or missing required sheets/columns).</summary>
public sealed class CatalogLoadException : Exception
{
    public CatalogLoadException(string message, Exception? inner = null) : base(message, inner) { }
}
