using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DesktopMonitor;

/// <summary>Base per i controlli disegnati a mano: doppio buffer e ridisegno al cambio di quadrante.</summary>
public abstract class ThemedControl : Control
{
    protected ThemedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Theme.Changed += OnThemeChanged;
    }

    protected virtual void OnThemeChanged() => Invalidate();

    protected override void Dispose(bool disposing)
    {
        if (disposing) Theme.Changed -= OnThemeChanged;
        base.Dispose(disposing);
    }

    protected Color ParentBack => Parent?.BackColor ?? Theme.P.Bg;
}

public enum ButtonKind { Primary, Secondary, Ghost, Danger }

public class ModernButton : ThemedControl, IButtonControl
{
    private bool _hover, _down, _default;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ButtonKind Kind { get; set; } = ButtonKind.Secondary;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Glyph { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DialogResult DialogResult { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AutoWidth { get; set; } = true;

    public ModernButton(string text, ButtonKind kind = ButtonKind.Secondary, string? glyph = null)
    {
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.ButtonFont;
        Kind = kind;
        Glyph = glyph;
        Height = 36;
        Margin = new Padding(0, 0, 8, 8);
        Text = text;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (AutoWidth)
        {
            int w = TextRenderer.MeasureText(Text, Font).Width + 30 + (Glyph != null ? 22 : 0);
            Width = Math.Max(w, Height);
        }
        Invalidate();
    }

    public void NotifyDefault(bool value) { _default = value; Invalidate(); }
    public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) PerformClick();
        base.OnKeyUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Hq(g);
        g.Clear(ParentBack);
        var p = Theme.P;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

        Color fill, border, fore;
        switch (Kind)
        {
            case ButtonKind.Primary:
                fill = _down ? Theme.Mix(p.Lume, Color.Black, 0.18f) : _hover ? Theme.Mix(p.Lume, Color.White, 0.25f) : p.Lume;
                border = fill;
                fore = Theme.Mix(p.Dial, Color.Black, 0.5f);
                break;
            case ButtonKind.Danger:
                fill = _hover ? Theme.A(Theme.Danger, 40) : Color.Transparent;
                border = _hover ? Theme.Danger : p.Border;
                fore = _hover ? Theme.Mix(Theme.Danger, Color.White, 0.3f) : p.Muted;
                break;
            case ButtonKind.Ghost:
                fill = _down ? p.Surface2 : _hover ? Theme.Mix(ParentBack, p.Surface2, 0.7f) : Color.Transparent;
                border = Color.Transparent;
                fore = _hover ? p.Text : p.Muted;
                break;
            default:
                fill = _down ? Theme.Mix(p.Surface2, Color.Black, 0.2f) : _hover ? Theme.Mix(p.Surface2, p.Steel, 0.08f) : p.Surface2;
                border = _hover ? Theme.Mix(p.Border, p.Steel, 0.35f) : p.Border;
                fore = p.Text;
                break;
        }
        if (!Enabled)
        {
            fill = Kind == ButtonKind.Primary ? Theme.A(p.LumeDim, 70) : Theme.A(p.Surface2, 120);
            border = Theme.A(p.Border, 120);
            fore = Theme.A(p.Muted, 140);
        }

        using (var path = Theme.Round(r, 8))
        {
            if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            if (border.A > 0) using (var pen = new Pen(border)) g.DrawPath(pen, path);
        }
        if (Focused && ShowFocusCues || (_default && Kind != ButtonKind.Primary))
        {
            using var fp = new Pen(Theme.A(p.Lume, 160), 1.5f);
            using var fpath = Theme.Round(RectangleF.Inflate(r, -2.5f, -2.5f), 6);
            g.DrawPath(fp, fpath);
        }

        var textSize = TextRenderer.MeasureText(Text, Font);
        float total = textSize.Width + (Glyph != null ? 22 : 0);
        float x = (Width - total) / 2f;
        using var fb = new SolidBrush(fore);
        if (Glyph != null)
        {
            var gs = g.MeasureString(Glyph, Theme.Icon);
            g.DrawString(Glyph, Theme.Icon, fb, x - 2, (Height - gs.Height) / 2f + 1);
            x += 22;
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle((int)x, 0, textSize.Width + 4, Height), fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
    }
}

/// <summary>Selettore a segmenti (sostituisce i radio button).</summary>
public class Segmented : ThemedControl
{
    private int _selected, _hover = -1;
    private readonly string[] _items;
    public event EventHandler? SelectedIndexChanged;

