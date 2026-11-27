using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DesktopMonitor;

/// <summary>
/// Palette "quadrante": tinte opache scure come i quadranti dell'Hermétique Tourer,
/// con l'accento "lume" (C3 verde-giallo o BGW9 bianco-azzurro) dei blocchi luminosi.
/// </summary>
public sealed record Palette(
    string Key, string Name,
    Color Bg, Color Surface, Color Surface2, Color Dial, Color Border,
    Color Text, Color Muted, Color Lume, Color LumeDim, Color Steel);

public static class Theme
{
    public static readonly Palette[] All =
    {
        new("verde", "Verde · lume C3",
            Bg: C(0x0E1210), Surface: C(0x151B17), Surface2: C(0x1D2520), Dial: C(0x1F3326), Border: C(0x2C3830),
            Text: C(0xE9E3CF), Muted: C(0x8E998A), Lume: C(0xD3E8A2), LumeDim: C(0x7F9767), Steel: C(0xB9C0BD)),
        new("blu", "Blu · lume BGW9",
            Bg: C(0x0D1016), Surface: C(0x131923), Surface2: C(0x1A222F), Dial: C(0x1A2A44), Border: C(0x283447),
            Text: C(0xE7E8E3), Muted: C(0x8C96A6), Lume: C(0xDCEEF6), LumeDim: C(0x8AA5B8), Steel: C(0xBCC3CB)),
        new("marrone", "Marrone · lume C3",
            Bg: C(0x12100D), Surface: C(0x1A1612), Surface2: C(0x231D18), Dial: C(0x35271C), Border: C(0x3A3029),
            Text: C(0xEEE4D0), Muted: C(0xA0907C), Lume: C(0xD8E5A0), LumeDim: C(0x8E9866), Steel: C(0xC2BDB5)),
    };

    public static Palette P { get; private set; } = All[0];
    public static event Action? Changed;

    public static readonly Color Warn = C(0xE0A35E);
    public static readonly Color Danger = C(0xD9695A);
    public static readonly Color Seconds = C(0xD8834F); // lancetta dei secondi

    public static void Set(string? key)
    {
        var p = All.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? All[0];
        if (p == P) return;
        P = p;
        Changed?.Invoke();
    }

    // --- tipografia: Bahnschrift (DIN, da strumento) per titoli ed etichette, Segoe UI Variable per il testo
    public static readonly Font Title = new("Bahnschrift SemiBold", 15f);
    public static readonly Font Heading = new("Bahnschrift SemiBold", 18f);
    public static readonly Font Label = new("Bahnschrift", 8.5f);
    public static readonly Font LabelBold = new("Bahnschrift SemiBold", 8.5f);
    public static readonly Font Body = new("Segoe UI Variable Text", 10f);
    public static readonly Font Small = new("Segoe UI Variable Text", 8.75f);
    public static readonly Font ButtonFont = new("Bahnschrift SemiBold", 9.75f);
    public static readonly Font ItemTitle = new("Bahnschrift SemiBold", 11f);
    public static readonly string IconFamily =
        new System.Drawing.Text.InstalledFontCollection().Families.Any(f => f.Name == "Segoe Fluent Icons")
            ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    public static readonly Font Icon = new(IconFamily, 10f);

