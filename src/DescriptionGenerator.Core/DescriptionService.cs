namespace DescriptionGenerator.Core;

public enum ReloadOutcome
{
    /// <summary>Neither data file has changed since it was last read.</summary>
    Unchanged,
    /// <summary>At least one data file changed and was read successfully.</summary>
    Reloaded,
    /// <summary>A data file changed but could not be read; the previous data is still in use.</summary>
    Failed,
}

/// <summary>
/// Ties together the editable reference data (the article workbook and the engineer list) and the
/// SQLite history. The reference data is re-read on demand, so the app always reflects the latest saved files.
/// </summary>
public sealed class DescriptionService
{
    private readonly string _articleListPath;
    private readonly string _engineersPath;
    private readonly DescriptionHistoryDatabase _history;
    private FileStamp _articleStamp;
    private FileStamp _engineerStamp;

    private readonly record struct FileStamp(DateTime LastWriteUtc, long Length, bool Exists);

    public DescriptionService(string articleListPath, string engineersFilePath, string databaseFilePath)
    {
        _articleListPath = articleListPath;
        _engineersPath = engineersFilePath;
        _history = new DescriptionHistoryDatabase(databaseFilePath);
        Reload(force: true);
    }

    public ArticleCatalog Catalog { get; private set; } = ArticleCatalog.Empty;
    public IReadOnlyList<string> Engineers { get; private set; } = [];

    /// <summary>Why the data could not be read (null when everything loaded). Shown to the user.</summary>
    public string? LoadError { get; private set; }

    public DateTime LastLoadedLocal { get; private set; }

    /// <summary>Re-reads the data files if they changed on disk since the last read (or always, when forced).</summary>
    public ReloadOutcome Reload(bool force = false)
    {
        var articleStamp = Stamp(_articleListPath);
        var engineerStamp = Stamp(_engineersPath);
        var articlesChanged = force || articleStamp != _articleStamp;
        var engineersChanged = force || engineerStamp != _engineerStamp;
        if (!articlesChanged && !engineersChanged)
            return ReloadOutcome.Unchanged;

        var errors = new List<string>();

        if (articlesChanged)
        {
            _articleStamp = articleStamp;
            try { Catalog = ArticleCatalogLoader.Load(_articleListPath); }
            catch (CatalogLoadException ex) { errors.Add(ex.Message); }
        }

        if (engineersChanged)
        {
            _engineerStamp = engineerStamp;
            try { Engineers = EngineerRepository.Load(_engineersPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add($"The engineer list could not be read:\n{_engineersPath}\n\n{ex.Message}");
            }
        }

        LastLoadedLocal = DateTime.Now;
        LoadError = errors.Count == 0 ? null : string.Join("\n\n", errors);
        return errors.Count == 0 ? ReloadOutcome.Reloaded : ReloadOutcome.Failed;
    }

    private static FileStamp Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.LastWriteTimeUtc, info.Length, true) : default;
        }
        catch (IOException) { return default; }
    }

    /// <summary>Records the finished description in history. The caller copies it to the clipboard afterwards.</summary>
    public DescriptionEntry Save(DescriptionDraft draft, string engineerName)
        => _history.Add(draft.Article.Name, draft.VariantLabel, draft.FinalText, engineerName, draft.IsOverride);

    public IReadOnlyList<DescriptionEntry> GetHistory() => _history.GetAll();

    /// <summary>
    /// Descriptions already saved for the draft's Article_Name (and chosen variant, if it has one), to show as examples.
    /// Newest first; each distinct description once.
    /// </summary>
    public HistoryExamples GetExamples(DescriptionDraft draft, int limit = 100)
        => _history.GetExamples(draft.Article.Name, draft.Format?.VariantLabel ?? string.Empty, limit);
}
