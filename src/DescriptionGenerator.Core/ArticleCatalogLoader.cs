using System.Text.RegularExpressions;

namespace DescriptionGenerator.Core;

/// <summary>
/// Loads the data workbook (<c>article_names.xlsx</c>): an "Articles" sheet (one row per Article_Name or
/// variant) and a "Variables" sheet (one row per variable per Article_Name). Sheets are found by name and
/// columns by header text, so the maintainer can reorder them or add their own sheets and columns.
/// </summary>
public static class ArticleCatalogLoader
{
    private const string ArticlesSheet = "Articles";
    private const string VariablesSheet = "Variables";

    private static readonly Regex HeaderNoise = new(@"[\s_.\-]+", RegexOptions.Compiled);

    public static ArticleCatalog Load(string path)
    {
        if (!File.Exists(path))
            throw new CatalogLoadException($"The article list was not found:\n{path}");

        Dictionary<string, List<string?[]>> sheets;
        try
        {
            sheets = SpreadsheetReader.ReadAllSheets(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CatalogLoadException($"The article list could not be opened:\n{path}\n\n{ex.Message}", ex);
        }
        catch (Exception ex)
        {
            throw new CatalogLoadException(
                $"The article list is not a readable .xlsx workbook (or is password-protected):\n{path}\n\n{ex.Message}", ex);
        }

        var issues = new List<string>();
        var articlesTable = FindTable(sheets, ArticlesSheet, path,
            required: [Column("ARTICLENAME", "Article_Name"), Column("ENABLED", "Enabled"), Column("DESCRIPTIONFORMAT", "Description_Format", "FORMAT")]);
        var variablesTable = FindTable(sheets, VariablesSheet, path,
            required: [Column("ARTICLENAME", "Article_Name"), Column("VARIABLE", "Variable"), Column("DESCRIPTION", "Description")]);

        var groups = ReadArticleRows(articlesTable, issues);
        var variableDescriptions = ReadVariableRows(variablesTable, groups.Keys.ToHashSet(), issues);

        var articles = new List<ArticleName>();
        foreach (var group in groups.Values)
        {
            variableDescriptions.TryGetValue(group.Key, out var descriptions);
            var article = new ArticleName(group.DisplayName, group.Formats, descriptions ?? new Dictionary<string, string>());
            Validate(article, issues);
            articles.Add(article);
        }

        var info = new FileInfo(path);
        return new ArticleCatalog(path, articles, issues, info.LastWriteTimeUtc, info.Length);
    }

    // ---- Articles sheet ----------------------------------------------------------------------------

    private sealed class ArticleGroup(string key, string displayName)
    {
        public string Key { get; } = key;
        public string DisplayName { get; } = displayName;
        public List<DescriptionFormat> Formats { get; } = [];
    }

    private static Dictionary<string, ArticleGroup> ReadArticleRows(Table table, List<string> issues)
    {
        var groups = new Dictionary<string, ArticleGroup>();
        for (var r = table.FirstDataRow; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            var name = DescriptionTemplate.Clean(table.Get(row, "ARTICLENAME"));
            if (name.Length == 0)
                continue; // blank spacer row (or a row with only comments - nothing to attach it to)

            var rowNumber = r + 1;
            var enabledText = table.Get(row, "ENABLED");
            var isEnabled = ParseEnabled(enabledText, out var recognized);
            if (!recognized)
                issues.Add($"Articles row {rowNumber} ({name}): the Enabled value \"{enabledText}\" was not recognized, so the row is treated as Disabled. Use Enabled or Disabled.");

            var format = new DescriptionFormat(
                variantLabel: table.Get(row, "VARIANT") ?? string.Empty,
                formatText: table.Get(row, "DESCRIPTIONFORMAT") ?? string.Empty,
                isEnabled: isEnabled,
                examples: SplitLines(table.Get(row, "EXAMPLES")),
                comments: table.Get(row, "COMMENTS", "COMMENT", "NOTES") ?? string.Empty,
                sourceRow: rowNumber);

            var key = DescriptionTemplate.KeyOf(name);
            if (!groups.TryGetValue(key, out var group))
                groups[key] = group = new ArticleGroup(key, name);

            var duplicate = group.Formats.FirstOrDefault(f => DescriptionTemplate.KeyOf(f.VariantLabel) == DescriptionTemplate.KeyOf(format.VariantLabel));
            if (duplicate is not null)
            {
                var variant = format.VariantLabel.Length > 0 ? $" (variant \"{format.VariantLabel}\")" : string.Empty;
                issues.Add($"Articles row {rowNumber}: {name}{variant} is already listed on row {duplicate.SourceRow}; this duplicate row is ignored.");
                continue;
            }
            group.Formats.Add(format);
        }
        return groups;
    }

    // ---- Variables sheet ---------------------------------------------------------------------------

    private static Dictionary<string, Dictionary<string, string>> ReadVariableRows(Table table, HashSet<string> knownArticles, List<string> issues)
    {
        var result = new Dictionary<string, Dictionary<string, string>>();
        for (var r = table.FirstDataRow; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            var name = DescriptionTemplate.Clean(table.Get(row, "ARTICLENAME"));
            var variable = DescriptionTemplate.Clean(table.Get(row, "VARIABLE"));
            if (name.Length == 0 && variable.Length == 0)
                continue;

            var rowNumber = r + 1;
            var articleKey = DescriptionTemplate.KeyOf(name);
            if (name.Length == 0 || variable.Length == 0)
            {
                issues.Add($"Variables row {rowNumber}: both Article_Name and Variable are needed; this row is ignored.");
                continue;
            }
            if (!knownArticles.Contains(articleKey))
            {
                issues.Add($"Variables row {rowNumber}: \"{name}\" is not an Article_Name on the Articles sheet; this row is ignored.");
                continue;
            }

            if (!result.TryGetValue(articleKey, out var perArticle))
                result[articleKey] = perArticle = new Dictionary<string, string>();

            var variableKey = DescriptionTemplate.KeyOf(variable);
            if (!perArticle.TryAdd(variableKey, DescriptionTemplate.Clean(table.Get(row, "DESCRIPTION"))))
                issues.Add($"Variables row {rowNumber}: {name} / {variable} is listed more than once; only the first is used.");
        }
        return result;
    }

    // ---- Data check (only for Enabled rows: disabled rows are allowed to be unfinished) --------------

    private static void Validate(ArticleName article, List<string> issues)
    {
        var enabled = article.EnabledFormats;
        if (enabled.Count == 0)
            return;

        if (article.Formats.Count > 1 && article.Formats.Any(f => f.VariantLabel.Length == 0))
            issues.Add($"{article.Name}: it has several rows but some have no Variant label. Give every row a Variant label.");

        var usedVariables = new HashSet<string>();
        foreach (var format in enabled)
        {
            if (format.Template is null)
            {
                var which = format.VariantLabel.Length > 0 ? $"{article.Name} ({format.VariantLabel})" : article.Name;
                issues.Add($"{which} is Enabled but has no description format (found \"{format.FormatText}\"). Engineers can only use Master Override for it until a format is added.");
                continue;
            }

            foreach (var problem in format.Template.Problems)
                issues.Add($"{article.Name}: {problem}");

            foreach (var variable in format.Template.Variables)
            {
                usedVariables.Add(DescriptionTemplate.KeyOf(variable.Name));
                if (article.GetVariableDescription(variable.Name) is null)
                    issues.Add($"{article.Name}: the variable [{variable.Name}] has no description on the Variables sheet.");
            }
        }

        // Variables rows that no enabled format uses: usually a typo in either place.
        foreach (var key in article.VariableKeys)
        {
            if (!usedVariables.Contains(key) && enabled.Any(f => f.Template is not null))
                issues.Add($"{article.Name}: the Variables sheet describes \"{key}\", but no format for it uses that variable. (Check the spelling in the format.)");
        }
    }

    // ---- Table / header helpers ---------------------------------------------------------------------

    private sealed record ColumnSpec(string Canonical, string Display, string[] Aliases);

    private static ColumnSpec Column(string canonical, string display, params string[] aliases) => new(canonical, display, aliases);

    private sealed class Table(List<string?[]> rows, int headerRow, Dictionary<string, int> columns)
    {
        public List<string?[]> Rows { get; } = rows;
        public int FirstDataRow { get; } = headerRow + 1;

        public string? Get(string?[] row, params string[] names)
        {
            foreach (var name in names)
                if (columns.TryGetValue(name, out var index) && index < row.Length && !string.IsNullOrWhiteSpace(row[index]))
                    return row[index];
            return null;
        }
    }

    private static string HeaderKey(string? text) => HeaderNoise.Replace(text ?? string.Empty, string.Empty).ToUpperInvariant();

    private static Table FindTable(Dictionary<string, List<string?[]>> sheets, string sheetName, string path, ColumnSpec[] required)
    {
        if (!sheets.TryGetValue(sheetName, out var rows))
        {
            throw new CatalogLoadException(
                $"The workbook has no sheet named \"{sheetName}\".\n{path}\n\nSheets found: {string.Join(", ", sheets.Keys.Select(k => $"\"{k}\""))}");
        }

