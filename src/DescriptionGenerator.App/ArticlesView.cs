using DescriptionGenerator.Core;

namespace DescriptionGenerator.App;

/// <summary>
/// The "Article Names" tab: a read-only reference of everything in the data workbook - which Article_Names
/// are Enabled, their formats, and their comments - plus the "Data check" list of any problems found in the file.
/// Useful both for engineers ("why isn't BOLT in the list?") and for whoever maintains the workbook.
/// </summary>
internal sealed class ArticlesView : Panel
{
    private readonly DescriptionService _service;

    private ComboBox _statusFilter = null!;
    private TextBox _searchBox = null!;
    private DataGridView _grid = null!;
    private Label _countLabel = null!;
    private Panel _checkCard = null!;
    private Label _checkHeader = null!;
    private ListBox _checkList = null!;
    private bool _loading;

    private List<ReferenceRow> _rows = [];

    public ArticlesView(DescriptionService service)
    {
        _service = service;
        Dock = DockStyle.Fill;

        var gridCard = UiKit.CreateCard();
        gridCard.Dock = DockStyle.Fill;
        BuildGrid(gridCard);

        var gap = new Panel { Dock = DockStyle.Bottom, Height = 16 };
        _checkCard = BuildCheckCard();

        // Fill first, then Bottom items (innermost first).
        Controls.Add(gridCard);
        Controls.Add(gap);
        Controls.Add(_checkCard);
        gap.Visible = false;
        _checkCard.VisibleChanged += (_, _) => gap.Visible = _checkCard.Visible;
    }

    /// <summary>Re-reads the workbook if it changed, then rebuilds the table and the data check (called whenever the tab opens).</summary>
    public void RefreshFromCatalog()
    {
        _service.Reload();
        var catalog = _service.Catalog;

        _rows = catalog.Articles
            .SelectMany(a => a.Formats.Select(f => new ReferenceRow(
                a.Name,
                f.IsEnabled,
                f.VariantLabel,
                f.HasTemplate ? f.DisplayFormat : (f.FormatText.Length > 0 ? f.FormatText + " (no format yet)" : "(no format yet)"),
                f.Comments)))
            .OrderBy(r => r.ArticleName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var enabled = _rows.Count(r => r.Enabled);
        _loading = true;
        try
        {
            var selected = _statusFilter.SelectedIndex;
            _statusFilter.Items.Clear();
            _statusFilter.Items.Add($"Enabled ({enabled})");
            _statusFilter.Items.Add($"Disabled ({_rows.Count - enabled})");
            _statusFilter.Items.Add($"All ({_rows.Count})");
            _statusFilter.SelectedIndex = selected >= 0 ? selected : 0;
        }
        finally
        {
            _loading = false;
        }

        ApplyFilters();
        ShowDataCheck(catalog);
    }

    private void ShowDataCheck(ArticleCatalog catalog)
    {
        var problems = new List<string>();
        if (_service.LoadError is { } error)
            problems.Add("The article list could not be read: " + error.Replace('\n', ' '));
        problems.AddRange(catalog.Issues);

        _checkCard.Visible = problems.Count > 0;
        _checkHeader.Text = $"Data check - {problems.Count} problem{(problems.Count == 1 ? string.Empty : "s")} found in article_names.xlsx";
        _checkList.Items.Clear();
        foreach (var problem in problems)
            _checkList.Items.Add(problem);
    }

    private Panel BuildCheckCard()
    {
        var card = UiKit.CreateCard();
        card.Dock = DockStyle.Bottom;
        card.Height = 170;
        card.Visible = false;

        _checkList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            Font = Theme.Small,
            ForeColor = Theme.TextPrimary,
            IntegralHeight = false,
            HorizontalScrollbar = true,
        };

        _checkHeader = new Label
        {
            Dock = DockStyle.Top,
            Height = 42,
            Font = Theme.SectionHeader,
            ForeColor = Theme.WarningText,
            BackColor = Theme.WarningBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(20, 0, 0, 0),
        };

        // ListBox has no padding of its own, so hold it in a padded panel to keep text off the card's edge.
        var listHolder = new Panel { Dock = DockStyle.Fill, BackColor = Theme.CardBackground, Padding = new Padding(20, 8, 20, 8) };
        listHolder.Controls.Add(_checkList);

        card.Controls.Add(listHolder);
        card.Controls.Add(_checkHeader);
        return card;
    }

    private void BuildGrid(Panel card)
    {
        _grid = UiKit.CreateStyledGrid();
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ArticleName", HeaderText = "Article_Name", DataPropertyName = nameof(ReferenceRow.ArticleName), FillWeight = 17, MinimumWidth = 140 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", DataPropertyName = nameof(ReferenceRow.Status), FillWeight = 9 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Variant", HeaderText = "Variant", DataPropertyName = nameof(ReferenceRow.Variant), FillWeight = 21, MinimumWidth = 170 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Format", HeaderText = "Description format", DataPropertyName = nameof(ReferenceRow.Format), FillWeight = 31 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Comments", HeaderText = "Comments", DataPropertyName = nameof(ReferenceRow.Comments), FillWeight = 31 });

        // Disabled rows are greyed so Enabled ones stand out when viewing All.
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not ReferenceRow row || e.CellStyle is null)
                return;
            if (!row.Enabled)
                e.CellStyle.ForeColor = Theme.TextDisabled;
            else if (_grid.Columns[e.ColumnIndex].Name == "Status")
                e.CellStyle.ForeColor = Theme.SuccessText;
        };

        var toolbar = new Panel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(16, 10, 16, 8) };

        _countLabel = new Label
        {
            Dock = DockStyle.Right,
            Width = 120,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
        };

        _statusFilter = UiKit.CreateStyledCombo();
        _statusFilter.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading)
                ApplyFilters();
        };
        var statusField = UiKit.CreateFieldBox(_statusFilter);
        statusField.Dock = DockStyle.Left;
        statusField.Width = 200;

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
            TextAlign = ContentAlignment.MiddleCenter,
            Font = Theme.BaseBold,
            ForeColor = Theme.Navy,
        };

        toolbar.Controls.Add(searchField);
        toolbar.Controls.Add(_countLabel);
        toolbar.Controls.Add(searchLabel);
        toolbar.Controls.Add(statusField);

        card.Controls.Add(_grid);
        card.Controls.Add(toolbar);
        card.Controls.Add(UiKit.CreateCardHeader("Article Names"));
    }

    private void ApplyFilters()
    {
        var search = _searchBox.Text.Trim();
        var rows = _rows
            .Where(r => _statusFilter.SelectedIndex switch { 0 => r.Enabled, 1 => !r.Enabled, _ => true })
            .Where(r => search.Length == 0
                        || r.ArticleName.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || r.Format.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || r.Comments.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();

        _grid.DataSource = null;
        _grid.DataSource = rows;
        _grid.ClearSelection();
        _countLabel.Text = $"{rows.Count} shown";
    }

    private sealed record ReferenceRow(string ArticleName, bool Enabled, string Variant, string Format, string Comments)
    {
        public string Status => Enabled ? "Enabled" : "Disabled";
    }
}
