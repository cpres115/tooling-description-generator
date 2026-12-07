using DescriptionGenerator.Core;

namespace DescriptionGenerator.App;

/// <summary>
/// The "Generate Description" tab. Two stages share one panel:
/// 1) pick the Article_Name and your name, then Next;
/// 2) fill in the variables (or use Override Text) with a live preview, then Save and Copy Description.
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
    private Label _lengthWarning = null!;
    private Panel _formatPickerPanel = null!;
    private ComboBox _formatPicker = null!;
    private Panel _variablesHost = null!;
    private Panel _examplesHost = null!;
    private CheckBox _overrideCheck = null!;
    private readonly ToolTip _toolTip = new();
    private Button _backButton = null!;
    private Button _saveButton = null!;
    private Panel _resultBannerOuter = null!;
    private Label _resultLabel = null!;
    private Button _copyButton = null!;

    private DescriptionDraft? _draft;
    private string _engineer = string.Empty;
    private string? _savedText;
    private bool _suppressEvents;
    private bool _focusFirstWhenPickerCloses;
    private readonly List<Control> _variableInputs = [];
    private static readonly Font InvalidPreviewFont = new(Theme.Preview, FontStyle.Underline);
    private const int MaxHistoryExamples = 100;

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

        // Tab order follows the screen: preview card (Override Text), the entry boxes, then Save and Back. Dock=Top/Bottom
        // stacking reverses the order controls are added in, so the order is spelled out instead of left to the add order.
        previewCard.TabIndex = 0;
        body.TabIndex = 1;
        resultBanner.TabIndex = 2;
        actionBar.TabIndex = 3;
        variablesCard.TabIndex = 0;
        examplesCard.TabIndex = 1;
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

        // Row 1: the live Art_Name_Compl. The read-only preview and the Override Text editor share one cell.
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
        // The outline turns red while Override Text is on, so it is obvious the field is now free text.
        _previewField.Paint += (_, e) =>
        {
            if (_draft is not { IsOverride: true })
                return;
            using var pen = new Pen(Theme.BrandRed, 2);
            e.Graphics.DrawRectangle(pen, 1, 1, _previewField.Width - 3, _previewField.Height - 3);
        };

        // Row 2: the format string (so the full structure is always visible) and a character count.
        _formatLine = new EllipsisLabel { Dock = DockStyle.Fill, Font = Theme.Small, ForeColor = Theme.TextSecondary };
        _countLabel = new Label { AutoSize = true, Font = Theme.SmallBold, ForeColor = Theme.TextSecondary, Anchor = AnchorStyles.Right };
        _toolTip.SetToolTip(_countLabel, "The number of characters in Article_Name + a space + Art_Name_Compl.");
        _toolTip.SetToolTip(_formatLine, "The format for this Article_Name. [OPT. X] marks an optional variable.");
        _lengthWarning = new Label
        {
            AutoSize = true,
            Font = Theme.SmallBold,
            ForeColor = Theme.WarningText,
            BackColor = Theme.WarningBackground,
            Padding = new Padding(UiKit.Px(this, 8), UiKit.Px(this, 2), UiKit.Px(this, 8), UiKit.Px(this, 2)),
            Margin = new Padding(0, 0, UiKit.Px(this, 14), 0),
            Anchor = AnchorStyles.Right,
            Visible = false,
        };
        var formatRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
        formatRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        formatRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        formatRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        formatRow.Controls.Add(_formatLine, 0, 0);
        formatRow.Controls.Add(_lengthWarning, 1, 0);
        formatRow.Controls.Add(_countLabel, 2, 0);

        layout.Controls.Add(UiKit.CreateFieldLabel("ARTICLE_NAME"), 0, 0);
        layout.Controls.Add(identityRow, 1, 0);
        layout.Controls.Add(BuildComplLabelCell(), 0, 1);
        layout.Controls.Add(_previewField, 1, 1);
        layout.Controls.Add(UiKit.CreateFieldLabel("FORMAT"), 0, 2);
        layout.Controls.Add(formatRow, 1, 2);

        card.Controls.Add(layout);
        card.Controls.Add(UiKit.CreateCardHeader("Description Preview"));
        return card;
    }

    /// <summary>The ART_NAME_COMPL caption with the Override Text switch directly beneath it, next to the field it changes.</summary>
    private Panel BuildComplLabelCell()
    {
        var cell = new Panel { Dock = DockStyle.Fill };

        var caption = UiKit.CreateFieldLabel("ART_NAME_COMPL");
        caption.Dock = DockStyle.Top;
        caption.Height = UiKit.Px(this, 30);

        _overrideCheck = new CheckBox
        {
            Text = "Override Text",
            AutoSize = true,
            Font = Theme.BaseBold,
            ForeColor = Theme.Navy,
            Dock = DockStyle.Top,
            Cursor = Cursors.Hand,
            Padding = new Padding(2, 0, 0, 0),
        };
        _overrideCheck.CheckedChanged += (_, _) => OnOverrideToggled();
        _toolTip.SetToolTip(_overrideCheck, "Turn on to type the Art_Name_Compl yourself instead of using the entry boxes.");

        // Dock=Top stacks in reverse add order: the checkbox is added first so the caption ends up above it.
        cell.Controls.Add(_overrideCheck);
        cell.Controls.Add(caption);
        return cell;
    }

    private Panel BuildVariablesCard()
    {
        var card = UiKit.CreateCard();

        _variablesHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 20, 6) };

        _formatPickerPanel = new Panel { Dock = DockStyle.Top, Height = 92, Visible = false, Padding = new Padding(20, 12, 20, 0) };
        _formatPicker = UiKit.CreateStyledCombo();
        _formatPicker.SelectedIndexChanged += (_, _) => OnFormatPicked();
        _formatPicker.DropDownClosed += (_, _) =>
        {
            // Choosing with the arrow keys changes the selection while the list is still open; the Enter that closes the
            // list must not land in the first entry box, so focus moves there only once the list has closed.
            if (!_focusFirstWhenPickerCloses)
                return;
            _focusFirstWhenPickerCloses = false;
            BeginInvoke(FocusFirstInput);
        };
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
        _formatPickerPanel.TabIndex = 0;
        _variablesHost.TabIndex = 1;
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

        _saveButton = UiKit.CreatePrimaryButton("Save and Copy Description", 290);
        _saveButton.Margin = new Padding(16, 6, 0, 6);
        _saveButton.Click += (_, _) => OnSaveClicked();
        UiKit.SetPrimaryEnabled(_saveButton, false);

        bar.Controls.Add(_backButton, 0, 0);
        bar.Controls.Add(_saveButton, 2, 0);

        // After the last entry box, Tab lands on Save and Copy (the usual next step), then on Back.
        _saveButton.TabIndex = 0;
        _backButton.TabIndex = 1;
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
        if (_formatPicker.DroppedDown)
            _focusFirstWhenPickerCloses = true;
        else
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
        _variableInputs.Clear();

        var rows = new List<Control>();
        if (_draft.OverrideIsMandatory)
        {
            rows.Add(Spaced(MessageLabel("No description format has been defined for this Article_Name yet. " +
                                         "Override Text has been turned on so you can type the description yourself.")));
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

        // Dock=Top stacks in reverse add order, so add last-to-first to display first-to-last - and give each row its
        // TabIndex explicitly, because the add order would otherwise make Tab walk the rows from the bottom up.
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            rows[i].TabIndex = i;
            _variablesHost.Controls.Add(rows[i]);
        }

        _variablesHost.Enabled = !_draft.IsOverride;
        _variablesHost.ResumeLayout(performLayout: true);
        _variablesHost.AutoScrollPosition = new Point(0, 0);
    }

    private Control CreateVariableRow(VariableSpec variable)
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
            Text = variable.IsToggle
                ? "Yes / No"
                : (variable.IsOptional ? "Optional" : "Required") + (variable.IsNumeric ? " - number" : variable.IsDropdown ? " - pick one" : string.Empty),
            Dock = DockStyle.Right,
            AutoSize = false,
            Width = UiKit.Px(this, variable.IsNumeric || variable.IsDropdown ? 150 : 80),
            TextAlign = ContentAlignment.MiddleRight,
            Font = Theme.SmallBold,
            ForeColor = variable.IsOptional ? Theme.TextSecondary : Theme.BrandRed,
        };
        header.Controls.Add(name);
        header.Controls.Add(tag);

        // The line under the entry box: the variable's help text, or - while a number field holds something that is not
        // a number - what to fix. It reuses one label so the row does not jump around while typing.
        var help = _draft!.Article.GetVariableDescription(variable.Name);
        var note = new WrapLabel
        {
            Dock = DockStyle.Top,
            Font = Theme.Small,
            Padding = new Padding(0, UiKit.Px(this, 5), 0, 0),
        };
        void RefreshNote()
        {
            var problem = _draft!.GetProblem(variable);
            note.Text = problem ?? help ?? string.Empty;
            note.ForeColor = problem is null ? Theme.TextSecondary : Theme.BrandRed;
            note.Font = problem is null ? Theme.Small : Theme.SmallBold;
            note.Visible = note.Text.Length > 0;
        }
        RefreshNote();

        // A Yes/No variable is an on/off switch and a Dropdown variable a list of ready-made entries, instead of a text box
        // (Dock=Top stacks in reverse add order: note, entry, header).
        if (variable.IsToggle || variable.IsDropdown)
        {
            row.Controls.Add(note);
            row.Controls.Add(variable.IsToggle ? CreateToggleEntry(variable) : CreateDropdownEntry(variable, RefreshNote));
            row.Controls.Add(header);
            return row;
        }

        var box = UiKit.CreateBorderlessTextBox();
        box.Text = _draft.GetValue(variable.Name);
        box.TextChanged += (_, _) =>
        {
            if (_suppressEvents || _draft is null)
                return;

            // Everything is typed in capitals.
            var upper = TextCasing.ToUpper(box.Text);
            if (upper != box.Text)
                ReplaceTextKeepingCaret(box, upper);

            _draft.SetValue(variable.Name, box.Text);
            RefreshNote();
            UpdatePreview();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            FocusNextInput(box);
        };
        _variableInputs.Add(box);

        var field = UiKit.CreateFieldBox(box);
        field.Padding = new Padding(10, UiKit.Px(this, 9), 10, 0);
        box.TabIndex = 0;
        field.TabIndex = 0;

        Control entry;
        if (variable.IsNumeric && variable.HasUnits)
        {
            // Number on the left, unit drop-down on the right - each in its own outlined field.
            var unitBox = UiKit.CreateStyledCombo();
            foreach (var unit in variable.Units)
                unitBox.Items.Add(unit);
            var chosen = _draft.GetUnit(variable);
            unitBox.SelectedIndex = chosen is null ? 0 : Math.Max(0, variable.Units.ToList().IndexOf(chosen));
            unitBox.SelectedIndexChanged += (_, _) =>
            {
                if (_suppressEvents || _draft is null || unitBox.SelectedItem is not UnitOption unit)
                    return;
                _draft.SetUnit(variable.Name, unit);
                UpdatePreview();
            };
            unitBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter || unitBox.DroppedDown)
                    return;
                e.SuppressKeyPress = true;
                FocusNextInput(unitBox);
            };
            _variableInputs.Add(unitBox);
            unitBox.TabIndex = 0;

            var unitField = UiKit.CreateFieldBox(unitBox);
            unitField.Dock = DockStyle.Right;
            unitField.Width = UiKit.Px(this, 210);
            unitField.Padding = new Padding(10, UiKit.Px(this, 5), 10, UiKit.Px(this, 5));
            unitField.TabIndex = 1;

            var gap = new Panel { Dock = DockStyle.Right, Width = UiKit.Px(this, 12) };

            var pair = new Panel { Dock = DockStyle.Top, Height = UiKit.Px(this, 40) };
            field.Dock = DockStyle.Fill;
            // Fill first, then the Right-docked pieces from the inside out (the last one added sits at the edge).
            pair.Controls.Add(field);
            pair.Controls.Add(gap);
            pair.Controls.Add(unitField);
            entry = pair;
        }
        else
        {
            field.Dock = DockStyle.Top;
            field.Height = UiKit.Px(this, 40);
            entry = field;
        }

        // Dock=Top stacks in reverse add order: added last-to-first, so it reads header, entry, note.
        row.Controls.Add(note);
        row.Controls.Add(entry);
        row.Controls.Add(header);
        return row;
    }

    /// <summary>
    /// A toggle variable's entry: an on/off switch that reads "No" or "Yes - adds CUS". A click or Space flips it, and Enter
    /// moves on like in the entry boxes.
    /// </summary>
    private Control CreateToggleEntry(VariableSpec variable)
    {
        var toggle = new ToggleSwitch
        {
            OffText = "No",
            OnText = variable.YesText.Length > 0 ? $"Yes - adds {variable.YesText}" : "Yes",
            Checked = _draft!.GetToggle(variable.Name),
            Location = new Point(0, UiKit.Px(this, 3)),
            AccessibleName = variable.Name,
            TabIndex = 0,
        };
        toggle.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents || _draft is null)
                return;
            _draft.SetToggle(variable.Name, toggle.Checked);
            UpdatePreview();
        };
        toggle.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            FocusNextInput(toggle);
        };
        _variableInputs.Add(toggle);

        var holder = new Panel { Dock = DockStyle.Top, Height = UiKit.Px(this, 40) };
        holder.Controls.Add(toggle);
        return holder;
    }

    /// <summary>
    /// A Dropdown variable's entry: a list of the entries from the Lists sheet. The first line is a prompt ("Select..." for a
    /// required variable, "(none)" for an optional one): it is what an unpicked variable shows, adds nothing to the
    /// description, and lets an optional pick be cleared again. Only listed entries can be chosen.
    /// </summary>
    private Control CreateDropdownEntry(VariableSpec variable, Action refreshNote)
    {
        var combo = UiKit.CreateStyledCombo();
        combo.Items.Add(variable.IsOptional ? "(none)" : "Select...");
        foreach (var choice in variable.Choices)
            combo.Items.Add(choice);

        // The box shows each entry's name; what goes into the description is the text the entry writes (Inches -> "(in)").
        var current = DescriptionTemplate.Clean(_draft!.GetValue(variable.Name));
        var picked = variable.Choices.FirstOrDefault(c => string.Equals(c.Display, current, StringComparison.OrdinalIgnoreCase));
        combo.SelectedIndex = picked is null ? 0 : combo.Items.IndexOf(picked);
        if (picked is null && current.Length > 0)
            _draft.SetValue(variable.Name, string.Empty); // a pick remembered from another variant's list is not on this one

        combo.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents || _draft is null)
                return;
            _draft.SetValue(variable.Name, combo.SelectedItem is ListChoice choice ? choice.Display : string.Empty);
            refreshNote();
            UpdatePreview();
        };
        combo.KeyDown += (_, e) =>
        {
            // Enter on an open list just closes it; on a closed one it moves on like in the other entry boxes.
            if (e.KeyCode != Keys.Enter || combo.DroppedDown)
                return;
            e.SuppressKeyPress = true;
            FocusNextInput(combo);
        };
        _variableInputs.Add(combo);
        combo.TabIndex = 0;

        var field = UiKit.CreateFieldBox(combo);
        field.Dock = DockStyle.Top;
        field.Height = UiKit.Px(this, 40);
        field.Padding = new Padding(10, UiKit.Px(this, 5), 10, UiKit.Px(this, 5));
        field.TabIndex = 0;
        return field;
    }

    /// <summary>
    /// Fills the Examples card: the examples written in the article list, then - as descriptions get saved - what
    /// engineers have already saved for this Article_Name (newest first), so a new description can follow an existing one.
    /// </summary>
    private void RebuildExamples(bool keepScroll = false)
    {
        if (_draft is null)
            return;

        var scrolledTo = keepScroll ? -_examplesHost.AutoScrollPosition.Y : 0;

        _examplesHost.SuspendLayout();
        foreach (Control old in _examplesHost.Controls)
            old.Dispose();
        _examplesHost.Controls.Clear();

        var examples = _draft.Format is { } chosen
            ? chosen.Examples
            : _draft.AvailableFormats.SelectMany(f => f.Examples).ToList();

        HistoryExamples saved;
        string? historyError = null;
        try
        {
            saved = _service.GetExamples(_draft, MaxHistoryExamples);
        }
        catch (Exception ex)
        {
            saved = HistoryExamples.None;
            historyError = ex.Message;
        }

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

        if (examples.Count > 0)
        {
            rows.Add(Spaced(SectionTitle("From the article list"), gap: 6));
            foreach (var example in examples)
                rows.Add(Spaced(new ExampleBlock(example, meta: null), gap: 8));
        }

        if (historyError is not null)
        {
            rows.Add(Spaced(SectionTitle("Saved so far"), gap: 6));
            rows.Add(Spaced(MessageLabel("The saved descriptions could not be read from the history database: " + historyError)));
        }
        else if (saved.Entries.Count > 0)
        {
            var scope = _draft.Format is { VariantLabel.Length: > 0 } variant ? $"{_draft.Article.Name} - {variant.VariantLabel}" : _draft.Article.Name;
            rows.Add(Spaced(SectionTitle($"Saved so far for {scope}"), gap: 2));
            var count = saved.TotalDistinct > saved.Entries.Count
                ? $"Showing the newest {saved.Entries.Count} of {saved.TotalDistinct} different descriptions."
                : saved.TotalDistinct == 1 ? "1 description." : $"{saved.TotalDistinct} different descriptions.";
            rows.Add(Spaced(new WrapLabel { Text = count, Font = Theme.Small, ForeColor = Theme.TextSecondary }, gap: 6));
            foreach (var entry in saved.Entries)
                rows.Add(Spaced(new ExampleBlock($"{entry.ArticleName} {entry.Description}", HistoryMeta(entry)), gap: 8));
        }

        if (examples.Count == 0 && saved.Entries.Count == 0 && historyError is null)
            rows.Add(Spaced(MessageLabel("No examples yet. Descriptions saved for this Article_Name will appear here.")));

        // Dock=Top stacks in reverse add order, so add last-to-first to display first-to-last.
        for (var i = rows.Count - 1; i >= 0; i--)
        {
            rows[i].TabIndex = i;
            _examplesHost.Controls.Add(rows[i]);
        }

        _examplesHost.ResumeLayout(performLayout: true);
        _examplesHost.AutoScrollPosition = new Point(0, scrolledTo);
    }

    private static string HistoryMeta(DescriptionEntry entry)
    {
        var parts = new List<string>();
        if (entry.EngineerName.Length > 0)
            parts.Add(entry.EngineerName);
        parts.Add(entry.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd"));
        if (entry.IsOverride)
            parts.Add("custom text");
        return string.Join("  \u00B7  ", parts);
    }

    private static WrapLabel SectionTitle(string text) => new()
    {
        Text = text,
        Font = Theme.BaseBold,
        ForeColor = Theme.Navy,
        Dock = DockStyle.Top,
    };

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
        else if (_variableInputs.Count > 0)
            _variableInputs[0].Focus();
        else if (_formatPickerPanel.Visible)
            _formatPicker.Focus();
    }

    /// <summary>Enter in an entry box moves to the next one (like Tab); after the last it goes to Save and Copy if that is available.</summary>
    private void FocusNextInput(Control current)
    {
        var index = _variableInputs.IndexOf(current);
        if (index >= 0 && index + 1 < _variableInputs.Count)
            _variableInputs[index + 1].Focus();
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

        if (overriding)
        {
            _formatLine.Text = "Override Text is on: type the description directly above. The entry boxes are switched off.";
        }
        else
        {
            RenderPreview(_draft.Render());
            _formatLine.Text = _draft.Format?.DisplayFormat ?? string.Empty;
        }

        // The count is for the whole string - Article_Name + a space + the description - and is flagged when it gets long.
        var length = _draft.FullStringLength;
        var tooLong = _draft.FullStringIsTooLong;
        _countLabel.Text = "Full string: " + (length == 1 ? "1 character" : $"{length} characters");
        _countLabel.ForeColor = tooLong ? Theme.BrandRed : Theme.TextSecondary;
        _lengthWarning.Text = $"Over {DescriptionDraft.FullStringWarningLength} characters";
        _toolTip.SetToolTip(_lengthWarning, $"The full string (Article_Name + a space + Art_Name_Compl) is over {DescriptionDraft.FullStringWarningLength} characters.");
        _lengthWarning.Visible = tooLong;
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

    /// <summary>Required-but-empty variables show as their red [NAME]; typed values are navy; a number that is not a number is red and underlined; fixed text is plain.</summary>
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
                    SpanKind.Missing or SpanKind.Invalid => Theme.BrandRed,
                    _ => Theme.TextPrimary,
                };
                AppendPreview(span.Text, color, span.Kind == SpanKind.Invalid ? InvalidPreviewFont : Theme.Preview);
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

    // ---- Override Text -----------------------------------------------------------------------------------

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

        // The draft capitalizes what was just typed or pasted (but leaves units the app inserted alone); show that in the box.
        if (_overrideBox.Text != _draft.OverrideText)
            ReplaceTextKeepingCaret(_overrideBox, _draft.OverrideText);
        UpdatePreview();
    }

    /// <summary>Changes a text box's text without disturbing the caret or triggering the change handlers again.</summary>
    private void ReplaceTextKeepingCaret(TextBox box, string text)
    {
        var caret = Math.Min(box.SelectionStart, text.Length);
        var wasSuppressed = _suppressEvents;
        _suppressEvents = true;
        try
        {
            box.Text = text;
        }
        finally
        {
            _suppressEvents = wasSuppressed;
        }
        box.SelectionStart = caret;
        box.SelectionLength = 0;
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
        RebuildExamples(keepScroll: true); // the description just saved now shows up under "Saved so far"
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
