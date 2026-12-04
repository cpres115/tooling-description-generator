namespace DescriptionGenerator.Core.Tests;

/// <summary>Creates unique temp paths and deletes them when the test class is disposed.</summary>
public abstract class TempFileTest : IDisposable
{
    private readonly List<string> _paths = [];

    protected string TempPath(string extension)
    {
        var path = Path.Combine(Path.GetTempPath(), $"descgen_{Guid.NewGuid():N}{extension}");
        _paths.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (var path in _paths)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
        }
    }
}
