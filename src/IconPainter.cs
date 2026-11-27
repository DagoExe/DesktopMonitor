using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace DesktopMonitor;

/// <summary>
/// Disegna l'icona dell'app: un quadrante in stile Hermétique Tourer (cassa in acciaio, indici lume,
/// lancette a 10:10) con un piccolo monitor sul bordo. I dettagli si semplificano alle dimensioni piccole.
/// </summary>
public static class IconPainter
{
    public static Bitmap Render(int size, Palette p)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        Theme.Hq(g);

        bool tiny = size <= 24, small = size <= 32, big = size >= 48;
        float pad = Math.Max(0.5f, size * 0.02f);
        var c = new PointF(size / 2f, size / 2f);
        float R = size / 2f - pad;

        // cassa in acciaio
        var caseRect = new RectangleF(c.X - R, c.Y - R, 2 * R, 2 * R);
        using (var cb = new LinearGradientBrush(caseRect, Theme.Mix(p.Steel, Color.White, 0.35f), Theme.Mix(p.Steel, Color.Black, 0.55f), 55f))
            g.FillEllipse(cb, caseRect);
        if (big)
        {
            using var edge = new Pen(Theme.A(Color.Black, 90), size / 128f);
            g.DrawEllipse(edge, caseRect);
        }

