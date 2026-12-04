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
    }

    /// <summary>Blank for an Article_Name with a single format.</summary>
    public string VariantLabel { get; }
    public string FormatText { get; }
    public bool IsEnabled { get; }
    public IReadOnlyList<string> Examples { get; }
    public string Comments { get; }

    /// <summary>1-based row number on the Articles sheet, for messages.</summary>
    public int SourceRow { get; }

    /// <summary>Null when no usable format is defined; the engineer must then use Master Override.</summary>
    public DescriptionTemplate? Template { get; }

    public bool HasTemplate => Template is not null;

    public override string ToString() => VariantLabel.Length > 0 ? VariantLabel : "Standard";
}

public sealed class ArticleName
{
    private readonly Dictionary<string, string> _variableDescriptions;

    public ArticleName(string name, IReadOnlyList<DescriptionFormat> formats, Dictionary<string, string> variableDescriptions)
    {
        Name = name;
        Formats = formats;
        _variableDescriptions = variableDescriptions;
    }

    public string Name { get; }

    /// <summary>Every row for this Article_Name, enabled or not, in file order.</summary>
    public IReadOnlyList<DescriptionFormat> Formats { get; }

    public IReadOnlyList<DescriptionFormat> EnabledFormats => Formats.Where(f => f.IsEnabled).ToList();

    /// <summary>An Article_Name is selectable when at least one of its rows is Enabled.</summary>
    public bool IsEnabled => Formats.Any(f => f.IsEnabled);

    public string Comments => string.Join(" | ", Formats.Select(f => f.Comments).Where(c => c.Length > 0).Distinct());

    /// <summary>Normalized names of every variable the Variables sheet describes for this Article_Name.</summary>
    internal IEnumerable<string> VariableKeys => _variableDescriptions.Keys;

    /// <summary>Help text for a variable, or null if the Variables sheet has none.</summary>
    public string? GetVariableDescription(string variableName)
        => _variableDescriptions.TryGetValue(DescriptionTemplate.KeyOf(variableName), out var text) && text.Length > 0 ? text : null;

    public override string ToString() => Name;
}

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

/// <summary>The data workbook could not be read at all (missing, locked, corrupt, or missing required sheets/columns).</summary>
public sealed class CatalogLoadException : Exception
{
    public CatalogLoadException(string message, Exception? inner = null) : base(message, inner) { }
}
