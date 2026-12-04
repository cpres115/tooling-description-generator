using ExcelDataReader;

namespace DescriptionGenerator.Core;

/// <summary>Reads every sheet of an .xlsx file into rows of plain text cells.</summary>
internal static class SpreadsheetReader
{
    static SpreadsheetReader()
    {
        // ExcelDataReader looks up Windows-1252 while opening any workbook. Unlike .NET Framework, modern .NET
        // doesn't include that code page until a provider is registered; without this the reader throws
        // "No data is available for encoding 1252". The provider ships inside .NET itself - no extra package.
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    }

    public static Dictionary<string, List<string?[]>> ReadAllSheets(string path)
    {
        // ReadWrite|Delete sharing: Excel holds the workbook open while the list's maintainer edits it,
        // and we only ever want the last saved copy - the app must not fail just because it is open.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = ExcelReaderFactory.CreateOpenXmlReader(stream);

        var sheets = new Dictionary<string, List<string?[]>>(StringComparer.OrdinalIgnoreCase);
        do
        {
            var rows = new List<string?[]>();
            while (reader.Read())
            {
                var cells = new string?[reader.FieldCount];
                for (var i = 0; i < cells.Length; i++)
                    cells[i] = ToText(reader.GetValue(i));
                rows.Add(cells);
            }
            sheets[reader.Name.Trim()] = rows;
        }
        while (reader.NextResult());

        return sheets;
    }

    private static string? ToText(object? value) => value switch
    {
        null => null,
        string s => s.Replace("_x000D_", string.Empty),
        bool b => b ? "TRUE" : "FALSE",
        double d => d == Math.Floor(d) && Math.Abs(d) < 1e15
            ? ((long)d).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
    };
}