    public static Color C(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
    public static Color A(Color c, int alpha) => Color.FromArgb(alpha, c);
    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Hq(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    }

    /// <summary>Testo con spaziatura tra le lettere (stile scritte sul quadrante).</summary>
    public static void DrawTracked(Graphics g, string text, Font font, Color color, float x, float y, float tracking)
    {
        using var b = new SolidBrush(color);
        var fmt = StringFormat.GenericTypographic;
        foreach (char ch in text)
        {
            var s = ch.ToString();
            g.DrawString(s, font, b, x, y, fmt);
            x += (ch == ' ' ? g.MeasureString("n", font, 100, fmt).Width : g.MeasureString(s, font, 100, fmt).Width) + tracking;
        }
    }

    public static float MeasureTracked(Graphics g, string text, Font font, float tracking)
    {
        var fmt = StringFormat.GenericTypographic;
        return text.Sum(ch => (ch == ' ' ? g.MeasureString("n", font, 100, fmt).Width : g.MeasureString(ch.ToString(), font, 100, fmt).Width) + tracking);
    }

    /// <summary>Testo "luminoso": riempito con il colore lume e alone morbido.</summary>
    public static void DrawGlowText(Graphics g, string text, FontFamily family, float emSize, RectangleF rect, Color lume, bool glow = true)
    {
        using var path = new GraphicsPath();
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        path.AddString(text, family, (int)FontStyle.Regular, emSize, rect, sf);
        if (glow)
        {
            for (int i = 5; i >= 1; i--)
            {
                using var pen = new Pen(A(lume, 14), i * 2.4f) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
        }
        using var b = new SolidBrush(lume);
        g.FillPath(b, path);
    }

    // --- barra del titolo scura (Windows 11)
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    public static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    public static void ApplyWindowChrome(Form f, bool round = true)
    {
        if (!f.IsHandleCreated) return;
        int on = 1;
        DwmSetWindowAttribute(f.Handle, 20, ref on, 4);                 // modalità scura
        int caption = ColorTranslator.ToWin32(P.Bg);
        int text = ColorTranslator.ToWin32(P.Text);
        int border = ColorTranslator.ToWin32(P.Border);
        DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);             // colore barra titolo
        DwmSetWindowAttribute(f.Handle, 36, ref text, 4);                // colore testo titolo
        DwmSetWindowAttribute(f.Handle, 34, ref border, 4);              // colore bordo
        if (round)
        {
            int pref = 2;
            DwmSetWindowAttribute(f.Handle, 33, ref pref, 4);            // angoli arrotondati
        }
    }
}

/// <summary>Battito comune degli orologi dell'interfaccia: 8 volte al secondo, come un calibro a 28.800 alternanze/ora.</summary>
public static class ClockTicker
{
    private static readonly System.Windows.Forms.Timer Timer = new() { Interval = 125 };
    private static event EventHandler? TickInternal;

    public static event EventHandler? Tick
    {
        add { TickInternal += value; if (!Timer.Enabled) Timer.Start(); }
        remove { TickInternal -= value; if (TickInternal == null) Timer.Stop(); }
    }

    static ClockTicker() => Timer.Tick += (s, e) => TickInternal?.Invoke(s, e);
}

/// <summary>Disegna un piccolo quadrante: cassa in acciaio, minuteria a binario, indici lume, lancette.</summary>
public static class DialPainter
{
    public static void Draw(Graphics g, RectangleF r, Palette p, string? numeral = null, bool seconds = true, DateTime? time = null)
    {
        Theme.Hq(g);
        float s = Math.Min(r.Width, r.Height);
        var c = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
        float R = s / 2;

        // cassa
        var caseRect = new RectangleF(c.X - R, c.Y - R, 2 * R, 2 * R);
        using (var cb = new LinearGradientBrush(caseRect, Theme.Mix(p.Steel, Color.White, 0.25f), Theme.Mix(p.Steel, Color.Black, 0.55f), 60f))
            g.FillEllipse(cb, caseRect);

        // quadrante opaco con leggero "sunburst"
        float rd = R * 0.9f;
        var dialRect = new RectangleF(c.X - rd, c.Y - rd, 2 * rd, 2 * rd);
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(dialRect);
            using var pb = new PathGradientBrush(path)
            {
                CenterColor = Theme.Mix(p.Dial, Color.White, 0.07f),
                SurroundColors = new[] { Theme.Mix(p.Dial, Color.Black, 0.25f) },
            };
            g.FillPath(pb, path);
        }

