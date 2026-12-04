using System.Runtime.InteropServices;

namespace DescriptionGenerator.App;

/// <summary>
/// A label that wraps its text to the width of its parent. WinForms labels only wrap when given a
/// MaximumSize, and the right width changes whenever the window is resized, so this keeps it in step.
/// </summary>
internal sealed class WrapLabel : Label
{
    private Control? _hookedParent;

    public WrapLabel()
    {
        AutoSize = true;
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);

        if (_hookedParent is not null)
            _hookedParent.SizeChanged -= OnParentSizeChanged;
        _hookedParent = Parent;
        if (_hookedParent is not null)
            _hookedParent.SizeChanged += OnParentSizeChanged;

        FitToParent();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _hookedParent is not null)
            _hookedParent.SizeChanged -= OnParentSizeChanged;
        base.Dispose(disposing);
    }

    private void OnParentSizeChanged(object? sender, EventArgs e) => FitToParent();

    private void FitToParent()
    {
        if (Parent is null)
            return;

        var width = Parent.ClientSize.Width - Parent.Padding.Horizontal - Margin.Horizontal;
        if (width > 40 && MaximumSize.Width != width)
            MaximumSize = new Size(width, 0);
    }
}

/// <summary>
/// One example in a tinted block, with an optional smaller grey line beneath it. It measures its own wrapped text and
/// sets its own height, so it stays correct however the panels around it are laid out (nested auto-sizing panels did
/// not always regrow when a line wrapped, which cut the last line off).
/// </summary>
internal sealed class ExampleBlock : Control
{
    private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top;
    private readonly string _text;
    private readonly string? _meta;

    public ExampleBlock(string text, string? meta)
    {
        _text = text;
        _meta = meta;
        Dock = DockStyle.Top;
        BackColor = Theme.NavyTint;
        ForeColor = Theme.TextPrimary;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
    }

    private int PadX => UiKit.Px(this, 10);
    private int PadY => UiKit.Px(this, 8);
    private int MetaGap => UiKit.Px(this, 3);

    private Size Measure(string text, Font font)
        => TextRenderer.MeasureText(text, font, new Size(Math.Max(20, Width - 2 * PadX), int.MaxValue), Flags);

    private int WantedHeight()
    {
        var height = 2 * PadY + Measure(_text, Theme.Base).Height;
        if (_meta is not null)
            height += MetaGap + Measure(_meta, Theme.Small).Height;
        return height;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        var wanted = WantedHeight();
        if (Height != wanted)
            Height = wanted;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        var textHeight = Measure(_text, Theme.Base).Height;
        var width = Math.Max(20, Width - 2 * PadX);
        TextRenderer.DrawText(e.Graphics, _text, Theme.Base, new Rectangle(PadX, PadY, width, textHeight), Theme.TextPrimary, Flags);
        if (_meta is not null)
            TextRenderer.DrawText(e.Graphics, _meta, Theme.Small, new Rectangle(PadX, PadY + textHeight + MetaGap, width, Height), Theme.TextSecondary, Flags);
    }
}

/// <summary>A single-line label that cuts its text off with "..." when it does not fit, instead of wrapping onto a second line.</summary>
internal sealed class EllipsisLabel : Label
{
    private const TextFormatFlags Flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    public EllipsisLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, Flags);
    }
}

/// <summary>Shared, brand-styled building blocks used by every view (same look as the Tooling Part Number Generator).</summary>
internal static class UiKit
{
    /// <summary>Scales a pixel size designed for 96 DPI to the DPI the control is shown at (for controls created after the form was scaled).</summary>
    public static int Px(Control control, int value) => (int)Math.Round(value * control.DeviceDpi / 96.0);

    public static Panel CreateCard()
    {
        var card = new Panel { BackColor = Theme.CardBackground };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        return card;
    }

    /// <summary>Every card's title bar: a solid navy fill with white text.</summary>
    public static Label CreateCardHeader(string text) => new()
    {
        Text = text,
        Font = Theme.SectionHeader,
        ForeColor = Color.White,
        BackColor = Theme.Navy,
        Dock = DockStyle.Top,
        Height = 42,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(20, 0, 0, 0),
    };

