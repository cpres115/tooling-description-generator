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

/// <summary>
/// A typical on/off switch: a pill-shaped track with a round knob that slides to the right (and turns navy) when on, with the
/// current state written beside it. It can be clicked anywhere on the switch or its text, reached with Tab and flipped with Space.
/// </summary>
internal sealed class ToggleSwitch : Control
{
    private const TextFormatFlags TextFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;

    private bool _checked;
    private bool _hover;
    private bool _pressed;
    private bool _spaceDown;
    private string _offText = "No";
    private string _onText = "Yes";

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.BaseBold;
        BackColor = Theme.CardBackground;
        AccessibleRole = AccessibleRole.CheckButton;
    }

    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value)
                return;
            _checked = value;
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The text shown beside the switch while it is off.</summary>
    public string OffText
    {
        get => _offText;
        set { _offText = value; FitToText(); }
    }

    /// <summary>The text shown beside the switch while it is on.</summary>
    public string OnText
    {
        get => _onText;
        set { _onText = value; FitToText(); }
    }

    private int S(int value) => (int)Math.Round(value * DeviceDpi / 96.0);

    private Rectangle TrackBounds => new(S(3), (Height - S(28)) / 2, S(52), S(28));

    /// <summary>Sizes the control to the switch plus the longer of its two texts, so only the visible part reacts to clicks.</summary>
    private void FitToText()
    {
        var widest = Math.Max(
            TextRenderer.MeasureText(_onText, Font, new Size(int.MaxValue, int.MaxValue), TextFlags).Width,
            TextRenderer.MeasureText(_offText, Font, new Size(int.MaxValue, int.MaxValue), TextFlags).Width);
        Size = new Size(S(3) + S(52) + S(12) + widest + S(12), S(34));
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FitToText();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        FitToText();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        FitToText();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        _pressed = true;
        Focus();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var wasPressed = _pressed;
        _pressed = false;
        Invalidate();
        if (e.Button == MouseButtons.Left && wasPressed && ClientRectangle.Contains(e.Location))
            Checked = !Checked;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            _spaceDown = true;
            _pressed = true;
            e.Handled = true;
            Invalidate();
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space && _spaceDown)
        {
            _spaceDown = false;
            _pressed = false;
            e.Handled = true;
            Checked = !Checked;
            Invalidate();
        }
        base.OnKeyUp(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { _spaceDown = false; _pressed = false; Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        var track = TrackBounds;
        var onColor = !Enabled ? Theme.BorderDisabled : _hover || _pressed ? Theme.NavyDark : Theme.Navy;
        var offColor = !Enabled ? Theme.BorderDisabled : _hover || _pressed ? ColorTranslator.FromHtml("#7F868E") : Theme.TextDisabled;

        using (var path = RoundedRectangle(track, track.Height / 2))
        using (var fill = new SolidBrush(_checked ? onColor : offColor))
            g.FillPath(fill, path);

        // The knob: white, with a faint shadow so it reads as sitting on top of the track.
        var margin = S(3);
        var diameter = track.Height - 2 * margin;
        var knobX = _checked ? track.Right - margin - diameter : track.Left + margin;
        // Pressing stretches the knob a little towards the side it is moving to, as most switches do.
        var stretch = _pressed ? S(3) : 0;
        var knob = new Rectangle(_checked ? knobX - stretch : knobX, track.Top + margin, diameter + stretch, diameter);
        using (var shadow = new SolidBrush(Color.FromArgb(50, 0, 0, 0)))
            g.FillEllipse(shadow, knob.X, knob.Y + 1, knob.Width, knob.Height);
        using (var white = new SolidBrush(Color.White))
            g.FillEllipse(white, knob);

        // A ring around the switch while it has the keyboard focus (so Tab shows where you are).
        if (Focused && ShowFocusCues)
        {
            var ring = Rectangle.Inflate(track, S(3), S(3));
            using var ringPath = RoundedRectangle(ring, ring.Height / 2);
            using var pen = new Pen(Color.FromArgb(150, Theme.Navy), 2f);
            g.DrawPath(pen, ringPath);
        }

        var textColor = !Enabled ? Theme.TextDisabled : _checked ? Theme.Navy : Theme.TextSecondary;
        var textBounds = new Rectangle(track.Right + S(12), 0, Math.Max(10, Width - track.Right - S(12)), Height);
        TextRenderer.DrawText(g, _checked ? _onText : _offText, Font, textBounds, textColor, TextFlags);
    }

    private static System.Drawing.Drawing2D.GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SwitchAccessibleObject(this);

    private sealed class SwitchAccessibleObject(ToggleSwitch owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.CheckButton;
        public override AccessibleStates State => base.State | (owner.Checked ? AccessibleStates.Checked : AccessibleStates.None);
        public override string DefaultAction => "Toggle";
        public override void DoDefaultAction() => owner.Checked = !owner.Checked;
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
