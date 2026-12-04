using DescriptionGenerator.Core;

namespace DescriptionGenerator.App;

/// <summary>
/// The "Generate Description" tab. Two stages share one panel:
/// 1) pick the Article_Name and your name, then Next;
/// 2) fill in the variables (or use Master Override) with a live preview, then Save and Copy Description.
/// </summary>
internal sealed class GenerateView : Panel
{
    private const string ArticlePlaceholder = "Select an Article_Name...";
    private const string EngineerPlaceholder = "Select your name...";
    private const string FormatPlaceholder = "Select a format...";

    private readonly DescriptionService _service;

    // ---- stage 1: select -----------------------------------------------------------------------------
    private Panel _selectStage = null!;
    private ComboBox _articleCombo = null!;
    private ComboBox _engineerCombo = null!;
    private Button _nextButton = null!;
    private Label _statusLabel = null!;
    private Panel _errorBannerPanel = null!;
    private WrapLabel _errorBannerLabel = null!;
    private Panel _warningBannerPanel = null!;
    private WrapLabel _warningBannerLabel = null!;

    // ---- stage 2: build ------------------------------------------------------------------------------
    private Panel _buildStage = null!;
    private Label _articleValue = null!;
    private Label _engineerValue = null!;
    private Panel _previewField = null!;
    private RichTextBox _previewBox = null!;
    private TextBox _overrideBox = null!;
    private Label _formatLine = null!;
    private Label _countLabel = null!;
    private Panel _formatPickerPanel = null!;
    private ComboBox _formatPicker = null!;
    private Panel _variablesHost = null!;
    private Panel _examplesHost = null!;
    private CheckBox _overrideCheck = null!;
    private Button _backButton = null!;
    private Button _saveButton = null!;
    private Panel _resultBannerOuter = null!;
    private Label _resultLabel = null!;
    private Button _copyButton = null!;

    private DescriptionDraft? _draft;
    private string _engineer = string.Empty;
    private string? _savedText;
    private bool _suppressEvents;
    private readonly List<TextBox> _variableBoxes = [];

    public GenerateView(DescriptionService service)
    {
        _service = service;
        Dock = DockStyle.Fill;

        _selectStage = BuildSelectStage();
        _buildStage = BuildBuildStage();
        Controls.Add(_buildStage);
        Controls.Add(_selectStage);

        PopulateDropdowns();
        UpdateStatus();
        ShowSelectStage();
    }

    /// <summary>True while the engineer is on the second screen with a description in progress.</summary>
    public bool IsBuilding => _draft is not null;

    /// <summary>
    /// Re-reads the data files if they changed since they were last read, then refreshes the dropdowns. Never
    /// disturbs a description that is being built - the new data is picked up at the next "Back"/"New Description".
    /// </summary>
    public void RefreshData(bool force = false)
    {
        if (_draft is not null)
            return;

        var outcome = _service.Reload(force);
        if (outcome != ReloadOutcome.Unchanged)
            PopulateDropdowns();
        UpdateStatus();
    }

    // =====================================================================================================
    // Stage 1: Article_Name + Engineer Name
    // =====================================================================================================

    private Panel BuildSelectStage()
    {
        var stage = new Panel { Dock = DockStyle.Fill };

        // Below the form: data-problem banners, then a status line with a Reload button.
        var strip = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };

