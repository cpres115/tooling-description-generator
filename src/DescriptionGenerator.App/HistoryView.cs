using DescriptionGenerator.Core;

namespace DescriptionGenerator.App;

/// <summary>
/// The "History" tab: every description ever saved, filterable by Article_Name and by engineer (two independent
/// checklists, combined with AND, like the Tooling Part Number Generator's History by Type view) plus a text search.
/// </summary>
internal sealed class HistoryView : Panel
{
    private readonly DescriptionService _service;

    private CheckedListBox _articleFilter = null!;
    private CheckedListBox _engineerFilter = null!;
    private TextBox _searchBox = null!;
    private DataGridView _grid = null!;
    private Label _countLabel = null!;
    private Button _copyButton = null!;

    // Names the user has deliberately unchecked. Remembered across refreshes so new history entries (and new names)
    // appear checked, while a filter the user set is not silently undone.
    private readonly HashSet<string> _uncheckedArticles = new(StringComparer.Ordinal);
    private readonly HashSet<string> _uncheckedEngineers = new(StringComparer.Ordinal);
    private bool _loadingLists;

    private IReadOnlyList<DescriptionEntry> _allEntries = [];

    public HistoryView(DescriptionService service)
    {
        _service = service;
        Dock = DockStyle.Fill;

        var gridCard = UiKit.CreateCard();
        gridCard.Dock = DockStyle.Fill;
        BuildGrid(gridCard);

        var spacer = new Panel { Dock = DockStyle.Left, Width = 16 };

        var filterColumn = BuildFilterColumn();
        filterColumn.Dock = DockStyle.Left;
        filterColumn.Width = 280;

        // Fill first, then the spacer, then the filter column last so it sits at the left edge.
        Controls.Add(gridCard);
        Controls.Add(spacer);
        Controls.Add(filterColumn);
    }

    /// <summary>Re-reads the history database and rebuilds the filter lists (called whenever the tab is opened).</summary>
    public void RefreshFromDatabase()
    {
        try
        {
            _allEntries = _service.GetHistory();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"The history could not be read.\n\n{ex.Message}", "History", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        FillFilter(_articleFilter, _allEntries.Select(e => e.ArticleName), _uncheckedArticles);
        FillFilter(_engineerFilter, _allEntries.Select(e => e.EngineerName), _uncheckedEngineers);
        ApplyFilters();
    }

    private void FillFilter(CheckedListBox list, IEnumerable<string> names, HashSet<string> unchecked_)
    {
        _loadingLists = true;
        try
        {
            list.Items.Clear();
            foreach (var name in names.Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                list.Items.Add(name, isChecked: !unchecked_.Contains(name));
        }
        finally
        {
            _loadingLists = false;
        }
    }

    private Panel BuildFilterColumn()
    {
        var column = new TableLayoutPanel { ColumnCount = 1, RowCount = 2 };
        column.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        column.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

        _articleFilter = new CheckedListBox();
        var articleCard = BuildFilterCard("Filter by Article_Name", _articleFilter, _uncheckedArticles);
        articleCard.Dock = DockStyle.Fill;
        articleCard.Margin = new Padding(0, 0, 0, 8);

        _engineerFilter = new CheckedListBox();
        var engineerCard = BuildFilterCard("Filter by Engineer", _engineerFilter, _uncheckedEngineers);
        engineerCard.Dock = DockStyle.Fill;
        engineerCard.Margin = new Padding(0, 8, 0, 0);

        column.Controls.Add(articleCard, 0, 0);
        column.Controls.Add(engineerCard, 0, 1);
        return column;
    }

    /// <summary>A card with a checklist (all checked by default) plus Select All / Clear All; any change refilters live.</summary>
    private Panel BuildFilterCard(string headerText, CheckedListBox list, HashSet<string> unchecked_)
    {
        var card = UiKit.CreateCard();

        list.Dock = DockStyle.Fill;
        list.BorderStyle = BorderStyle.None;
        list.CheckOnClick = true;
        list.IntegralHeight = false;
        list.Font = Theme.Base;
        list.ItemCheck += (_, e) =>
        {
            if (_loadingLists)
                return;

            var name = (string)list.Items[e.Index];
            if (e.NewValue == CheckState.Checked)
                unchecked_.Remove(name);
            else
                unchecked_.Add(name);

            // The check state is applied after this event returns, so refilter once it has been.
            if (IsHandleCreated)
                BeginInvoke(new Action(ApplyFilters));
        };

        var buttonRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 52, ColumnCount = 2, Padding = new Padding(12, 8, 12, 8) };
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var selectAll = UiKit.CreateSecondaryButton("Select All");
        selectAll.Dock = DockStyle.Fill;
        selectAll.Margin = new Padding(0, 0, 4, 0);
        selectAll.Click += (_, _) => SetAllChecked(list, unchecked_, true);

        var clearAll = UiKit.CreateSecondaryButton("Clear All");
        clearAll.Dock = DockStyle.Fill;
        clearAll.Margin = new Padding(4, 0, 0, 0);
        clearAll.Click += (_, _) => SetAllChecked(list, unchecked_, false);

        buttonRow.Controls.Add(selectAll, 0, 0);
        buttonRow.Controls.Add(clearAll, 1, 0);

        card.Controls.Add(list);
        card.Controls.Add(buttonRow);
        card.Controls.Add(UiKit.CreateCardHeader(headerText));
        return card;
    }

    private void SetAllChecked(CheckedListBox list, HashSet<string> unchecked_, bool value)
    {
        _loadingLists = true;
        try
        {
            for (var i = 0; i < list.Items.Count; i++)
            {
                var name = (string)list.Items[i];
                list.SetItemChecked(i, value);
                if (value)
                    unchecked_.Remove(name);
                else
                    unchecked_.Add(name);
            }
        }
        finally
        {
            _loadingLists = false;
        }
        ApplyFilters();
    }

    private void BuildGrid(Panel card)
    {
        _grid = UiKit.CreateStyledGrid();
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Created", HeaderText = "Saved", DataPropertyName = nameof(HistoryRow.Created), FillWeight = 18, MinimumWidth = 150 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Engineer", HeaderText = "Engineer", DataPropertyName = nameof(HistoryRow.Engineer), FillWeight = 16 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ArticleName", HeaderText = "Article_Name", DataPropertyName = nameof(HistoryRow.ArticleName), FillWeight = 20 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Art_Name_Compl", DataPropertyName = nameof(HistoryRow.Description), FillWeight = 38 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Override", HeaderText = "Override", DataPropertyName = nameof(HistoryRow.Override), FillWeight = 10, MinimumWidth = 90 });
        _grid.SelectionChanged += (_, _) => UpdateCopyEnabled();

        // Toolbar above the grid: search box on the left, selection copy on the right.
        var toolbar = new Panel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(16, 10, 16, 8) };

        _copyButton = UiKit.CreateSecondaryButton("Copy Selected Description", 250);
        _copyButton.Dock = DockStyle.Right;
        _copyButton.Click += (_, _) => OnCopySelected();

        _countLabel = new Label
        {
            Dock = DockStyle.Right,
            Width = 190,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            Padding = new Padding(0, 0, 12, 0),
        };

        _searchBox = UiKit.CreateBorderlessTextBox();
        _searchBox.TextChanged += (_, _) => ApplyFilters();
        var searchField = UiKit.CreateFieldBox(_searchBox);
        searchField.Dock = DockStyle.Fill;
        searchField.Padding = new Padding(10, 6, 10, 0);

        var searchLabel = new Label
        {
            Text = "Search",
            Dock = DockStyle.Left,
            Width = 70,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.BaseBold,
            ForeColor = Theme.Navy,
        };

        // Fill first, then Right items (innermost first), then the Left label last so it sits at the far left.
        toolbar.Controls.Add(searchField);
        toolbar.Controls.Add(_countLabel);
        toolbar.Controls.Add(_copyButton);
        toolbar.Controls.Add(searchLabel);

        card.Controls.Add(_grid);
        card.Controls.Add(toolbar);
        card.Controls.Add(UiKit.CreateCardHeader("Saved Descriptions"));
        UpdateCopyEnabled();
    }

