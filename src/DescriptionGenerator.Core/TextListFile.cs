namespace DescriptionGenerator.Core;

internal static class TextListFile
{
    /// <summary>
    /// Reads a text file and returns trimmed, non-empty lines, skipping blank lines and lines starting
    /// with '#' (comments in the editable data files).
    /// </summary>
    public static IReadOnlyList<string> ReadLines(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Required data file not found: {filePath}", filePath);

        var lines = new List<string>();
        // Shared read so a maintainer with the file open in Notepad doesn't block the app.
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } rawLine)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            lines.Add(line);
        }
        return lines;
    }
}