        // minuteria a binario
        using (var tick = new Pen(Theme.A(p.Text, 150), Math.Max(0.6f, s / 160f)))
        {
            for (int i = 0; i < 60; i++)
            {
                if (i % 5 == 0) continue;
                double a = i * Math.PI / 30;
                g.DrawLine(tick, Pt(c, rd * 0.94f, a), Pt(c, rd * 0.86f, a));
            }
        }
        float railW = Math.Max(0.6f, s / 200f);
        using (var rail = new Pen(Theme.A(p.Text, 90), railW))
        {
            g.DrawEllipse(rail, c.X - rd * 0.94f, c.Y - rd * 0.94f, rd * 1.88f, rd * 1.88f);
            g.DrawEllipse(rail, c.X - rd * 0.86f, c.Y - rd * 0.86f, rd * 1.72f, rd * 1.72f);
        }

        // indici lume a blocco
        using (var lume = new SolidBrush(p.Lume))
        using (var edge = new Pen(Theme.Mix(p.Lume, Color.Black, 0.45f), Math.Max(0.5f, s / 220f)))
        {
            for (int h = 0; h < 12; h++)
            {
                double a = h * Math.PI / 6;
                float len = rd * (h % 3 == 0 ? 0.2f : 0.14f);
                float w = rd * (h % 3 == 0 ? 0.11f : 0.075f);
                var st = g.Save();
                g.TranslateTransform(c.X, c.Y);
                g.RotateTransform(h * 30f);
                var blk = new RectangleF(-w / 2, -rd * 0.82f, w, len);
                using (var bp = Theme.Round(blk, w * 0.3f)) { g.FillPath(lume, bp); g.DrawPath(edge, bp); }
                g.Restore(st);
            }
        }

        if (numeral != null)
        {
            using var fam = new FontFamily("Bahnschrift SemiBold");
            Theme.DrawGlowText(g, numeral, fam, rd * 0.75f, new RectangleF(c.X - rd, c.Y - rd * 0.95f, rd * 2, rd * 2), p.Lume);
            return;
        }

        // lancette: ora indicata (o 10:10:38 "da catalogo" se non c'è un'ora)
        var t = time ?? new DateTime(2000, 1, 1, 10, 10, 38);
        // lancetta dei secondi "a spazzata" come un calibro automatico a 28.800 alternanze/ora: 8 scatti al secondo
        float sec = t.Second + (t.Millisecond / 125) / 8f;
        float min = t.Minute + sec / 60f;
        float hour = t.Hour % 12 + min / 60f;
        Hand(g, c, rd * 0.5f, rd * 0.085f, hour * 30, p);
        Hand(g, c, rd * 0.74f, rd * 0.065f, min * 6, p);
        if (seconds)
        {
            using var sp = new Pen(Theme.Seconds, Math.Max(0.8f, s / 130f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            double a = sec * 6 * Math.PI / 180;
            g.DrawLine(sp, Pt(c, -rd * 0.2f, a), Pt(c, rd * 0.82f, a));
        }
        float cap = Math.Max(2f, rd * 0.07f);
        using (var cb2 = new SolidBrush(p.Steel)) g.FillEllipse(cb2, c.X - cap, c.Y - cap, cap * 2, cap * 2);
    }

    private static void Hand(Graphics g, PointF c, float len, float w, float deg, Palette p)
    {
        var st = g.Save();
        g.TranslateTransform(c.X, c.Y);
        g.RotateTransform(deg);
        using var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            new PointF(0, -len), new PointF(w / 2, -len + w), new PointF(w / 2, w * 0.6f),
            new PointF(-w / 2, w * 0.6f), new PointF(-w / 2, -len + w),
        });
        using var frame = new SolidBrush(p.Steel);
        g.FillPath(frame, path);
        using var inner = new GraphicsPath();
        float iw = w * 0.5f;
        inner.AddPolygon(new[] { new PointF(0, -len + w * 0.5f), new PointF(iw / 2, -len + w * 1.2f), new PointF(iw / 2, -len * 0.25f), new PointF(-iw / 2, -len * 0.25f), new PointF(-iw / 2, -len + w * 1.2f) });
        using var lume = new SolidBrush(p.Lume);
        g.FillPath(lume, inner);
        g.Restore(st);
    }

    private static PointF Pt(PointF c, float r, double a) => new(c.X + (float)(Math.Sin(a) * r), c.Y - (float)(Math.Cos(a) * r));
}
