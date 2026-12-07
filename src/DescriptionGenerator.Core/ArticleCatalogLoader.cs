using System.Text.RegularExpressions;

namespace DescriptionGenerator.Core;

/// <summary>
/// Loads the data workbook (<c>article_names.xlsx</c>): an "Articles" sheet (one row per Article_Name or
/// variant), a "Variables" sheet (one row per variable per Article_Name) and an optional "Lists" sheet (the entries of the
/// drop-down variables, one list per column). Sheets are found by name and columns by header text, so the maintainer can
/// reorder them or add their own sheets and columns.
/// </summary>
public static class ArticleCatalogLoader
{
    private const string ArticlesSheet = "Articles";
    private const string VariablesSheet = "Variables";
    private const string ListsSheet = "Lists";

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

        var lists = ReadLists(sheets, issues);
        var groups = ReadArticleRows(articlesTable, issues);
        var definitions = ReadVariableRows(variablesTable, groups.ToDictionary(g => g.Key, g => g.Value.Formats.Any(f => f.IsEnabled)), lists, issues);

        var articles = new List<ArticleName>();
        foreach (var group in groups.Values)
        {
            definitions.TryGetValue(group.Key, out var rows);
            var article = new ArticleName(group.DisplayName, group.Formats, rows ?? []);
            Validate(article, lists, issues);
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

    // ---- Lists sheet -------------------------------------------------------------------------------

    private sealed record ChoiceList(string Name, IReadOnlyList<ListChoice> Items);

    /// <summary>
    /// Reads the optional Lists sheet: the first non-empty row holds the list names, one per column, and the cells below each
    /// name are that list's entries (blank cells are skipped; an entry written <c>Shown =&gt; written</c> shows one text and
    /// writes another, see <see cref="ListChoice.Parse"/>). The result is keyed by <see cref="DescriptionTemplate.KeyOf"/>.
    /// </summary>
    private static Dictionary<string, ChoiceList> ReadLists(Dictionary<string, List<string?[]>> sheets, List<string> issues)
    {
        var lists = new Dictionary<string, ChoiceList>();
        if (!sheets.TryGetValue(ListsSheet, out var rows))
            return lists;

        var headerRow = rows.FindIndex(r => r.Any(c => !string.IsNullOrWhiteSpace(c)));
        if (headerRow < 0)
            return lists;

        var header = rows[headerRow];
        for (var c = 0; c < header.Length; c++)
        {
            var name = DescriptionTemplate.Clean(header[c]);
            if (name.Length == 0)
                continue;

            var key = DescriptionTemplate.KeyOf(name);
            var items = new List<ListChoice>();
            for (var r = headerRow + 1; r < rows.Count; r++)
            {
                if (c >= rows[r].Length)
                    continue;
                var item = ListChoice.Parse(rows[r][c], out var entryProblem);
                if (entryProblem is not null)
                    issues.Add($"Lists sheet, list \"{name}\": {entryProblem}.");
                if (item is null)
                    continue;
                if (items.Any(existing => string.Equals(existing.Display, item.Display, StringComparison.OrdinalIgnoreCase)))
                    issues.Add($"Lists sheet, list \"{name}\": \"{item.Display}\" is entered more than once; the repeat is ignored.");
                else
                    items.Add(item);
            }

            if (lists.ContainsKey(key))
                issues.Add($"Lists sheet: there are two lists called \"{name}\"; only the first one is used.");
            else
                lists[key] = new ChoiceList(name, items);
        }
        return lists;
    }

    // ---- Variables sheet ---------------------------------------------------------------------------

    /// <summary>
    /// Reads the Variables sheet. Besides Article_Name, Variable and Description it understands the optional columns
    /// Required, Type (Text / Number / Toggle / Dropdown), Units, List, Text_If_Yes, Text_After and Variant; a column that is
    /// missing or a cell that is blank simply means "not set". The older Number_Required column is still understood when
    /// Type is blank. Problems in rows that belong to a Disabled article are not reported (those articles may be unfinished).
    /// </summary>
    private static Dictionary<string, List<VariableDefinition>> ReadVariableRows(
        Table table, Dictionary<string, bool> articleEnabled, Dictionary<string, ChoiceList> lists, List<string> issues)
    {
        var result = new Dictionary<string, List<VariableDefinition>>();
        var seen = new HashSet<string>();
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
            if (!articleEnabled.TryGetValue(articleKey, out var isEnabled))
            {
                issues.Add($"Variables row {rowNumber}: \"{name}\" is not an Article_Name on the Articles sheet; this row is ignored.");
                continue;
            }

            var variant = DescriptionTemplate.Clean(table.Get(row, "VARIANT"));
            var where = variant.Length > 0 ? $"{name} / {variable} ({variant})" : $"{name} / {variable}";
            void Report(string message)
            {
                if (isEnabled)
                    issues.Add($"Variables row {rowNumber} ({where}): {message}");
            }

            var required = ParseToggle(table.Get(row, "REQUIRED"), out var requiredRecognized);
            if (!requiredRecognized)
                Report($"the Required value \"{table.Get(row, "REQUIRED")}\" was not recognized, so it is treated as blank (the format's OPT. notation decides). Use Yes or No.");

            var kind = ReadKind(table, row, out var kindProblem);
            if (kindProblem is not null)
                Report(kindProblem);

            var unitsText = table.Get(row, "UNITS", "UNIT");
            var units = UnitOption.ParseList(unitsText, out var unitProblems);
            foreach (var problem in unitProblems)
                Report($"in Units, {problem}.");

            var yesText = DescriptionTemplate.Clean(table.Get(row, "TEXTIFYES", "YESTEXT", "TOGGLETEXT", "TEXTWHENYES", "ADDSTEXT", "TEXTIFON"));
            var textAfter = DescriptionTemplate.Clean(table.Get(row, "TEXTAFTER", "SUFFIX", "TEXTAFTERVALUE"));

            // The List column names a list on the Lists sheet; an unknown name leaves no choices (the Data check says so).
            var listName = DescriptionTemplate.Clean(table.Get(row, "LIST", "LISTNAME", "DROPDOWNLIST", "DROPDOWN"));
            IReadOnlyList<ListChoice>? choices = null;
            if (listName.Length > 0)
                choices = lists.TryGetValue(DescriptionTemplate.KeyOf(listName), out var found) ? found.Items : [];

            // The same variable twice (for the same variant) is a copy-paste slip; the first row wins.
            if (!seen.Add($"{articleKey}\u0001{DescriptionTemplate.KeyOf(variable)}\u0001{DescriptionTemplate.KeyOf(variant)}"))
            {
                Report("this variable is listed more than once; only the first row is used.");
                continue;
            }

            if (!result.TryGetValue(articleKey, out var perArticle))
                result[articleKey] = perArticle = [];
            perArticle.Add(new VariableDefinition(
                variable,
                Description: DescriptionTemplate.Clean(table.Get(row, "DESCRIPTION")),
                Required: required,
                Kind: kind,
                Units: units,
                Variant: variant,
                SourceRow: rowNumber,
                YesText: yesText.Length > 0 ? yesText : null,
                ListName: listName.Length > 0 ? listName : null,
                Choices: choices,
                TextAfter: textAfter.Length > 0 ? textAfter : null));
        }
        return result;
    }