    public static Label CreateFieldLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Theme.Navy,
        Font = Theme.BaseBold,
    };

    public static ComboBox CreateStyledCombo() => new()
    {
        Dock = DockStyle.Fill,
        DropDownStyle = ComboBoxStyle.DropDownList,
        FlatStyle = FlatStyle.Flat,
        Font = Theme.Base,
        Cursor = Cursors.Hand,
    };

    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int MK_LBUTTON = 0x0001;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// Wraps an input in a visible navy outline so it reads clearly as a distinct field. ComboBox/TextBox have no
    /// border-color property, so the outline is hand-painted on a wrapper panel (same technique CreateCard uses).
    /// The whole outlined area is clickable: the padding between the outline and the input is not part of the input
    /// itself, so a click there is handed on to it (text boxes get the caret where the click landed, drop-downs open).
    /// </summary>
    public static Panel CreateFieldBox(Control inner)
    {
        var box = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.CardBackground,
            Padding = new Padding(10, 5, 10, 5),
        };
        box.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Navy, 2);
            e.Graphics.DrawRectangle(pen, 1, 1, box.Width - 3, box.Height - 3);
        };
        box.Controls.Add(inner);

        if (inner is TextBox)
            box.Cursor = Cursors.IBeam;
        box.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                PassClickToTextInput(box, e.Location);
        };
        // A drop-down is opened on release so the button-up that finishes this click cannot close it again.
        box.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && box.ClientRectangle.Contains(e.Location))
                OpenDropDownInside(box);
        };
        return box;
    }

    /// <summary>
    /// Focuses the text box inside <paramref name="box"/> and places the caret as if the click had landed on the
    /// text box itself (a click left/right of the text lands at its start/end, above/below it on the nearest line).
    /// </summary>
    private static void PassClickToTextInput(Control box, Point clickInBox)
    {
        foreach (Control child in box.Controls)
        {
            if (child is not TextBoxBase text || !text.Visible || !text.Enabled || !text.TabStop)
                continue;

            text.Focus();
            var inText = text.PointToClient(box.PointToScreen(clickInBox));
            var x = Math.Clamp(inText.X, 1, Math.Max(1, text.ClientSize.Width - 2));
            var y = Math.Clamp(inText.Y, 1, Math.Max(1, text.ClientSize.Height - 2));
            var position = (IntPtr)((y << 16) | (x & 0xFFFF));
            SendMessage(text.Handle, WM_LBUTTONDOWN, (IntPtr)MK_LBUTTON, position);
            SendMessage(text.Handle, WM_LBUTTONUP, IntPtr.Zero, position);
            return;
        }
    }

    private static void OpenDropDownInside(Control box)
    {
        foreach (Control child in box.Controls)
        {
            if (child is ComboBox { Visible: true, Enabled: true } combo)
            {
                combo.Focus();
                combo.DroppedDown = true;
                return;
            }
        }
    }

    /// <summary>A borderless single-line text box sized to sit inside <see cref="CreateFieldBox"/>.</summary>
    public static TextBox CreateBorderlessTextBox() => new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = Theme.Base,
        BackColor = Theme.CardBackground,
    };

    /// <summary>Plain rectangular outlined button (no rounding: a rounded WinForms Region clips without anti-aliasing and looks jagged).</summary>
    public static Button CreatePrimaryButton(string text, int width = 190)
    {
        var button = new Button
        {
            Text = text,
            Width = width,
            Height = 44,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.CardBackground,
            ForeColor = Theme.BrandRed,
            Font = Theme.BaseBold,
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 8, 0, 8),
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 2;
        SetPrimaryEnabled(button, true);
        return button;
    }

    /// <summary>
    /// Enabled = red outline and text; disabled = clearly greyed out. A flat button's border keeps its own color when
    /// disabled, so it has to be swapped by hand or a "disabled" button would still look live.
    /// </summary>
    public static void SetPrimaryEnabled(Button button, bool enabled)
    {
        button.Enabled = enabled;
        button.Cursor = enabled ? Cursors.Hand : Cursors.Default;
        button.ForeColor = enabled ? Theme.BrandRed : Theme.TextDisabled;
        button.FlatAppearance.BorderColor = enabled ? Theme.BrandRed : Theme.BorderDisabled;
        button.FlatAppearance.MouseOverBackColor = enabled ? Theme.BrandRedTint : Theme.CardBackground;
        button.FlatAppearance.MouseDownBackColor = enabled ? Theme.BrandRedTint : Theme.CardBackground;
    }

    /// <summary>A small outlined navy button for secondary/utility actions.</summary>
    public static Button CreateSecondaryButton(string text, int width = 0)
    {
        var button = new Button
        {
            Text = text,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.CardBackground,
            ForeColor = Theme.Navy,
            Font = Theme.BaseBold,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        if (width > 0)
            button.Width = width;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = Theme.Navy;
        button.FlatAppearance.MouseOverBackColor = Theme.NavyTint;
        button.FlatAppearance.MouseDownBackColor = Theme.NavyTint;
        return button;
    }

    /// <summary>An outlined green "ghost" button for the Copy action inside the success banner.</summary>
    public static Button CreateCopyButton() => CreateGhostButton("Copy", Theme.SuccessText, Theme.SuccessBackground, Theme.SuccessBackgroundHover);

    public static Button CreateGhostButton(string text, Color foreground, Color background, Color hover)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            Font = Theme.BaseBold,
            ForeColor = foreground,
            BackColor = background,
            Cursor = Cursors.Hand,
            Padding = new Padding(14, 6, 14, 6),
            Margin = new Padding(0, 2, 0, 0),
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = foreground;
        button.FlatAppearance.MouseOverBackColor = hover;
        button.FlatAppearance.MouseDownBackColor = hover;
        return button;
    }

    /// <summary>
    /// A full-width colored message strip (success / warning / error) that grows with its wrapped text.
    /// Toggle the returned outer panel's Visible; it carries the gap below the strip, so hiding it removes that too.
    /// </summary>
    public static (Panel Panel, WrapLabel Label) CreateBanner(Color background, Color foreground, Font? font = null)
    {
        var label = new WrapLabel { Font = font ?? Theme.Base, ForeColor = foreground, BackColor = background };
        var inner = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = background,
            Padding = new Padding(16, 10, 16, 10),
        };
        inner.Controls.Add(label);

        var outer = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 0, 0, 12),
            Visible = false,
        };
        outer.Controls.Add(inner);
        return (outer, label);
    }

    public static DataGridView CreateStyledGrid()
    {
        var grid = new DataGridView
        {
            BackgroundColor = Theme.CardBackground,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            EnableHeadersVisualStyles = false,
            GridColor = Theme.Border,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoGenerateColumns = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            RowHeadersVisible = false,
            ColumnHeadersHeight = 42,
            Font = Theme.Base,
        };
        grid.RowTemplate.Height = 36;

        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.CardBackground,
            ForeColor = Theme.Navy,
            SelectionBackColor = Theme.CardBackground,
            SelectionForeColor = Theme.Navy,
            Font = Theme.BaseBold,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 0, 0),
        };
        // Column headers get a navy underline instead of a solid fill (drawn manually since
        // DataGridViewCellStyle can't express a border on just one edge).
        grid.CellPainting += (_, e) =>
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0)
                return;
            e.PaintBackground(e.CellBounds, true);
            e.PaintContent(e.CellBounds);
            using var pen = new Pen(Theme.Navy, 2);
            e.Graphics!.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);
            e.Handled = true;
        };

        var alternatingBackColor = ColorTranslator.FromHtml("#F4F5F6");
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Theme.CardBackground,
            ForeColor = Theme.TextPrimary,
            SelectionBackColor = Theme.CardBackground,
            SelectionForeColor = Theme.TextPrimary,
            Padding = new Padding(10, 6, 6, 6),
        };
        grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = alternatingBackColor,
            SelectionBackColor = alternatingBackColor,
            SelectionForeColor = Theme.TextPrimary,
        };

        // Selected rows get a red outline instead of a filled background (the cell styles above make selection
        // identical to normal, so this border is the only visible selection indicator).
        grid.RowPostPaint += (_, e) =>
        {
            if (!grid.Rows[e.RowIndex].Selected)
                return;
            using var pen = new Pen(Theme.BrandRed, 2);
            var rect = new Rectangle(e.RowBounds.X + 1, e.RowBounds.Y + 1, e.RowBounds.Width - 3, e.RowBounds.Height - 3);
            e.Graphics.DrawRectangle(pen, rect);
        };

        return grid;
    }

    /// <summary>
    /// Copies text to the Windows clipboard, retrying briefly: the clipboard is a shared single-owner resource that
    /// another program (e.g. a clipboard manager) can hold open for a moment. Returns false if it never freed up.
    /// </summary>
    public static bool TryCopyToClipboard(string text)
    {
        try
        {
            Clipboard.SetDataObject(text, copy: true, retryTimes: 10, retryDelay: 100);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
