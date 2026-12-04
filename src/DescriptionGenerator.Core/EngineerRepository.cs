namespace DescriptionGenerator.Core;

/// <summary>Loads the list of engineer names from a text file, one name per line.</summary>
public static class EngineerRepository
{
    public static IReadOnlyList<string> Load(string filePath)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<string>();

        foreach (var name in TextListFile.ReadLines(filePath))
        {
            if (seen.Add(name))
                results.Add(name);
        }

        return results;
    }
}