    /// <summary>
    /// The variable's kind for one Variables row. The Type column decides (Text, Number or Toggle - a few other words are
    /// accepted, see <see cref="ParseKind"/>); when it is blank the older Number_Required = Yes still means Number.
    /// Null when nothing is set. <paramref name="problem"/> describes an unrecognized cell.
    /// </summary>
    private static VariableKind? ReadKind(Table table, string?[] row, out string? problem)
    {
        problem = null;
        var typeText = table.Get(row, "TYPE", "VARIABLETYPE", "KIND", "ENTRYTYPE");
        if (typeText is not null)
        {
            var parsed = ParseKind(typeText);
            if (parsed is not null)
                return parsed;
            problem = $"the Type \"{DescriptionTemplate.Clean(typeText)}\" was not recognized, so it is treated as Text. Use Text, Number, Toggle or Dropdown.";
            return VariableKind.Text;
        }

        var legacy = ParseToggle(table.Get(row, "NUMBERREQUIRED", "NUMBER", "FLOATREQUIRED", "FLOAT", "NUMERIC"), out var recognized);
        if (!recognized)
            problem = $"the Number_Required value \"{table.Get(row, "NUMBERREQUIRED", "NUMBER", "FLOATREQUIRED", "FLOAT", "NUMERIC")}\" was not recognized, so a number is not required. Use Yes or No.";
        return legacy == true ? VariableKind.Number : null;
    }

