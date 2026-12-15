using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DesktopMonitor;

/// <summary>
/// Mappa dei monitor come una "cassa" con minuteria: clic per selezionare, clic destro per il principale.
/// I monitor scelti diventano quadranti con numero luminoso e indici lume.
/// </summary>
public class MonitorLayoutControl : ThemedControl
{
    private List<MonitorInfo> _monitors = new();
    private readonly List<(MonitorInfo mon, RectangleF rect)> _hit = new();
    private readonly HashSet<string> _selected = new(StringComparer.OrdinalIgnoreCase);
    private string? _primary;
    private bool _singleSelect;
    private MonitorInfo? _hover;

    public event EventHandler? SelectionChanged;

    public MonitorLayoutControl()
    {
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool SingleSelect
    {
        get => _singleSelect;
        set
        {
            _singleSelect = value;
            if (value && _selected.Count > 1)
            {
                var keep = _monitors.Select(m => m.DeviceName).FirstOrDefault(_selected.Contains) ?? _selected.First();
                _selected.Clear();
                _selected.Add(keep);
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
            Invalidate();
        }
    }

    /// <summary>Quando false i monitor sono solo mostrati (modalità "Tutti i monitor").</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool SelectionEnabled { get; set; } = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<MonitorInfo> Monitors
    {
        get => _monitors;
        set { _monitors = value.ToList(); Invalidate(); }
    }

    public IEnumerable<string> Selected => _monitors.Where(m => _selected.Contains(m.DeviceName)).Select(m => m.DeviceName);
    public string? PrimaryMonitor => _primary != null && _selected.Contains(_primary) ? _primary : null;

    public void SetSelection(IEnumerable<string> devices, string? primary)
    {
        _selected.Clear();
        foreach (var d in devices) _selected.Add(d);
        _primary = primary;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.P;
        g.Clear(ParentBack);
        Theme.Hq(g);
        _hit.Clear();

        // "cassa": pannello arrotondato con minuteria lungo il bordo superiore e inferiore
        var card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Theme.Round(card, 14))
        {
            using var b = new LinearGradientBrush(card, Theme.Mix(p.Surface, Color.White, 0.015f), Theme.Mix(p.Surface, Color.Black, 0.15f), 90f);
            g.FillPath(b, path);
            using var pen = new Pen(p.Border);
            g.DrawPath(pen, path);
        }
        DrawTrack(g, card, p);

        if (_monitors.Count == 0)
        {
            TextRenderer.DrawText(g, "Rilevamento dei monitor…", Theme.Body, Rectangle.Round(card), p.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var union = _monitors.Select(m => m.Bounds).Aggregate(Rectangle.Union);
        // margine verticale ridotto quando la mappa è bassa (es. con il pannello dei passi aperto)
        float padX = 36, padY = Math.Clamp(Height * 0.15f, 18f, 30f);
        float scale = Math.Min((Width - 2 * padX) / union.Width, (Height - 2 * padY) / union.Height);
        float offX = (Width - union.Width * scale) / 2f;
        float offY = (Height - union.Height * scale) / 2f;

        foreach (var m in _monitors)
        {
            var r = new RectangleF(
                offX + (m.Bounds.Left - union.Left) * scale + 5,
                offY + (m.Bounds.Top - union.Top) * scale + 5,
                m.Bounds.Width * scale - 10,
                m.Bounds.Height * scale - 10);
            _hit.Add((m, r));
            DrawTile(g, m, r, p);
        }
    }

    private static void DrawTrack(Graphics g, RectangleF card, Palette p)
    {
        using var tick = new Pen(Theme.A(p.Text, 34), 1f);
        using var major = new Pen(Theme.A(p.Text, 70), 1.4f);
        float step = 10;
        int n = 0;
        for (float x = card.X + 24; x < card.Right - 24; x += step, n++)
        {
            var pen = n % 5 == 0 ? major : tick;
            float len = n % 5 == 0 ? 7 : 4;
            g.DrawLine(pen, x, card.Y + 10, x, card.Y + 10 + len);
            g.DrawLine(pen, x, card.Bottom - 10, x, card.Bottom - 10 - len);
        }
    }

    private void DrawTile(Graphics g, MonitorInfo m, RectangleF r, Palette p)
    {
        bool sel = !SelectionEnabled || _selected.Contains(m.DeviceName);
        bool hover = SelectionEnabled && _hover == m;
        bool primary = SelectionEnabled && !_singleSelect && sel && PrimaryMonitor == m.DeviceName;

        using var path = Theme.Round(r, 10);
        if (sel)
        {
            // ombra lume molto tenue
            for (int i = 3; i >= 1; i--)
            {
                using var glow = new Pen(Theme.A(p.Lume, 10), i * 4f);
                g.DrawPath(glow, path);
            }
            using var fill = new LinearGradientBrush(r, Theme.Mix(p.Dial, Color.White, 0.08f), Theme.Mix(p.Dial, Color.Black, 0.2f), 90f);
            g.FillPath(fill, path);
            using var pen = new Pen(hover ? Theme.Mix(p.Lume, Color.White, 0.3f) : p.Lume, 1.6f);
            g.DrawPath(pen, path);
        }
        else
        {
            using var fill = new SolidBrush(hover ? Theme.Mix(p.Surface2, p.Steel, 0.06f) : p.Surface2);
            g.FillPath(fill, path);
            using var pen = new Pen(hover ? Theme.Mix(p.Border, p.Steel, 0.5f) : p.Border, hover ? 1.4f : 1f);
            g.DrawPath(pen, path);
        }

        // indici a blocco a 12, 3 e 9 (a ore 6 c'è la didascalia, come la scritta sul quadrante)
        bool compact = r.Height < 120;
        float u = Math.Clamp(Math.Min(r.Width, r.Height) / 24f, 3f, 7f);
        float ml = u * 2.2f;
        using (var mk = new SolidBrush(sel ? p.Lume : Theme.A(p.Muted, 90)))
        {
            g.FillRectangle(mk, r.X + 7, r.Y + r.Height / 2 - u / 2, ml, u);               // 9
            g.FillRectangle(mk, r.Right - 7 - ml, r.Y + r.Height / 2 - u / 2, ml, u);      // 3
            if (!compact)
            {
                g.FillRectangle(mk, r.X + r.Width / 2 - u / 2, r.Y + 7, u, ml);            // 12
            }
        }

        // numero del monitor
        float infoH = compact ? 18 : 22;
        float top = compact ? r.Y + 2 : r.Y + 7 + ml;
        float bottom = r.Bottom - 6 - infoH;
        var numRect = new RectangleF(r.X, top, r.Width, Math.Max(10, bottom - top));
        float em = Math.Clamp(Math.Min(numRect.Height * 0.72f, r.Width * 0.45f), 12f, 80f);
        using (var fam = new FontFamily("Bahnschrift SemiBold"))
        {
            if (sel) Theme.DrawGlowText(g, m.DisplayNumber.ToString(), fam, em, numRect, p.Lume);
            else Theme.DrawGlowText(g, m.DisplayNumber.ToString(), fam, em, numRect, Theme.A(p.Text, 150), glow: false);
        }

        // didascalia
        string info = compact
            ? $"ID {m.MstscId}" + (m.IsWindowsPrimary ? " · WIN" : "")
            : $"{m.Bounds.Width}×{m.Bounds.Height}   ·   ID {m.MstscId}" + (m.IsWindowsPrimary ? "   ·   WIN" : "");
        var infoRect = new RectangleF(r.X + 8, bottom, r.Width - 16, infoH);
        TextRenderer.DrawText(g, info, Theme.Label, Rectangle.Round(infoRect), sel ? Theme.Mix(p.Lume, p.Text, 0.5f) : p.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        // principale remoto: triangolo come sulla lunetta (+ scritta se c'è spazio)
        if (primary)
        {
            float t = Math.Max(5f, u * 1.6f);
            float cx = r.X + r.Width / 2;
            using var tri = new SolidBrush(Theme.Seconds);
            g.FillPolygon(tri, new[] { new PointF(cx - t, r.Y - 1), new PointF(cx + t, r.Y - 1), new PointF(cx, r.Y + t * 1.4f) });
            if (!compact)
                TextRenderer.DrawText(g, "PRINCIPALE", Theme.LabelBold,
                    new Rectangle((int)(r.X + 8), (int)(r.Y + 8), (int)(r.Width / 2 - t - 12), 16), Theme.Seconds,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    private MonitorInfo? HitTest(Point pt) => _hit.FirstOrDefault(h => h.rect.Contains(pt)).mon;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var h = HitTest(e.Location);
        Cursor = h != null && SelectionEnabled ? Cursors.Hand : Cursors.Default;
        if (h != _hover) { _hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = null;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!SelectionEnabled) return;
        var m = HitTest(e.Location);
        if (m == null) return;

        if (e.Button == MouseButtons.Right && !_singleSelect)
        {
            _selected.Add(m.DeviceName);
            _primary = m.DeviceName;
        }
        else if (e.Button == MouseButtons.Left)
        {
            if (_singleSelect)
            {
                _selected.Clear();
                _selected.Add(m.DeviceName);
            }
            else if (!_selected.Remove(m.DeviceName))
            {
                _selected.Add(m.DeviceName);
            }
        }
        else return;

        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>Mostra per qualche secondo un quadrante con il numero luminoso su ogni monitor.</summary>
public static class IdentifyOverlay
{
    public static void Show(IEnumerable<MonitorInfo> monitors)
    {
        foreach (var m in monitors)
        {
            var f = new DialForm(m);
            f.Show();
        }
    }

    private sealed class DialForm : Form
    {
        private readonly MonitorInfo _m;
        private readonly Timer _timer = new() { Interval = 2600 };

        public DialForm(MonitorInfo m)
        {
            _m = m;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.P.Bg;
            DoubleBuffered = true;
            int size = 280;
            Bounds = new Rectangle(m.Bounds.Left + (m.Bounds.Width - size) / 2, m.Bounds.Top + (m.Bounds.Height - size) / 2, size, size + 46);
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(0, 0, size, size);
                gp.AddRectangle(new Rectangle(size / 2 - 70, size + 6, 140, 34));
                Region = new Region(gp);
            }
            _timer.Tick += (_, _) => Close();
            Click += (_, _) => Close();
            _timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.P.Bg);
            DialPainter.Draw(g, new RectangleF(0, 0, 280, 280), Theme.P, numeral: _m.DisplayNumber.ToString());
            var pill = new RectangleF(140 - 70, 286, 140, 34);
            using (var b = new SolidBrush(Theme.P.Surface2)) g.FillRectangle(b, pill);
            TextRenderer.DrawText(g, $"ID MSTSC  {_m.MstscId}", Theme.ButtonFont, Rectangle.Round(pill), Theme.P.Lume,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