        // The header row is the first of the top 20 rows that contains every required column.
        for (var r = 0; r < Math.Min(rows.Count, 20); r++)
        {
            var columns = new Dictionary<string, int>();
            for (var c = 0; c < rows[r].Length; c++)
            {
                var key = HeaderKey(rows[r][c]);
                if (key.Length > 0 && !columns.ContainsKey(key))
                    columns[key] = c;
            }

            var resolved = new Dictionary<string, int>(columns);
            var allPresent = true;
            foreach (var spec in required)
            {
                var found = new[] { spec.Canonical }.Concat(spec.Aliases.Select(HeaderKey)).Where(columns.ContainsKey).ToList();
                if (found.Count == 0) { allPresent = false; break; }
                resolved[spec.Canonical] = columns[found[0]];
            }
            if (allPresent)
                return new Table(rows, r, resolved);
        }

        var missing = required.Select(s => s.Display);
        throw new CatalogLoadException(
            $"The \"{sheetName}\" sheet needs a header row with these columns: {string.Join(", ", missing)}.\n{path}");
    }

    private static bool ParseEnabled(string? text, out bool recognized)
    {
        recognized = true;
        var value = DescriptionTemplate.Clean(text).ToUpperInvariant();
        switch (value)
        {
            case "ENABLED" or "ENABLE" or "TRUE" or "YES" or "Y" or "1" or "X" or "ON":
                return true;
            case "" or "DISABLED" or "DISABLE" or "FALSE" or "NO" or "N" or "0" or "OFF":
                return false;
            default:
                recognized = false;
                return false;
        }
    }

    private static IEnumerable<string> SplitLines(string? text)
        => (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
}