    private void ApplyFilters()
    {
        var articles = _articleFilter.CheckedItems.Cast<string>().ToHashSet(StringComparer.Ordinal);
        var engineers = _engineerFilter.CheckedItems.Cast<string>().ToHashSet(StringComparer.Ordinal);
        var search = _searchBox.Text.Trim();

        var rows = _allEntries
            .Where(e => articles.Contains(e.ArticleName) && engineers.Contains(e.EngineerName))
            .Where(e => search.Length == 0
                        || e.Description.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || e.ArticleName.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || e.EngineerName.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(e => new HistoryRow(
                e.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                e.EngineerName,
                e.ArticleName,
                e.Description,
                e.IsOverride ? "Yes" : string.Empty))
            .ToList();

        _grid.DataSource = null;
        _grid.DataSource = rows;
        _grid.ClearSelection();
        _countLabel.Text = rows.Count == _allEntries.Count ? $"{rows.Count} saved" : $"{rows.Count} of {_allEntries.Count} saved";
        UpdateCopyEnabled();
    }

    private void UpdateCopyEnabled() => _copyButton.Enabled = _grid.SelectedRows.Count > 0;

    private void OnCopySelected()
    {
        if (_grid.SelectedRows.Count == 0 || _grid.SelectedRows[0].DataBoundItem is not HistoryRow row)
            return;

        if (UiKit.TryCopyToClipboard(row.Description))
        {
            _copyButton.Text = "Copied!";
            _copyButton.Enabled = false;
            var timer = new System.Windows.Forms.Timer { Interval = 1200 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                timer.Dispose();
                _copyButton.Text = "Copy Selected Description";
                UpdateCopyEnabled();
            };
            timer.Start();
        }
        else
        {
            MessageBox.Show("Could not copy to the clipboard. Please try again.", "Copy failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private sealed record HistoryRow(string Created, string Engineer, string ArticleName, string Description, string Override);
}