    public Segmented(params string[] items)
    {
        _items = items;
        Height = 38;
        Cursor = Cursors.Hand;
        Font = Theme.ButtonFont;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            if (value == _selected) return;
            _selected = value;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private RectangleF Seg(int i)
    {
        float w = (Width - 8f) / _items.Length;
        return new RectangleF(4 + i * w, 4, w, Height - 8);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Enumerable.Range(0, _items.Length).FirstOrDefault(i => Seg(i).Contains(e.Location), -1);
        if (h != _hover) { _hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        int i = Enumerable.Range(0, _items.Length).FirstOrDefault(k => Seg(k).Contains(e.Location), -1);
        if (i >= 0) SelectedIndex = i;
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left && _selected > 0) SelectedIndex--;
        if (e.KeyCode == Keys.Right && _selected < _items.Length - 1) SelectedIndex++;
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Hq(g);
        g.Clear(ParentBack);
        var p = Theme.P;
        var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Theme.Round(outer, 10))
        using (var b = new SolidBrush(p.Surface2))
        using (var pen = new Pen(Focused ? Theme.A(p.Lume, 120) : p.Border))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        for (int i = 0; i < _items.Length; i++)
        {
            var r = Seg(i);
            bool sel = i == _selected;
            if (sel || i == _hover)
            {
                using var path = Theme.Round(r, 7);
                using var b = new SolidBrush(sel ? p.Dial : Theme.Mix(p.Surface2, p.Steel, 0.06f));
                g.FillPath(b, path);
                if (sel)
                {
                    using var pen = new Pen(Theme.A(p.Lume, 150));
                    g.DrawPath(pen, path);
                }
            }
            TextRenderer.DrawText(g, _items[i], Font, Rectangle.Round(r), sel ? p.Lume : (i == _hover ? p.Text : p.Muted),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}

/// <summary>Campo di testo arrotondato, con bordo "lume" quando ha il focus.</summary>
public class InputField : Panel
{
    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None, Dock = DockStyle.Fill };
    private readonly bool _numeric;

    public InputField(string placeholder = "", bool numeric = false, Font? font = null)
    {
        _numeric = numeric;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Box.Font = font ?? Theme.Body;
        Box.PlaceholderText = placeholder;
        int h = Box.PreferredHeight;
        Height = h + 20;
        Padding = new Padding(12, 10, 12, 0);
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Box.MouseEnter += (_, _) => Invalidate();
        if (numeric)
        {
            Box.TextAlign = HorizontalAlignment.Center;
            Box.KeyPress += (_, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
        }
        Click += (_, _) => Box.Focus();
        Theme.Changed += ApplyTheme;
        ApplyTheme();
    }

    public int? IntValue => int.TryParse(Box.Text, out var v) ? v : null;

    public void ApplyTheme()
    {
        Box.BackColor = Theme.P.Surface2;
        Box.ForeColor = Theme.P.Text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Hq(g);
        g.Clear(Parent?.BackColor ?? Theme.P.Bg);
        var p = Theme.P;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.Round(r, 8);
        using var b = new SolidBrush(Enabled ? p.Surface2 : Theme.Mix(p.Surface2, p.Bg, 0.5f));
        g.FillPath(b, path);
        Color border = Box.Focused ? p.Lume : p.Border;
        using var pen = new Pen(border, Box.Focused ? 1.4f : 1f);
        g.DrawPath(pen, path);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Theme.Changed -= ApplyTheme;
        base.Dispose(disposing);
    }
}

/// <summary>Elenco connessioni disegnato a mano: nome, computer, modalità; barra "lume" sulla selezionata.</summary>
public class ConnectionList : ListBox
{
    private int _hover = -1;

    public ConnectionList()
    {
        DrawMode = DrawMode.OwnerDrawVariable;
        ItemHeight = 58;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Theme.Changed += ApplyTheme;
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        BackColor = Theme.P.Surface;
        ForeColor = Theme.P.Text;
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.SetWindowTheme(Handle, "DarkMode_Explorer", null); // barra di scorrimento scura
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = IndexFromPoint(e.Location);
        if (i != _hover)
        {
            int old = _hover;
            _hover = i;
            if (old >= 0 && old < Items.Count) Invalidate(GetItemRectangle(old));
            if (i >= 0) Invalidate(GetItemRectangle(i));
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hover >= 0 && _hover < Items.Count) Invalidate(GetItemRectangle(_hover));
        _hover = -1;
        base.OnMouseLeave(e);
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        using var b = new SolidBrush(BackColor);
        pevent.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.P;
        using (var bg = new SolidBrush(p.Surface)) g.FillRectangle(bg, e.Bounds);
        if (e.Index < 0 || e.Index >= Items.Count) return;
        Theme.Hq(g);

        bool sel = (e.State & DrawItemState.Selected) != 0;
        bool hover = e.Index == _hover;
        if (Items[e.Index] is string header)
        {
            using var line = new Pen(p.Border);
            g.DrawLine(line, e.Bounds.X + 4, e.Bounds.Y + 10, e.Bounds.Right - 6, e.Bounds.Y + 10);
            Theme.DrawTracked(g, header.ToUpperInvariant(), Theme.LabelBold, p.Muted, e.Bounds.X + 4, e.Bounds.Y + 18, 1.6f);
            return;
        }
        if (Items[e.Index] is FoundHost fh)
        {
            DrawFound(g, e.Bounds, fh, sel, hover, p);
            return;
        }
        var c = (RdpConnection)Items[e.Index];
        var r = new RectangleF(e.Bounds.X + 2, e.Bounds.Y + 3, e.Bounds.Width - 6, e.Bounds.Height - 6);

        if (sel || hover)
        {
            using var path = Theme.Round(r, 9);
            using var b = new SolidBrush(sel ? p.Surface2 : Theme.Mix(p.Surface, p.Surface2, 0.55f));
            g.FillPath(b, path);
            if (sel)
            {
                using var pen = new Pen(p.Border);
                g.DrawPath(pen, path);
                using var bar = Theme.Round(new RectangleF(r.X + 5, r.Y + 12, 3.5f, r.Height - 24), 1.7f);
                using var lb = new SolidBrush(p.Lume);
                g.FillPath(lb, bar);
            }
        }

        // tag a destra: modalità monitor
        string tag = c.Mode switch
        {
            MonitorMode.All => "TUTTI",
            MonitorMode.Window => c.WindowFullScreen ? "1 MONITOR" : "FINESTRA",
            _ => c.Monitors.Count == 1 ? "1 MONITOR" : $"{c.Monitors.Count} MONITOR",
        };
        var tagSize = TextRenderer.MeasureText(tag, Theme.LabelBold);
        var tagRect = new RectangleF(r.Right - tagSize.Width - 14, r.Y + (r.Height - 20) / 2, tagSize.Width + 6, 20);
        using (var tp = Theme.Round(tagRect, 5))
        using (var tb = new SolidBrush(sel ? Theme.A(p.Lume, 28) : Theme.A(p.Steel, 14)))
            g.FillPath(tb, tp);
        TextRenderer.DrawText(g, tag, Theme.LabelBold, Rectangle.Round(tagRect), sel ? p.Lume : p.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        float tx = r.X + 18;
        int textW = (int)(tagRect.X - tx - 6);
        TextRenderer.DrawText(g, c.Name, Theme.ItemTitle, new Rectangle((int)tx, (int)r.Y + 8, textW, 22), p.Text,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        string sub = string.IsNullOrWhiteSpace(c.Host) ? "computer non impostato" : c.Host;
        TextRenderer.DrawText(g, sub, Theme.Small, new Rectangle((int)tx, (int)r.Y + 30, textW, 18), p.Muted,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    protected override void OnMeasureItem(MeasureItemEventArgs e)
    {
        e.ItemHeight = e.Index >= 0 && e.Index < Items.Count && Items[e.Index] is string ? 38 : 58;
        base.OnMeasureItem(e);
    }

    private void DrawFound(Graphics g, Rectangle bounds, FoundHost fh, bool sel, bool hover, Palette p)
    {
        var r = new RectangleF(bounds.X + 2, bounds.Y + 3, bounds.Width - 6, bounds.Height - 6);
        using (var path = Theme.Round(r, 9))
        {
            if (sel || hover)
            {
                using var b = new SolidBrush(sel ? p.Surface2 : Theme.Mix(p.Surface, p.Surface2, 0.55f));
                g.FillPath(b, path);
            }
            using var dash = new Pen(sel ? Theme.A(p.Lume, 150) : p.Border) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            g.DrawPath(dash, path);
        }
        string tag = "+ AGGIUNGI";
        var ts = TextRenderer.MeasureText(tag, Theme.LabelBold);
        var tagRect = new RectangleF(r.Right - ts.Width - 14, r.Y + (r.Height - 20) / 2, ts.Width + 6, 20);
        TextRenderer.DrawText(g, tag, Theme.LabelBold, Rectangle.Round(tagRect), sel || hover ? p.Lume : p.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        float tx = r.X + 14;
        int textW = (int)(tagRect.X - tx - 6);
        TextRenderer.DrawText(g, fh.Host, Theme.ItemTitle, new Rectangle((int)tx, (int)r.Y + 8, textW, 22), Theme.A(p.Text, 210),
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, string.IsNullOrWhiteSpace(fh.User) ? "utente non salvato" : fh.User, Theme.Small,
            new Rectangle((int)tx, (int)r.Y + 30, textW, 18), p.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Theme.Changed -= ApplyTheme;
        base.Dispose(disposing);
    }
}

/// <summary>Testata: logo a quadrante, titolo e selettore del colore del quadrante.</summary>
public class HeaderBar : ThemedControl
{
    private readonly List<(Palette pal, RectangleF rect)> _swatches = new();
    private Palette? _hover;
    public event Action<Palette>? PaletteChosen;

    private static readonly RectangleF DialRect = new(22, 14, 56, 56);
    private readonly ToolTip _tip = new();

    public HeaderBar()
    {
        Height = 84;
        Dock = DockStyle.Top;
        ClockTicker.Tick += OnClockTick;
    }

    // l'orologio segna l'ora reale: si ridisegna solo il quadrante, 8 volte al secondo
    private void OnClockTick(object? sender, EventArgs e)
    {
        if (Visible && FindForm()?.WindowState != FormWindowState.Minimized)
            Invalidate(Rectangle.Ceiling(RectangleF.Inflate(DialRect, 2, 2)));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ClockTicker.Tick -= OnClockTick; _tip.Dispose(); }
        base.Dispose(disposing);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var h = _swatches.FirstOrDefault(s => s.rect.Contains(e.Location)).pal;
        Cursor = h != null ? Cursors.Hand : Cursors.Default;
        string tip = DialRect.Contains(e.Location)
            ? DateTime.Now.ToString("dddd d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("it-IT"))
            : h?.Name ?? "";
        if (_tip.GetToolTip(this) != tip) _tip.SetToolTip(this, tip);
        if (h != _hover) { _hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = null; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var h = _swatches.FirstOrDefault(s => s.rect.Contains(e.Location)).pal;
        if (h != null) PaletteChosen?.Invoke(h);
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.P;
        g.Clear(p.Bg);
        Theme.Hq(g);

        DialPainter.Draw(g, DialRect, p, time: DateTime.Now);

        Theme.DrawTracked(g, "DESKTOP MONITOR", Theme.Title, p.Text, 94, 20, 2.2f);
        Theme.DrawTracked(g, "CONNESSIONI DESKTOP REMOTO  ·  MULTI-MONITOR", Theme.Label, p.Muted, 95, 48, 1.6f);

        // selettore quadrante
        _swatches.Clear();
        float sx = Width - 24;
        for (int i = Theme.All.Length - 1; i >= 0; i--)
        {
            var pal = Theme.All[i];
            var rect = new RectangleF(sx - 28, 28, 28, 28);
            _swatches.Insert(0, (pal, rect));
            sx -= 38;

            bool sel = pal == p;
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(rect);
                using var pb = new PathGradientBrush(path)
                {
                    CenterColor = Theme.Mix(pal.Dial, Color.White, 0.12f),
                    SurroundColors = new[] { Theme.Mix(pal.Dial, Color.Black, 0.2f) },
                };
                g.FillPath(pb, path);
            }
            using (var lb = new SolidBrush(pal.Lume))
                g.FillRectangle(lb, rect.X + rect.Width / 2 - 1.5f, rect.Y + 3.5f, 3, 6);
            float ring = sel ? 2f : (_hover == pal ? 1.5f : 1f);
            using var pen = new Pen(sel ? p.Lume : (_hover == pal ? p.Steel : Theme.A(p.Steel, 110)), ring);
            g.DrawEllipse(pen, RectangleF.Inflate(rect, sel ? 3.5f : 0.5f, sel ? 3.5f : 0.5f));
        }
        string label = "QUADRANTE  ·  " + p.Name.ToUpperInvariant();
        float lw = Theme.MeasureTracked(g, label, Theme.Label, 1.2f);
        float labelRight = _swatches[0].rect.X - 18;
        Theme.DrawTracked(g, label, Theme.Label, p.Muted, labelRight - lw, 36, 1.2f);

        using var line = new Pen(p.Border);
        g.DrawLine(line, 0, Height - 1, Width, Height - 1);
    }
}

/// <summary>Barra di stato in basso con indicatore.</summary>
public class StatusBar : ThemedControl
{
    public enum Kind { Info, Busy, Ok, Warn }
    private Kind _kind = Kind.Info;

    public StatusBar()
    {
        Height = 30;
        Dock = DockStyle.Bottom;
    }

    public void Show(string text, Kind kind = Kind.Info)
    {
        Text = text;
        _kind = kind;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.P;
        g.Clear(p.Bg);
        Theme.Hq(g);
        using (var line = new Pen(p.Border)) g.DrawLine(line, 0, 0, Width, 0);
        Color dot = _kind switch { Kind.Ok => p.Lume, Kind.Warn => Theme.Warn, Kind.Busy => Theme.Seconds, _ => p.Muted };
        using (var halo = new SolidBrush(Theme.A(dot, 50))) g.FillEllipse(halo, 15, Height / 2f - 6, 12, 12);
        using (var b = new SolidBrush(dot)) g.FillEllipse(b, 18, Height / 2f - 3, 6, 6);
        TextRenderer.DrawText(g, Text, Theme.Small, new Rectangle(36, 0, Width - 48, Height), p.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Etichetta di sezione in maiuscoletto spaziato, come le scritte sul quadrante.</summary>
public class SectionLabel : ThemedControl
{
    public SectionLabel(string text)
    {
        Text = text;
        Height = 22;
        Margin = new Padding(0, 0, 0, 4);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(ParentBack);
        Theme.Hq(g);
        Theme.DrawTracked(g, Text.ToUpperInvariant(), Theme.LabelBold, Theme.P.Muted, 1, 4, 1.6f);
    }
}

/// <summary>Finestra di dialogo scura (sostituisce MessageBox).</summary>
public class ThemedDialog : Form
{
    private ThemedDialog(string title, string message, string ok, string? cancel, bool danger)
    {
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        if (IconPainter.AppIcon is { } appIcon) Icon = appIcon;
        StartPosition = FormStartPosition.CenterParent;
        Text = title;
        BackColor = Theme.P.Surface;
        Font = Theme.Body;
        ClientSize = new Size(440, 190);
        Padding = new Padding(24, 20, 24, 18);

        var msg = new Label
        {
            Text = message, Dock = DockStyle.Fill, ForeColor = Theme.P.Text, Font = Theme.Body,
        };
        var head = new Label
        {
            Text = title, Dock = DockStyle.Top, Height = 34, ForeColor = Theme.P.Text, Font = Theme.Title,
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, BackColor = BackColor };
        var okBtn = new ModernButton(ok, danger ? ButtonKind.Danger : ButtonKind.Primary) { DialogResult = DialogResult.OK, Margin = new Padding(8, 0, 0, 0) };
        okBtn.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        buttons.Controls.Add(okBtn);
        AcceptButton = okBtn;
        if (cancel != null)
        {
            var cancelBtn = new ModernButton(cancel, ButtonKind.Secondary) { Margin = new Padding(8, 0, 0, 0) };
            cancelBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            buttons.Controls.Add(cancelBtn);
            CancelButton = cancelBtn;
        }
        Controls.Add(msg);
        Controls.Add(buttons);
        Controls.Add(head);

        // altezza in base al testo
        int textH = TextRenderer.MeasureText(message, Theme.Body, new Size(390, 1000), TextFormatFlags.WordBreak).Height;
        ClientSize = new Size(440, Math.Max(170, textH + 140));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(this);
    }

    public static bool Confirm(IWin32Window? owner, string title, string message, string ok, bool danger = false)
    {
        using var d = new ThemedDialog(title, message, ok, "Annulla", danger);
        return d.ShowDialog(owner) == DialogResult.OK;
    }

    public static void Info(IWin32Window? owner, string title, string message)
    {
        using var d = new ThemedDialog(title, message, "OK", null, false);
        d.ShowDialog(owner);
    }
}

/// <summary>Interruttore a "pillola" per le risorse locali: acceso = lume.</summary>
public class ToggleChip : ThemedControl
{
    private bool _checked, _hover;
    public event EventHandler? CheckedChanged;

    public ToggleChip(string text)
    {
        Text = text;
        Font = Theme.ButtonFont;
        Height = 32;
        Cursor = Cursors.Hand;
        TabStop = true;
        SetStyle(ControlStyles.Selectable, true);
        Margin = new Padding(0, 0, 8, 0);
        Width = TextRenderer.MeasureText(text, Font).Width + 44;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set { if (_checked == value) return; _checked = value; Invalidate(); }
    }

    private void Toggle()
    {
        Checked = !Checked;
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); Toggle(); } base.OnMouseUp(e); }
    protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Toggle(); base.OnKeyUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.P;
        g.Clear(ParentBack);
        Theme.Hq(g);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Theme.Round(r, r.Height / 2))
        {
            Color fill = _checked ? Theme.Mix(p.Dial, Color.White, _hover ? 0.08f : 0.03f) : (_hover ? Theme.Mix(p.Surface2, p.Steel, 0.06f) : p.Surface2);
            using var b = new SolidBrush(fill);
            g.FillPath(b, path);
            using var pen = new Pen(_checked ? Theme.A(p.Lume, 170) : (Focused ? Theme.A(p.Lume, 110) : p.Border));
            g.DrawPath(pen, path);
        }
        // "indice" luminoso a sinistra: pieno se attivo
        var dot = new RectangleF(12, Height / 2f - 4, 8, 8);
        if (_checked)
        {
            using var halo = new SolidBrush(Theme.A(p.Lume, 45));
            g.FillEllipse(halo, RectangleF.Inflate(dot, 3, 3));
            using var lb = new SolidBrush(p.Lume);
            g.FillEllipse(lb, dot);
        }
        else
        {
            using var pen = new Pen(Theme.A(p.Muted, 160), 1.2f);
            g.DrawEllipse(pen, dot);
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(28, 0, Width - 32, Height), _checked ? p.Text : p.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
    }
}

/// <summary>Elenco scuro generico disegnato da una funzione (cronologia, impostazioni .rdp).</summary>
public class DarkList : ListBox
{
    private int _hover = -1;
    public Action<Graphics, Rectangle, object, bool>? DrawRow;   // (g, riga, elemento, hover)

    public DarkList(int itemHeight)
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = itemHeight;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        SelectionMode = SelectionMode.None;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Theme.Changed += ApplyTheme;
        ApplyTheme();
    }

    private void ApplyTheme() { BackColor = Theme.P.Bg; ForeColor = Theme.P.Text; Invalidate(); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.SetWindowTheme(Handle, "DarkMode_Explorer", null);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = IndexFromPoint(e.Location);
        if (i != _hover) { _hover = i; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        using var b = new SolidBrush(BackColor);
        pevent.Graphics.FillRectangle(b, ClientRectangle);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        using (var bg = new SolidBrush(BackColor)) e.Graphics.FillRectangle(bg, e.Bounds);
        if (e.Index < 0 || e.Index >= Items.Count) return;
        Theme.Hq(e.Graphics);
        DrawRow?.Invoke(e.Graphics, e.Bounds, Items[e.Index], e.Index == _hover);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Theme.Changed -= ApplyTheme;
        base.Dispose(disposing);
    }
}

/// <summary>Scheda con righe "ETICHETTA  valore".</summary>
public class KeyValueView : ThemedControl
{
    public record Row(string Label, string Value, Color? Color = null);
    private List<Row> _rows = new();
    private const int RowH = 30, Pad = 14;

    public KeyValueView()
    {
        Margin = new Padding(0, 0, 0, 12);
        Height = Pad * 2;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public List<Row> Rows
    {
        get => _rows;
        set { _rows = value; Height = Pad * 2 + Math.Max(1, _rows.Count) * RowH; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.P;
        g.Clear(ParentBack);
        Theme.Hq(g);
        var card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Theme.Round(card, 12))
        {
            using var b = new SolidBrush(p.Surface);
            g.FillPath(b, path);
            using var pen = new Pen(p.Border);
            g.DrawPath(pen, path);
        }
        int labelW = Math.Min(260, Width / 3);
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            int y = Pad + i * RowH;
            if (i > 0)
            {
                using var sep = new Pen(Theme.A(p.Border, 140));
                g.DrawLine(sep, Pad, y, Width - Pad, y);
            }
            Theme.DrawTracked(g, row.Label.ToUpperInvariant(), Theme.Label, p.Muted, Pad + 4, y + 9, 1.2f);
            TextRenderer.DrawText(g, row.Value, Theme.Body, new Rectangle(Pad + labelW, y, Width - labelW - Pad * 2, RowH),
                row.Color ?? p.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>Finestra per salvare o cambiare le credenziali di Desktop remoto.</summary>
public class CredentialDialog : Form
{
    private readonly InputField _user = new(@"utente, es. DOMINIO\utente") { Dock = DockStyle.Top };
    private readonly InputField _pass = new("password") { Dock = DockStyle.Top };
    public string UserName => _user.Box.Text.Trim();
    public string Password => _pass.Box.Text;

    public CredentialDialog(string host, string? user, string? title = null, string? heading = null, string? noteText = null)
    {
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        if (IconPainter.AppIcon is { } appIcon) Icon = appIcon;
        StartPosition = FormStartPosition.CenterParent;
        Text = title ?? "Credenziali per " + host;
        BackColor = Theme.P.Surface;
        Font = Theme.Body;
        ClientSize = new Size(460, 330);
        Padding = new Padding(24, 18, 24, 18);

        _pass.Box.UseSystemPasswordChar = true;
        _user.Box.Text = user ?? "";

        var head = new Label { Text = heading ?? "Credenziali salvate", Dock = DockStyle.Top, Height = 34, ForeColor = Theme.P.Text, Font = Theme.Title };
        var note = new Label
        {
            Text = noteText ?? $"Verranno salvate in Gestione credenziali di Windows per {host}, come fa Desktop remoto con \"Memorizza credenziali\".",
            Dock = DockStyle.Top, Height = 44, ForeColor = Theme.P.Muted, Font = Theme.Small,
        };
        var lu = new SectionLabel("Utente") { Dock = DockStyle.Top };
        var lp = new SectionLabel("Password") { Dock = DockStyle.Top };
        var gap = new Panel { Dock = DockStyle.Top, Height = 10 };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft, BackColor = BackColor };
        var ok = new ModernButton("Salva", ButtonKind.Primary) { Margin = new Padding(8, 0, 0, 0) };
        var cancel = new ModernButton("Annulla", ButtonKind.Secondary) { Margin = new Padding(8, 0, 0, 0) };
        ok.Click += (_, _) =>
        {
            if (UserName.Length == 0 || Password.Length == 0) { _user.Box.Focus(); return; }
            DialogResult = DialogResult.OK;
            Close();
        };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        // Dock Top: l'ultimo aggiunto va più in alto
        Controls.Add(_pass);
        Controls.Add(lp);
        Controls.Add(gap);
        Controls.Add(_user);
        Controls.Add(lu);
        Controls.Add(note);
        Controls.Add(head);
        Controls.Add(buttons);
        Shown += (_, _) => (_user.Box.Text.Length > 0 ? _pass.Box : _user.Box).Focus();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(this);
    }
}