    /// <summary>
    /// Reads a Type cell: Text/String(s)/Free text, Number/Float/With Units, Toggle/Yes-No/Checkbox/Switch,
    /// Dropdown/Drop-down List/Pick list/Choice. Null when it is none of those.
    /// </summary>
    internal static VariableKind? ParseKind(string? text)
    {
        var key = HeaderKey(text);
        return key switch
        {
            "TEXT" or "STRING" or "STRINGS" or "FREETEXT" or "TEXTS" => VariableKind.Text,
            "NUMBER" or "NUMBERS" or "NUMERIC" or "FLOAT" or "DECIMAL" or "WITHUNITS" or "UNITS" or "NUMBERWITHUNITS" or "NUMBERUNITS" or "MEASUREMENT" => VariableKind.Number,
            "TOGGLE" or "TOGGLES" or "YESNO" or "YES/NO" or "CHECKBOX" or "SWITCH" or "BOOLEAN" or "BOOL" => VariableKind.Toggle,
            "DROPDOWN" or "DROPDOWNS" or "DROPDOWNLIST" or "LIST" or "PICKLIST" or "CHOICE" or "CHOICES" or "SELECT" or "COMBOBOX" => VariableKind.Dropdown,
            _ => null,
        };
    }

    // ---- Data check (only for Enabled rows: disabled rows are allowed to be unfinished) --------------