        var statusRow = new Panel { Dock = DockStyle.Top, Height = 44 };
        var reloadButton = UiKit.CreateSecondaryButton("Reload list", 130);
        reloadButton.Dock = DockStyle.Right;
        reloadButton.Click += (_, _) => RefreshData(force: true);
        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
        };
        statusRow.Controls.Add(_statusLabel);
        statusRow.Controls.Add(reloadButton);

        (_warningBannerPanel, _warningBannerLabel) = UiKit.CreateBanner(Theme.WarningBackground, Theme.WarningText);
        (_errorBannerPanel, _errorBannerLabel) = UiKit.CreateBanner(Theme.ErrorBackground, Theme.ErrorText, Theme.BaseBold);

        // Dock=Top stacks in reverse add order: the last one added ends up on top.
        strip.Controls.Add(statusRow);
        strip.Controls.Add(_warningBannerPanel);
        strip.Controls.Add(_errorBannerPanel);

        var formCard = UiKit.CreateCard();
        formCard.Dock = DockStyle.Top;
        formCard.Height = 290;
        formCard.Controls.Add(BuildSelectForm());
        formCard.Controls.Add(UiKit.CreateCardHeader("New Part Description"));

        var gap = new Panel { Dock = DockStyle.Top, Height = 16 };

        stage.Controls.Add(strip);
        stage.Controls.Add(gap);
        stage.Controls.Add(formCard);
        return stage;
    }

    private TableLayoutPanel BuildSelectForm()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            Padding = new Padding(20, 16, 20, 16),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _articleCombo = UiKit.CreateStyledCombo();
        _engineerCombo = UiKit.CreateStyledCombo();
        _articleCombo.SelectedIndexChanged += (_, _) => UpdateNextEnabled();
        _engineerCombo.SelectedIndexChanged += (_, _) => UpdateNextEnabled();

        _nextButton = UiKit.CreatePrimaryButton("Next", 190);
        _nextButton.Click += (_, _) => OnNextClicked();

        var hint = new WrapLabel
        {
            Text = "Choose the Article_Name (the same classification you pick in Windchill) and your name, then click Next to build the description.",
            ForeColor = Theme.TextSecondary,
            Font = Theme.Small,
            Margin = new Padding(0, 6, 0, 0),
        };

        layout.Controls.Add(UiKit.CreateFieldLabel("Article_Name"), 0, 0);
        layout.Controls.Add(UiKit.CreateFieldBox(_articleCombo), 1, 0);
        layout.Controls.Add(UiKit.CreateFieldLabel("Engineer Name"), 0, 1);
        layout.Controls.Add(UiKit.CreateFieldBox(_engineerCombo), 1, 1);
        layout.Controls.Add(_nextButton, 1, 2);
        layout.Controls.Add(hint, 1, 3);
        return layout;
    }

    /// <summary>Refills both dropdowns from the loaded data, keeping the current choices when they still exist.</summary>
    private void PopulateDropdowns()
    {
        var previousArticle = (_articleCombo.SelectedItem as ArticleName)?.Name;
        var previousEngineer = _engineerCombo.SelectedIndex > 0 ? _engineerCombo.SelectedItem as string : null;

        _suppressEvents = true;
        try
        {
            _articleCombo.BeginUpdate();
            _articleCombo.Items.Clear();
            _articleCombo.Items.Add(ArticlePlaceholder);
            foreach (var article in _service.Catalog.EnabledArticles)
                _articleCombo.Items.Add(article);
            var articleIndex = previousArticle is null ? 0 : _articleCombo.Items.Cast<object>().ToList()
                .FindIndex(i => i is ArticleName a && string.Equals(a.Name, previousArticle, StringComparison.OrdinalIgnoreCase));
            _articleCombo.SelectedIndex = Math.Max(articleIndex, 0);
            _articleCombo.EndUpdate();

            _engineerCombo.BeginUpdate();
            _engineerCombo.Items.Clear();
            _engineerCombo.Items.Add(EngineerPlaceholder);
            foreach (var engineer in _service.Engineers)
                _engineerCombo.Items.Add(engineer);
            var engineerIndex = previousEngineer is null ? 0 : _engineerCombo.Items.Cast<object>().ToList().IndexOf(previousEngineer);
            _engineerCombo.SelectedIndex = Math.Max(engineerIndex, 0);
            _engineerCombo.EndUpdate();
        }
        finally
        {
            _suppressEvents = false;
        }
        UpdateNextEnabled();
    }

    private void UpdateNextEnabled()
    {
        if (_suppressEvents)
            return;
        UiKit.SetPrimaryEnabled(_nextButton, _articleCombo.SelectedItem is ArticleName && _engineerCombo.SelectedIndex > 0);
    }

    private void UpdateStatus()
    {
        var catalog = _service.Catalog;

        if (_service.LoadError is { } error)
        {
            var fallback = catalog.Articles.Count > 0 ? "\n\nStill showing the last copy that loaded successfully." : string.Empty;
            _errorBannerLabel.Text = "The data files could not be read.\n\n" + error + fallback;
            _errorBannerPanel.Visible = true;
        }
        else
        {
            _errorBannerPanel.Visible = false;
        }

        if (catalog.Issues.Count > 0 && _service.LoadError is null)
        {
            _warningBannerLabel.Text = $"{catalog.Issues.Count} problem{(catalog.Issues.Count == 1 ? " was" : "s were")} found in the article list. " +
                                       "Open the Article Names tab to see the data check.";
            _warningBannerPanel.Visible = true;
        }
        else
        {
            _warningBannerPanel.Visible = false;
        }

        _statusLabel.Text = catalog.Articles.Count == 0
            ? "No article list loaded."
            : $"{catalog.EnabledArticles.Count} Article_Names available. List last saved {catalog.FileLastWriteUtc.ToLocalTime():yyyy-MM-dd HH:mm}; " +
              $"checked {_service.LastLoadedLocal:HH:mm}.";
    }

    private void OnNextClicked()
    {
        if (_articleCombo.SelectedItem is not ArticleName article || _engineerCombo.SelectedItem is not string engineer || _engineerCombo.SelectedIndex <= 0)
            return;
        BeginDescription(article, engineer);
    }

    private void ShowSelectStage()
    {
        _draft = null;
        _savedText = null;
        _buildStage.Visible = false;
        _selectStage.Visible = true;
        UpdateNextEnabled();
    }

    // =====================================================================================================
    // Stage 2: build the description
    // =====================================================================================================

    private Panel BuildBuildStage()
    {
        var stage = new Panel { Dock = DockStyle.Fill, Visible = false };

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        var variablesCard = BuildVariablesCard();
        variablesCard.Dock = DockStyle.Fill;
        variablesCard.Margin = new Padding(0, 0, 8, 0);
        var examplesCard = BuildExamplesCard();
        examplesCard.Dock = DockStyle.Fill;
        examplesCard.Margin = new Padding(8, 0, 0, 0);
        body.Controls.Add(variablesCard, 0, 0);
        body.Controls.Add(examplesCard, 1, 0);

        var bottomGap = new Panel { Dock = DockStyle.Bottom, Height = 12 };
        var actionBar = BuildActionBar();
        var resultBanner = BuildResultBanner();
        var topGap = new Panel { Dock = DockStyle.Top, Height = 12 };
        var previewCard = BuildPreviewCard();

        // Fill first, then Bottom bars (innermost first), then Top bars (bottom-most first).
        stage.Controls.Add(body);
        stage.Controls.Add(bottomGap);
        stage.Controls.Add(actionBar);
        stage.Controls.Add(resultBanner);
        stage.Controls.Add(topGap);
        stage.Controls.Add(previewCard);
        return stage;
    }

    private Panel BuildPreviewCard()
    {
        var card = UiKit.CreateCard();
        card.Dock = DockStyle.Top;
        card.Height = 204;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(20, 8, 20, 8),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        // Row 0: Article_Name (left) and engineer (right).
        _articleValue = new Label { AutoSize = true, Font = Theme.SectionHeader, ForeColor = Theme.Navy, Anchor = AnchorStyles.Left };
        var engineerCaption = new Label { Text = "ENGINEER", AutoSize = true, Font = Theme.SmallBold, ForeColor = Theme.TextSecondary, Anchor = AnchorStyles.Right, Margin = new Padding(0, 0, 8, 0) };
        _engineerValue = new Label { AutoSize = true, Font = Theme.BaseBold, ForeColor = Theme.TextPrimary, Anchor = AnchorStyles.Right };
        var identityRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
        identityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        identityRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        identityRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        identityRow.Controls.Add(_articleValue, 0, 0);
        identityRow.Controls.Add(engineerCaption, 1, 0);
        identityRow.Controls.Add(_engineerValue, 2, 0);

        // Row 1: the live Art_Name_Compl. The read-only preview and the Master Override editor share one cell.
        _previewBox = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = RichTextBoxScrollBars.None,
            BackColor = Theme.CardBackground,
            TabStop = false,
            Cursor = Cursors.Default,
            DetectUrls = false,
            Font = Theme.Preview,
        };
        _overrideBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            AcceptsReturn = false,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.CardBackground,
            Font = Theme.Preview,
            ScrollBars = ScrollBars.None,
            Visible = false,
        };
        _overrideBox.TextChanged += (_, _) => OnOverrideTextChanged();
        _overrideBox.KeyPress += (_, e) =>
        {
            if (e.KeyChar is '\r' or '\n')
                e.Handled = true; // a description is one line; Enter must not insert a break
        };
        _previewField = UiKit.CreateFieldBox(_previewBox);
        _previewField.Padding = new Padding(12, 8, 12, 6);
        _previewField.Controls.Add(_overrideBox);
        // The outline turns red while Master Override is on, so it is obvious the field is now free text.
        _previewField.Paint += (_, e) =>
        {
            if (_draft is not { IsOverride: true })
                return;
            using var pen = new Pen(Theme.BrandRed, 2);
            e.Graphics.DrawRectangle(pen, 1, 1, _previewField.Width - 3, _previewField.Height - 3);
        };

        // Row 2: the format string (so the full structure is always visible) and a character count.
        _formatLine = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Small, ForeColor = Theme.TextSecondary, AutoEllipsis = true };
        _countLabel = new Label { AutoSize = true, Font = Theme.SmallBold, ForeColor = Theme.TextSecondary, Anchor = AnchorStyles.Right };
        var formatRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        formatRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        formatRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        formatRow.Controls.Add(_formatLine, 0, 0);
        formatRow.Controls.Add(_countLabel, 1, 0);

        layout.Controls.Add(UiKit.CreateFieldLabel("ARTICLE_NAME"), 0, 0);
        layout.Controls.Add(identityRow, 1, 0);
        layout.Controls.Add(UiKit.CreateFieldLabel("ART_NAME_COMPL"), 0, 1);
        layout.Controls.Add(_previewField, 1, 1);
        layout.Controls.Add(UiKit.CreateFieldLabel("FORMAT"), 0, 2);
        layout.Controls.Add(formatRow, 1, 2);

        card.Controls.Add(layout);
        card.Controls.Add(UiKit.CreateCardHeader("Description Preview"));
        return card;
    }

    private Panel BuildVariablesCard()
    {
        var card = UiKit.CreateCard();

        _variablesHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 20, 6) };

        _formatPickerPanel = new Panel { Dock = DockStyle.Top, Height = 92, Visible = false, Padding = new Padding(20, 12, 20, 0) };
        _formatPicker = UiKit.CreateStyledCombo();
        _formatPicker.SelectedIndexChanged += (_, _) => OnFormatPicked();
        var pickerField = UiKit.CreateFieldBox(_formatPicker);
        pickerField.Dock = DockStyle.Bottom;
        pickerField.Height = 46;
        var pickerLabel = new Label
        {
            Text = "Select the format that applies",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.BaseBold,
            ForeColor = Theme.Navy,
        };
        _formatPickerPanel.Controls.Add(pickerLabel);
        _formatPickerPanel.Controls.Add(pickerField);

        card.Controls.Add(_variablesHost);
        card.Controls.Add(_formatPickerPanel);
        card.Controls.Add(UiKit.CreateCardHeader("Description Variables"));
        return card;
    }

    private Panel BuildExamplesCard()
    {
        var card = UiKit.CreateCard();
        _examplesHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 20, 6) };
        card.Controls.Add(_examplesHost);
        card.Controls.Add(UiKit.CreateCardHeader("Examples"));
        return card;
    }

    private Panel BuildActionBar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 56, ColumnCount = 3, RowCount = 1 };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _backButton = UiKit.CreateSecondaryButton("Back", 120);
        _backButton.Height = 44;
        _backButton.Margin = new Padding(0, 6, 16, 6);
        _backButton.Click += (_, _) => OnBackClicked();

        _overrideCheck = new CheckBox
        {
            Text = "Master override - enter a custom description",
            AutoSize = true,
            Font = Theme.BaseBold,
            ForeColor = Theme.Navy,
            Anchor = AnchorStyles.Left,
            Cursor = Cursors.Hand,
        };
        _overrideCheck.CheckedChanged += (_, _) => OnOverrideToggled();

        _saveButton = UiKit.CreatePrimaryButton("Save and Copy Description", 290);
        _saveButton.Margin = new Padding(16, 6, 0, 6);
        _saveButton.Click += (_, _) => OnSaveClicked();
        UiKit.SetPrimaryEnabled(_saveButton, false);

        bar.Controls.Add(_backButton, 0, 0);
        bar.Controls.Add(_overrideCheck, 1, 0);
        bar.Controls.Add(_saveButton, 2, 0);
        return bar;
    }

    private Panel BuildResultBanner()
    {
        var outer = new Panel { Dock = DockStyle.Top, Height = 62, Padding = new Padding(0, 0, 0, 12), Visible = false };
        var inner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SuccessBackground, Padding = new Padding(16, 4, 16, 4) };

        _resultLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.ResultBanner,
            ForeColor = Theme.SuccessText,
            AutoEllipsis = true,
        };
        _copyButton = UiKit.CreateCopyButton();
        _copyButton.Dock = DockStyle.Right;
        _copyButton.Click += (_, _) => OnCopyAgainClicked();

        inner.Controls.Add(_resultLabel);
        inner.Controls.Add(_copyButton);
        outer.Controls.Add(inner);
        _resultBannerOuter = outer;
        return outer;
    }

    // ---- entering the build stage ----------------------------------------------------------------------

    private void BeginDescription(ArticleName article, string engineer)
    {
        _draft = new DescriptionDraft(article);
        _engineer = engineer;
        _savedText = null;

        _suppressEvents = true;
        try
        {
            _articleValue.Text = article.Name;
            _engineerValue.Text = engineer;
            _overrideBox.Text = string.Empty;

            _overrideCheck.Checked = _draft.IsOverride;
            _overrideCheck.Enabled = !_draft.OverrideIsMandatory;

            _formatPicker.Items.Clear();
            if (_draft.NeedsFormatChoice)
            {
                _formatPicker.Items.Add(FormatPlaceholder);
                foreach (var format in _draft.AvailableFormats)
                    _formatPicker.Items.Add(format);
                _formatPicker.SelectedIndex = 0;
            }
            _formatPickerPanel.Visible = _draft.NeedsFormatChoice;
        }
        finally
        {
            _suppressEvents = false;
        }

        _selectStage.Visible = false;
        _buildStage.Visible = true;

        RebuildVariableRows();
        RebuildExamples();
        UpdatePreview();
        FocusFirstInput();
    }

    private void OnFormatPicked()
    {
        if (_suppressEvents || _draft is null)
            return;

        _draft.SelectFormat(_formatPicker.SelectedItem as DescriptionFormat);
        RebuildVariableRows();
        RebuildExamples();
        UpdatePreview();
        FocusFirstInput();
    }

    private void RebuildVariableRows()
    {
        if (_draft is null)
            return;

        _variablesHost.SuspendLayout();
        foreach (Control old in _variablesHost.Controls)
            old.Dispose();
        _variablesHost.Controls.Clear();
        _variableBoxes.Clear();

        var rows = new List<Control>();
        if (_draft.OverrideIsMandatory)
        {
            rows.Add(Spaced(MessageLabel("No description format has been defined for this Article_Name yet. " +
                                         "Master override has been turned on so you can type the description yourself.")));
        }
        else if (_draft.Variables.Count == 0)
        {
            rows.Add(Spaced(MessageLabel("Select a format above to see its entry boxes.")));
        }
        else
        {
            foreach (var variable in _draft.Variables)
                rows.Add(CreateVariableRow(variable));
        }

        // Dock=Top stacks in reverse add order, so add last-to-first to display first-to-last.
        for (var i = rows.Count - 1; i >= 0; i--)
            _variablesHost.Controls.Add(rows[i]);

        _variablesHost.Enabled = !_draft.IsOverride;
        _variablesHost.ResumeLayout(performLayout: true);
        _variablesHost.AutoScrollPosition = new Point(0, 0);
    }

    private Control CreateVariableRow(TemplateVariable variable)
    {
        var row = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 0, 0, UiKit.Px(this, 12)),
        };

        var header = new Panel { Dock = DockStyle.Top, Height = UiKit.Px(this, 26) };
        var name = new Label
        {
            Text = variable.Name,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.BaseBold,
            ForeColor = Theme.Navy,
            AutoEllipsis = true,
        };
        var tag = new Label
        {
            Text = variable.IsOptional ? "Optional" : "Required",
            Dock = DockStyle.Right,
            AutoSize = false,
            Width = UiKit.Px(this, 80),
            TextAlign = ContentAlignment.MiddleRight,
            Font = Theme.SmallBold,
            ForeColor = variable.IsOptional ? Theme.TextSecondary : Theme.BrandRed,
        };
        header.Controls.Add(name);
        header.Controls.Add(tag);

        var box = UiKit.CreateBorderlessTextBox();
        box.Text = _draft!.GetValue(variable.Name);
        box.TextChanged += (_, _) =>
        {
            if (_suppressEvents || _draft is null)
                return;
            _draft.SetValue(variable.Name, box.Text);
            UpdatePreview();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            FocusNextInput(box);
        };
        _variableBoxes.Add(box);

        var field = UiKit.CreateFieldBox(box);
        field.Dock = DockStyle.Top;
        field.Height = UiKit.Px(this, 40);
        field.Padding = new Padding(10, UiKit.Px(this, 9), 10, 0);

        row.Controls.Add(field);
        row.Controls.Add(header);

        var help = _draft.Article.GetVariableDescription(variable.Name);
        if (help is not null)
        {
            var helpLabel = new WrapLabel
            {
                Text = help,
                Dock = DockStyle.Top,
                Font = Theme.Small,
                ForeColor = Theme.TextSecondary,
                Padding = new Padding(0, UiKit.Px(this, 5), 0, 0),
            };
            // Added first so it sits below the entry box (reverse stacking).
            row.Controls.Add(helpLabel);
            row.Controls.SetChildIndex(helpLabel, 0);
        }
        return row;
    }

    private void RebuildExamples()
    {
        if (_draft is null)
            return;

        _examplesHost.SuspendLayout();
        foreach (Control old in _examplesHost.Controls)
            old.Dispose();
        _examplesHost.Controls.Clear();

        var examples = _draft.Format is { } chosen
            ? chosen.Examples
            : _draft.AvailableFormats.SelectMany(f => f.Examples).ToList();

        var rows = new List<Control>
        {
            Spaced(new WrapLabel
            {
                Text = "Shown as ARTICLE_NAME + ART_NAME_COMPL. Only the text after the Article_Name belongs in the Windchill Art_Name_Compl field.",
                Font = Theme.Small,
                ForeColor = Theme.TextSecondary,
                Dock = DockStyle.Top,
            }),
        };

        if (examples.Count == 0)
        {
            rows.Add(Spaced(MessageLabel("No examples have been added for this Article_Name yet.")));
        }
        else
        {
            foreach (var example in examples)
            {
                rows.Add(Spaced(new WrapLabel
                {
                    Text = example,
                    Font = Theme.Base,
                    ForeColor = Theme.TextPrimary,
                    BackColor = Theme.NavyTint,
                    Padding = new Padding(10, 8, 10, 8),
                    Dock = DockStyle.Top,
                }, gap: 8));
            }
        }

        for (var i = rows.Count - 1; i >= 0; i--)
            _examplesHost.Controls.Add(rows[i]);

        _examplesHost.ResumeLayout(performLayout: true);
        _examplesHost.AutoScrollPosition = new Point(0, 0);
    }

    private static WrapLabel MessageLabel(string text) => new()
    {
        Text = text,
        Font = Theme.Base,
        ForeColor = Theme.TextSecondary,
        Dock = DockStyle.Top,
    };

    /// <summary>Wraps a control so it stacks (Dock=Top) with a gap below it.</summary>
    private Panel Spaced(Control control, int gap = 12)
    {
        var wrapper = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 0, 0, UiKit.Px(this, gap)),
        };
        control.Dock = DockStyle.Top;
        wrapper.Controls.Add(control);
        return wrapper;
    }

    private void FocusFirstInput()
    {
        if (_draft is null)
            return;
        if (_draft.IsOverride)
            _overrideBox.Focus();
        else if (_variableBoxes.Count > 0)
            _variableBoxes[0].Focus();
        else if (_formatPickerPanel.Visible)
            _formatPicker.Focus();
    }

    private void FocusNextInput(TextBox current)
    {
        var index = _variableBoxes.IndexOf(current);
        if (index >= 0 && index + 1 < _variableBoxes.Count)
            _variableBoxes[index + 1].Focus();
        else if (_saveButton.Enabled)
            _saveButton.Focus();
    }

    // ---- live preview / state ---------------------------------------------------------------------------

    private void UpdatePreview()
    {
        if (_draft is null)
            return;

        var overriding = _draft.IsOverride;
        _previewBox.Visible = !overriding;
        _overrideBox.Visible = overriding;

        int length;
        if (overriding)
        {
            length = DescriptionTemplate.Clean(_draft.OverrideText).Length;
            _formatLine.Text = "Master override is on: type the description directly above. The entry boxes are switched off.";
        }
        else
        {
            var spans = _draft.Render();
            RenderPreview(spans);
            length = DescriptionTemplate.Clean(DescriptionTemplate.Flatten(spans.Where(s => s.Kind != SpanKind.Missing))).Length;
            _formatLine.Text = _draft.Format?.FormatText ?? string.Empty;
        }
        _countLabel.Text = length == 1 ? "1 character" : $"{length} characters";
        _previewField.Invalidate();

        // Once saved, Save and Copy stays off (and the green banner stays up) until something actually changes.
        var unchangedSinceSave = _savedText is not null && _draft.CanSave && _draft.FinalText == _savedText;
        UiKit.SetPrimaryEnabled(_saveButton, _draft.CanSave && !unchangedSinceSave);
        _resultBannerOuter.Visible = unchangedSinceSave;
        _backButton.Text = unchangedSinceSave ? "New Description" : "Back";
        _backButton.Width = unchangedSinceSave ? 190 : 120;
        if (!unchangedSinceSave)
            _savedText = null;
    }

    /// <summary>Required-but-empty variables show as their red [NAME]; typed values are navy; fixed text is plain.</summary>
    private void RenderPreview(IReadOnlyList<DescriptionSpan> spans)
    {
        _previewBox.SuspendLayout();
        _previewBox.Clear();

        if (_draft?.Format is null)
        {
            AppendPreview("Select a format below to start.", Theme.TextDisabled, Theme.Base);
        }
        else if (spans.Count == 0)
        {
            AppendPreview("Fill in the entry boxes to build the description.", Theme.TextDisabled, Theme.Base);
        }
        else
        {
            foreach (var span in spans)
            {
                var color = span.Kind switch
                {
                    SpanKind.Value => Theme.Navy,
                    SpanKind.Missing => Theme.BrandRed,
                    _ => Theme.TextPrimary,
                };
                AppendPreview(span.Text, color, Theme.Preview);
            }
        }

        _previewBox.SelectionStart = 0;
        _previewBox.SelectionLength = 0;
        _previewBox.ResumeLayout();
    }

    private void AppendPreview(string text, Color color, Font font)
    {
        _previewBox.SelectionStart = _previewBox.TextLength;
        _previewBox.SelectionLength = 0;
        _previewBox.SelectionColor = color;
        _previewBox.SelectionFont = font;
        _previewBox.AppendText(text);
    }

    // ---- Master Override ---------------------------------------------------------------------------------

    private void OnOverrideToggled()
    {
        if (_suppressEvents || _draft is null)
            return;

        _draft.SetOverride(_overrideCheck.Checked);

        _suppressEvents = true;
        try
        {
            _overrideBox.Text = _draft.OverrideText;
        }
        finally
        {
            _suppressEvents = false;
        }

        _variablesHost.Enabled = !_draft.IsOverride;
        UpdatePreview();

        if (_draft.IsOverride)
        {
            _overrideBox.Focus();
            _overrideBox.SelectionStart = _overrideBox.TextLength;
        }
    }

    private void OnOverrideTextChanged()
    {
        if (_suppressEvents || _draft is null)
            return;

        _draft.OverrideText = _overrideBox.Text;
        UpdatePreview();
    }

    // ---- Back / Save and Copy -------------------------------------------------------------------------------

    private void OnBackClicked()
    {
        if (_draft is { HasInput: true } && _savedText is null)
        {
            var answer = MessageBox.Show(
                "Go back and discard the description you have started?",
                "Discard description?",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
                return;
        }

        ShowSelectStage();
        RefreshData();
        _articleCombo.Focus();
    }

    private void OnSaveClicked()
    {
        if (_draft is not { CanSave: true })
            return;

        DescriptionEntry entry;
        try
        {
            entry = _service.Save(_draft, _engineer);
        }
        catch (Exception ex)
        {
            // Nothing is copied when the save fails, so the clipboard and History can never disagree.
            MessageBox.Show(
                $"The description could not be saved to the history database, so it was not copied.\n\n{ex.Message}\n\nPlease try again.",
                "Save failed",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        _savedText = entry.Description;
        var copied = UiKit.TryCopyToClipboard(entry.Description);
        ShowSavedBanner(entry.Description, copied);
        UpdatePreview();
    }

    private void ShowSavedBanner(string text, bool copied)
    {
        _resultLabel.Text = copied
            ? $"Saved to History and copied to the clipboard:  {text}"
            : "Saved to History, but the clipboard was busy. Click Copy to try again.";
        _resultLabel.ForeColor = copied ? Theme.SuccessText : Theme.WarningText;
        _copyButton.Text = "Copy";
        _copyButton.Enabled = true;
        _resultBannerOuter.Visible = true;
    }

    private void OnCopyAgainClicked()
    {
        if (_savedText is null)
            return;

        if (UiKit.TryCopyToClipboard(_savedText))
        {
            ShowSavedBanner(_savedText, copied: true);
            _copyButton.Text = "Copied!";
            _copyButton.Enabled = false;
            var timer = new System.Windows.Forms.Timer { Interval = 1200 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                timer.Dispose();
                _copyButton.Text = "Copy";
                _copyButton.Enabled = true;
            };
            timer.Start();
        }
        else
        {
            MessageBox.Show("Could not copy to the clipboard. Please try again.", "Copy failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
