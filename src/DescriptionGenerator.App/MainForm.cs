using DescriptionGenerator.Core;

namespace DescriptionGenerator.App;

public sealed class MainForm : Form
{
    private enum ActiveView { Generate, History, Articles }

    private readonly DescriptionService _service;

    private GenerateView _generateView = null!;
    private HistoryView _historyView = null!;
    private ArticlesView _articlesView = null!;
    private Button _navGenerateButton = null!;
    private Button _navHistoryButton = null!;
    private Button _navArticlesButton = null!;
    private ActiveView _active = ActiveView.Generate;

    public MainForm()
    {
        Text = "Fischer Connectors - Part Description Generator";
        // Taller than wide-ish on purpose: the build stage stacks a preview card above the entry boxes, so vertical
        // room is what keeps most variables visible without scrolling. OnLoad shrinks this if the screen is smaller.
        Width = 1100;
        Height = 800;
        MinimumSize = new Size(900, 660);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.AppBackground;
        Font = Theme.Base;

        // Fixed pixel sizes in this app are designed at 96 DPI; scale them when Windows display scaling is higher.
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);

        var resourceRoot = FindResourceRoot(AppContext.BaseDirectory);
        _service = new DescriptionService(
            articleListPath: Path.Combine(resourceRoot, "data", "article_names.xlsx"),
            engineersFilePath: Path.Combine(resourceRoot, "data", "engineers.txt"),
            // Unlike data/ (edited by users, so it stays one level up, at resourceRoot), the database is an
            // app-internal file users never need to see or touch - it lives next to the .exe itself, same as assets/.
            databaseFilePath: Path.Combine(AppContext.BaseDirectory, "DescriptionHistory.db"));

        ApplyIconIfPresent();
        BuildUi();
        NavigateTo(ActiveView.Generate);