        // quadrante
        float rd = R * (tiny ? 0.84f : 0.88f);
        var dialRect = new RectangleF(c.X - rd, c.Y - rd, 2 * rd, 2 * rd);
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(dialRect);
            using var pb = new PathGradientBrush(path)
            {
                CenterColor = Theme.Mix(p.Dial, Color.White, 0.12f),
                SurroundColors = new[] { Theme.Mix(p.Dial, Color.Black, 0.3f) },
            };
            g.FillPath(pb, path);
        }

        // minuteria a binario (solo icone grandi)
        if (big)
        {
            using var tick = new Pen(Theme.A(p.Text, 150), Math.Max(0.8f, size / 180f));
            for (int i = 0; i < 60; i++)
            {
                if (i % 5 == 0) continue;
                double a = i * Math.PI / 30;
                g.DrawLine(tick, Pt(c, rd * 0.95f, a), Pt(c, rd * 0.87f, a));
            }
            using var rail = new Pen(Theme.A(p.Text, 90), Math.Max(0.6f, size / 256f));
            g.DrawEllipse(rail, c.X - rd * 0.95f, c.Y - rd * 0.95f, rd * 1.9f, rd * 1.9f);
            g.DrawEllipse(rail, c.X - rd * 0.87f, c.Y - rd * 0.87f, rd * 1.74f, rd * 1.74f);
        }

        // indici lume
        using (var lume = new SolidBrush(p.Lume))
        {
            for (int h = 0; h < 12; h++)
            {
                bool quarter = h % 3 == 0;
                if (tiny && !quarter) continue;
                float len = rd * (quarter ? (tiny ? 0.3f : 0.22f) : 0.15f);
                float w = rd * (quarter ? (tiny ? 0.2f : 0.13f) : (small ? 0.07f : 0.08f));
                float from = big ? 0.83f : 0.92f;
                var st = g.Save();
                g.TranslateTransform(c.X, c.Y);
                g.RotateTransform(h * 30f);
                var blk = new RectangleF(-w / 2, -rd * from, w, len);
                using (var bp = Theme.Round(blk, w * 0.3f)) g.FillPath(lume, bp);
                g.Restore(st);
            }
        }

        // lancette 10:10
        float hw = rd * (tiny ? 0.2f : 0.11f), mw = rd * (tiny ? 0.16f : 0.085f);
        Hand(g, c, rd * (tiny ? 0.5f : 0.52f), hw, 305, p, tiny);
        Hand(g, c, rd * (tiny ? 0.78f : 0.76f), mw, 60, p, tiny);
        if (!small)
        {
            using var sp = new Pen(Theme.Seconds, Math.Max(1f, size / 110f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            double a = 38 * 6 * Math.PI / 180;
            g.DrawLine(sp, Pt(c, -rd * 0.2f, a), Pt(c, rd * 0.84f, a));
        }
        float cap = Math.Max(1f, rd * (tiny ? 0.11f : 0.07f));
        using (var cb2 = new SolidBrush(p.Steel)) g.FillEllipse(cb2, c.X - cap, c.Y - cap, cap * 2, cap * 2);

        // piccolo monitor sul bordo in basso a destra: l'app è per Desktop remoto
        if (big) DrawMonitorBadge(g, size, p);
        return bmp;
    }

    private static void Hand(Graphics g, PointF c, float len, float w, float deg, Palette p, bool tiny)
    {
        var st = g.Save();
        g.TranslateTransform(c.X, c.Y);
        g.RotateTransform(deg);
        using var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            new PointF(0, -len), new PointF(w / 2, -len + w), new PointF(w / 2, w * 0.5f),
            new PointF(-w / 2, w * 0.5f), new PointF(-w / 2, -len + w),
        });
        using var frame = new SolidBrush(tiny ? p.Lume : p.Steel);
        g.FillPath(frame, path);
        if (!tiny)
        {
            float iw = w * 0.5f;
            using var inner = new GraphicsPath();
            inner.AddPolygon(new[] { new PointF(0, -len + w * 0.6f), new PointF(iw / 2, -len + w * 1.2f), new PointF(iw / 2, -len * 0.25f), new PointF(-iw / 2, -len * 0.25f), new PointF(-iw / 2, -len + w * 1.2f) });
            using var lume = new SolidBrush(p.Lume);
            g.FillPath(lume, inner);
        }
        g.Restore(st);
    }

    private static void DrawMonitorBadge(Graphics g, int size, Palette p)
    {
        float w = size * 0.4f, h = w * 0.66f;
        float x = size - w - size * 0.01f, y = size - h - size * 0.13f;
        float stroke = Math.Max(1f, size / 64f);
        var screen = new RectangleF(x, y, w, h);
        // ombra per staccarlo dal quadrante
        using (var shadow = Theme.Round(RectangleF.Inflate(screen, stroke * 1.5f, stroke * 1.5f), size * 0.05f))
        using (var sb = new SolidBrush(Theme.A(Color.Black, 120)))
            g.FillPath(sb, shadow);
        using (var frame = Theme.Round(screen, size * 0.035f))
        {
            using var fb = new LinearGradientBrush(screen, Theme.Mix(p.Steel, Color.White, 0.3f), Theme.Mix(p.Steel, Color.Black, 0.4f), 90f);
            g.FillPath(fb, frame);
        }
        var inner = RectangleF.Inflate(screen, -w * 0.08f, -w * 0.08f);
        using (var ip = Theme.Round(inner, size * 0.02f))
        {
            using var lb = new LinearGradientBrush(inner, Theme.Mix(p.Dial, Color.White, 0.15f), Theme.Mix(p.Dial, Color.Black, 0.2f), 90f);
            g.FillPath(lb, ip);
        }
        // "finestra remota" luminosa sullo schermo
        var win = new RectangleF(inner.X + inner.Width * 0.18f, inner.Y + inner.Height * 0.22f, inner.Width * 0.64f, inner.Height * 0.56f);
        using (var wp = Theme.Round(win, size * 0.012f))
        using (var wb = new SolidBrush(p.Lume))
            g.FillPath(wb, wp);
        using (var bar = new SolidBrush(Theme.Mix(p.Dial, Color.Black, 0.2f)))
            g.FillRectangle(bar, win.X, win.Y + win.Height * 0.28f, win.Width, Math.Max(1f, win.Height * 0.1f));
        // piede
        using var stand = new SolidBrush(Theme.Mix(p.Steel, Color.Black, 0.2f));
        g.FillRectangle(stand, x + w * 0.42f, y + h, w * 0.16f, size * 0.05f);
        g.FillRectangle(stand, x + w * 0.28f, y + h + size * 0.045f, w * 0.44f, Math.Max(1f, size * 0.025f));
    }

    private static Icon? _appIcon;

    /// <summary>Icona dell'app incorporata nell'eseguibile (stessa di assets\DesktopMonitor.ico).</summary>
    public static Icon? AppIcon
    {
        get
        {
            if (_appIcon != null) return _appIcon;
            try
            {
                using var s = typeof(IconPainter).Assembly.GetManifestResourceStream("DesktopMonitor.ico");
                if (s != null) _appIcon = new Icon(s);
            }
            catch { }
            return _appIcon;
        }
    }

    private static PointF Pt(PointF c, float r, double a) => new(c.X + (float)(Math.Sin(a) * r), c.Y - (float)(Math.Cos(a) * r));

    /// <summary>Scrive un file .ico con immagini PNG a più dimensioni.</summary>
    public static void WriteIco(string path, Palette p, params int[] sizes)
    {
        var images = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            using var bmp = Render(sizes[i], p);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            images[i] = ms.ToArray();
        }
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32);
            w.Write(images[i].Length);
            w.Write(offset);
            offset += images[i].Length;
        }
        foreach (var img in images) w.Write(img);
    }
}