    private static void Validate(ArticleName article, Dictionary<string, ChoiceList> lists, List<string> issues)
    {
        var enabled = article.EnabledFormats;
        if (enabled.Count == 0)
            return;

        if (article.Formats.Count > 1 && article.Formats.Any(f => f.VariantLabel.Length == 0))
            issues.Add($"{article.Name}: it has several rows but some have no Variant label. Give every row a Variant label.");

        var appended = new List<string>();
        foreach (var format in enabled)
        {
            if (format.Template is null)
            {
                var which = format.VariantLabel.Length > 0 ? $"{article.Name} ({format.VariantLabel})" : article.Name;
                issues.Add($"{which} is Enabled but has no description format (found \"{format.FormatText}\"). Engineers can only use Override Text for it until a format is added.");
                continue;
            }

            foreach (var problem in format.Template.Problems)
                issues.Add($"{article.Name}: {problem}");

            foreach (var variable in format.Variables)
            {
                if (variable.Description is null)
                    issues.Add($"{article.Name}: the variable [{variable.Name}] has no description on the Variables sheet.");

                // The format says [OPT. X] but the Required column says Yes: the column wins, so tell the maintainer.
                // (A variable the app appended is not in the written format, so there is nothing to disagree with.)
                var written = format.Template.Variables.FirstOrDefault(v => DescriptionTemplate.KeyOf(v.Name) == DescriptionTemplate.KeyOf(variable.Name));
                if (written is { IsOptional: true } && !variable.IsOptional)
                    issues.Add($"{article.Name}: the format says [OPT. {variable.Name}] but Required is Yes on the Variables sheet. The Required column is used; remove \"OPT. \" from the format to match.");
            }

            foreach (var name in format.AppendedVariables)
                if (!appended.Contains(name, StringComparer.OrdinalIgnoreCase))
                    appended.Add(name);
        }

        // Listed on the Variables sheet but placed by no format: the app still shows it (at the end) - say so.
        foreach (var name in appended)
            issues.Add($"{article.Name}: the variable \"{name}\" is on the Variables sheet but no format places it, so it was added to the end of the description. Add [{name}] to the format to choose where it goes.");

        // Settings that only make sense for one Type: say so when they sit on a variable of another Type, or are missing.
        foreach (var definition in article.Definitions)
        {
            var effective = EffectiveKind(article, definition);
            if (definition.Units is { Count: > 0 } && effective != VariableKind.Number)
                issues.Add($"Variables row {definition.SourceRow} ({article.Name} / {definition.Name}): Units are listed but the Type is not Number, so the units are ignored.");
            if (!string.IsNullOrWhiteSpace(definition.YesText) && effective != VariableKind.Toggle)
                issues.Add($"Variables row {definition.SourceRow} ({article.Name} / {definition.Name}): Text_If_Yes is filled in but the Type is not Toggle, so it is ignored.");
            if (definition.Variant.Length == 0 && effective == VariableKind.Toggle && string.IsNullOrWhiteSpace(definition.YesText)
                && !article.Definitions.Any(d => d.Variant.Length > 0 && DescriptionTemplate.KeyOf(d.Name) == DescriptionTemplate.KeyOf(definition.Name) && !string.IsNullOrWhiteSpace(d.YesText)))
                issues.Add($"Variables row {definition.SourceRow} ({article.Name} / {definition.Name}): the Type is Toggle but Text_If_Yes is blank, so switching it to Yes would add nothing.");
            if (definition.Required == true && effective == VariableKind.Toggle)
                issues.Add($"Variables row {definition.SourceRow} ({article.Name} / {definition.Name}): Required is Yes on a Toggle, which is ignored - a toggle is always optional (No simply adds nothing).");
            if (!string.IsNullOrWhiteSpace(definition.TextAfter) && effective == VariableKind.Toggle)
                issues.Add($"Variables row {definition.SourceRow} ({article.Name} / {definition.Name}): Text_After is filled in on a Toggle, which is ignored - a toggle adds its Text_If_Yes instead.");

            var where = $"Variables row {definition.SourceRow} ({article.Name} / {definition.Name})";
            if (!string.IsNullOrWhiteSpace(definition.ListName) && effective != VariableKind.Dropdown)
                issues.Add($"{where}: List is filled in but the Type is not Dropdown, so the list is ignored.");
            if (effective == VariableKind.Dropdown)
            {
                if (string.IsNullOrWhiteSpace(definition.ListName))
                {
                    if (definition.Variant.Length == 0)
                        issues.Add($"{where}: the Type is Dropdown but List is blank, so it is shown as a text box. Put the name of a list from the Lists sheet in List.");
                }
                else if (!lists.ContainsKey(DescriptionTemplate.KeyOf(definition.ListName)))
                {
                    var known = lists.Count == 0 ? "The workbook has no Lists sheet with lists on it." : $"Lists found: {string.Join(", ", lists.Values.Select(l => l.Name))}.";
                    issues.Add($"{where}: the list \"{definition.ListName}\" was not found on the Lists sheet, so it is shown as a text box. {known}");
                }
                else if (definition.Choices is not { Count: > 0 })
                {
                    issues.Add($"{where}: the list \"{definition.ListName}\" on the Lists sheet has no entries, so it is shown as a text box.");
                }
            }
        }

        // A row for one variant that names a variable that variant's format does not use has no effect.
        foreach (var definition in article.Definitions.Where(d => d.Variant.Length > 0))
        {
            var format = article.Formats.FirstOrDefault(f => DescriptionTemplate.KeyOf(f.VariantLabel) == DescriptionTemplate.KeyOf(definition.Variant));
            if (format is null)
            {
                issues.Add($"Variables row {definition.SourceRow}: \"{definition.Variant}\" is not a Variant of {article.Name} on the Articles sheet, so this row has no effect.");
            }
            else if (format.IsEnabled && format.Template is not null
                     && !format.Variables.Any(v => DescriptionTemplate.KeyOf(v.Name) == DescriptionTemplate.KeyOf(definition.Name)))
            {
                issues.Add($"Variables row {definition.SourceRow}: [{definition.Name}] is not part of the \"{definition.Variant}\" format of {article.Name}, so this row has no effect.");
            }
        }
    }

    /// <summary>The Type a row ends up with: its own, else the general row's for the same variable, else Text.</summary>
    private static VariableKind EffectiveKind(ArticleName article, VariableDefinition definition)
        => definition.Kind
           ?? article.Definitions.FirstOrDefault(d => d.Variant.Length == 0 && DescriptionTemplate.KeyOf(d.Name) == DescriptionTemplate.KeyOf(definition.Name))?.Kind
           ?? VariableKind.Text;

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

    /// <summary>A Yes/No toggle cell: true, false, or null when blank. <paramref name="recognized"/> is false for anything else.</summary>
    private static bool? ParseToggle(string? text, out bool recognized)
    {
        recognized = true;
        switch (DescriptionTemplate.Clean(text).ToUpperInvariant())
        {
            case "":
                return null;
            case "YES" or "Y" or "TRUE" or "1" or "X" or "ON" or "REQUIRED":
                return true;
            case "NO" or "N" or "FALSE" or "0" or "OFF" or "OPTIONAL":
                return false;
            default:
                recognized = false;
                return null;
        }
    }

    private static IEnumerable<string> SplitLines(string? text)
        => (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
}