        // Coming back to the window (e.g. after saving the workbook in Excel) picks up the latest list.
        Activated += (_, _) =>
        {
            if (_active == ActiveView.Generate)
                _generateView.RefreshData();
        };
    }

    /// <summary>
    /// By the time Load fires, the form's size has been scaled for the display's DPI. On a small or heavily scaled
    /// screen (e.g. 1080p laptop at 150%) the designed size can be larger than the usable desktop, which would push
    /// the Save button off-screen - so fit the window, and its minimum size, to the working area (screen minus taskbar).
    /// </summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        var workingArea = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, workingArea.Width), Math.Min(MinimumSize.Height, workingArea.Height));
        if (Width > workingArea.Width || Height > workingArea.Height)
        {
            Size = new Size(Math.Min(Width, workingArea.Width), Math.Min(Height, workingArea.Height));
            CenterToScreen();
        }
    }

    /// <summary>
    /// Locates the "data" folder starting at the .exe's own directory, then its parent. A plain local build has
    /// data/ right alongside the .exe; a published release keeps the .exe (and its many runtime DLLs) tucked in an
    /// "app" subfolder one level below data/, so users only see the launcher and data/ at the top.
    /// </summary>
    private static string FindResourceRoot(string exeDirectory)
    {
        var candidate = new DirectoryInfo(exeDirectory);
        for (var i = 0; candidate is not null && i < 2; i++)
        {
            if (Directory.Exists(Path.Combine(candidate.FullName, "data")))
                return candidate.FullName;
            candidate = candidate.Parent;
        }
        return exeDirectory;
    }

    private void ApplyIconIfPresent()
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "assets", "fischer.ico");
        if (!File.Exists(iconPath))
            return;

        try
        {
            Icon = new Icon(iconPath);
        }
        catch
        {
            // Corrupt/unreadable icon file - keep the default application icon.
        }
    }

    private void BuildUi()
    {
        // Docking claims edges in reverse of add order, so Fill goes first and the Top bars are added
        // bottom-most-first: content, then nav bar, then header.
        Controls.Add(BuildContentArea());
        Controls.Add(BuildNavBar());
        Controls.Add(BuildHeader());
    }

    private Panel BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Theme.AppBackground };

        var textX = 20;
        var logoPath = Path.Combine(AppContext.BaseDirectory, "assets", "logo-header.png");
        if (File.Exists(logoPath))
        {
            try
            {
                header.Controls.Add(new PictureBox
                {
                    Image = Image.FromFile(logoPath),
                    SizeMode = PictureBoxSizeMode.Zoom,
                    Location = new Point(20, 14),
                    Size = new Size(48, 48),
                });
                textX = 82;
            }
            catch
            {
                // Corrupt/unreadable image file - fall back to the text-only wordmark.
            }
        }

        header.Controls.Add(new Label
        {
            Text = "Fischer Connectors",
            Font = Theme.Wordmark,
            ForeColor = Theme.BrandRed,
            AutoSize = true,
            Location = new Point(textX, 12),
        });
        header.Controls.Add(new Label
        {
            Text = "Part Description Generator",
            Font = Theme.Tagline,
            ForeColor = Theme.TextSecondary,
            AutoSize = true,
            Location = new Point(textX, 43),
        });

        header.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 3, BackColor = Theme.BrandRed });
        return header;
    }

    private Panel BuildNavBar()
    {
        // Tall enough for the button plus the flow panel's top padding plus the button's own bottom margin,
        // with headroom - too short here previously clipped the bottom edge of the active button's border.
        var nav = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Theme.AppBackground };

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(20, 12, 0, 0),
        };

        _navGenerateButton = CreateNavButton("Generate Description");
        _navGenerateButton.Click += (_, _) => NavigateTo(ActiveView.Generate);

        _navHistoryButton = CreateNavButton("History");
        _navHistoryButton.Click += (_, _) => NavigateTo(ActiveView.History);

        _navArticlesButton = CreateNavButton("Article Names");
        _navArticlesButton.Click += (_, _) => NavigateTo(ActiveView.Articles);

        flow.Controls.Add(_navGenerateButton);
        flow.Controls.Add(_navHistoryButton);
        flow.Controls.Add(_navArticlesButton);
        nav.Controls.Add(flow);
        return nav;
    }

    /// <summary>
    /// An outlined, plain-rectangular nav button: the active one gets a red border and red text, the inactive one
    /// plain navy text with no border - and no fill either way, so it blends into the nav bar until hovered or active.
    /// </summary>
    private static Button CreateNavButton(string text)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.NavItem,
            Margin = new Padding(0, 0, 16, 10),
            Padding = new Padding(20, 10, 20, 10),
            Cursor = Cursors.Hand,
        };
        SetNavActive(button, active: false);
        return button;
    }

    private static void SetNavActive(Button button, bool active)
    {
        button.BackColor = Theme.AppBackground;
        button.ForeColor = active ? Theme.BrandRed : Theme.Navy;
        button.FlatAppearance.BorderSize = active ? 2 : 0;
        button.FlatAppearance.BorderColor = Theme.BrandRed;
        button.FlatAppearance.MouseOverBackColor = active ? Theme.BrandRedTint : Theme.NavyTint;
        button.FlatAppearance.MouseDownBackColor = active ? Theme.BrandRedTint : Theme.NavyTint;
    }

    private Panel BuildContentArea()
    {
        var content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.AppBackground, Padding = new Padding(20) };

        _generateView = new GenerateView(_service);
        _historyView = new HistoryView(_service);
        _articlesView = new ArticlesView(_service);

        content.Controls.Add(_articlesView);
        content.Controls.Add(_historyView);
        content.Controls.Add(_generateView);
        return content;
    }

    private void NavigateTo(ActiveView view)
    {
        _active = view;
        _generateView.Visible = view == ActiveView.Generate;
        _historyView.Visible = view == ActiveView.History;
        _articlesView.Visible = view == ActiveView.Articles;

        SetNavActive(_navGenerateButton, view == ActiveView.Generate);
        SetNavActive(_navHistoryButton, view == ActiveView.History);
        SetNavActive(_navArticlesButton, view == ActiveView.Articles);

        switch (view)
        {
            case ActiveView.Generate:
                _generateView.RefreshData();
                break;
            case ActiveView.History:
                _historyView.RefreshFromDatabase();
                break;
            case ActiveView.Articles:
                _articlesView.RefreshFromCatalog();
                break;
        }
    }
}
