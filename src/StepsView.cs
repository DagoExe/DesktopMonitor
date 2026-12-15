using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DesktopMonitor;

/// <summary>
/// Pannello con i passi della connessione: per ognuno lo stato (in attesa, in corso, fatto, saltato,
/// avviso, errore, annullato), il tempo impiegato e l'ultimo messaggio. Passando sopra un passo se ne vede
/// la cronologia dei messaggi.
/// </summary>
public sealed class StepsView : ThemedControl
{
    public enum Outcome { Running, Succeeded, Failed, Cancelled }

    private StepInfo[] _steps = new ConnectProgress().Snapshot();
    private string _name = "";
    private string _summary = "";
    private Outcome _outcome = Outcome.Running;
    private DateTime _started;
    private DateTime? _ended;
    private readonly ToolTip _tip = new() { InitialDelay = 250, AutoPopDelay = 30000, ReshowDelay = 100 };
    private int _tipIndex = -1;

    private const int Side = 24, TopRow = 10, NodeY = 54, R = 10;

    /// <summary>"Annulla" durante la connessione, "Chiudi" alla fine.</summary>
    public readonly ModernButton ActionButton = new("Annulla", ButtonKind.Secondary) { Height = 30 };
    /// <summary>Visibile solo dopo un errore o un annullamento.</summary>
    public readonly ModernButton RetryButton = new("Riprova", ButtonKind.Primary) { Height = 30, Visible = false };

    public StepsView()
    {
        Height = 108;
        Controls.Add(ActionButton);
        Controls.Add(RetryButton);
        ClockTicker.Tick += OnTick;
    }

    public Outcome State => _outcome;

    public void Begin(string connectionName)
    {
        _name = connectionName;
        _steps = new ConnectProgress().Snapshot();
        _outcome = Outcome.Running;
        _summary = "In corso…";
        _started = DateTime.Now;
        _ended = null;
        ActionButton.Text = "Annulla";
        RetryButton.Visible = false;
        LayoutButtons();
        Invalidate();
    }

    public void UpdateSteps(StepInfo[] steps)
    {
        _steps = steps;
        if (_outcome == Outcome.Running && steps.FirstOrDefault(s => s.State == StepState.Running) is { } run)
            _summary = run.Title + ": " + run.Detail;
        if (_tipIndex >= 0) _tip.SetToolTip(this, TipFor(_tipIndex));
        Invalidate();
    }

    public void Finish(Outcome outcome, string summary)
    {
        _outcome = outcome;
        _summary = summary;
        _ended = DateTime.Now;
        ActionButton.Text = "Chiudi";
        RetryButton.Visible = outcome is Outcome.Failed or Outcome.Cancelled;
        LayoutButtons();
        Invalidate();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // si ridisegna solo mentre qualcosa si muove (indicatore del passo in corso e tempo trascorso)
        if (Visible && _outcome == Outcome.Running && FindForm()?.WindowState != FormWindowState.Minimized) Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ClockTicker.Tick -= OnTick; _tip.Dispose(); }
        base.Dispose(disposing);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutButtons();
    }

    private void LayoutButtons()
    {
        int x = Width - Side;
        ActionButton.Location = new Point(x - ActionButton.Width, TopRow - 4);
        x = ActionButton.Left - 8;
        RetryButton.Location = new Point(x - RetryButton.Width, TopRow - 4);
    }

    // ------------------------------------------------------------------ disegno

    private float SegmentWidth => (Width - Side * 2f) / _steps.Length;
    private float NodeX(int i) => Side + SegmentWidth * i + SegmentWidth / 2f;

    private static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private static string Short(TimeSpan t) =>
        t.TotalSeconds < 1 ? $"{Math.Max(1, (int)t.TotalMilliseconds)} ms"
        : t.TotalSeconds < 60 ? $"{t.TotalSeconds:0.0} s" : Clock(t);

    private Color StateColor(StepState s)
    {
        var p = Theme.P;
        return s switch
        {
            StepState.Done => p.Lume,
            StepState.Running => Theme.Seconds,
            StepState.Warning or StepState.Cancelled => Theme.Warn,
            StepState.Failed => Theme.Danger,
            _ => p.Muted,
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = Theme.P;
        g.Clear(p.Surface);
        Theme.Hq(g);
        using (var line = new Pen(p.Border)) g.DrawLine(line, 0, 0, Width, 0);

        // riga in alto: titolo, esito, tempo trascorso
        string head = "CONNESSIONE  ·  " + _name.ToUpperInvariant();
        Theme.DrawTracked(g, head, Theme.LabelBold, p.Muted, Side, TopRow + 4, 1.4f);
        float headW = Theme.MeasureTracked(g, head, Theme.LabelBold, 1.4f);

        var elapsed = (_ended ?? DateTime.Now) - _started;
        string time = Clock(elapsed);
        int timeW = TextRenderer.MeasureText(time, Theme.ButtonFont).Width;
        int right = (RetryButton.Visible ? RetryButton.Left : ActionButton.Left) - 14;
        TextRenderer.DrawText(g, time, Theme.ButtonFont, new Rectangle(right - timeW, TopRow, timeW, 22), p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        Color sumColor = _outcome switch
        {
            Outcome.Succeeded => p.Lume,
            Outcome.Failed => Theme.Mix(Theme.Danger, Color.White, 0.2f),
            Outcome.Cancelled => Theme.Warn,
            _ => p.Text,
        };
        int sumX = Side + (int)headW + 16;
        var sumRect = new Rectangle(sumX, TopRow, Math.Max(0, right - timeW - 16 - sumX), 22);
        TextRenderer.DrawText(g, _summary, Theme.Small, sumRect, sumColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

        // binario che collega i passi
        for (int i = 0; i < _steps.Length - 1; i++)
        {
            bool passed = _steps[i].IsFinished && _steps[i].State is not (StepState.Failed or StepState.Cancelled);
            using var pen = new Pen(passed ? Theme.A(p.Lume, 150) : p.Border, passed ? 2f : 1.4f);
            if (!passed) pen.DashStyle = DashStyle.Dot;
            g.DrawLine(pen, NodeX(i) + R + 6, NodeY, NodeX(i + 1) - R - 6, NodeY);
        }

        float seg = SegmentWidth;
        for (int i = 0; i < _steps.Length; i++)
        {
            var s = _steps[i];
            float cx = NodeX(i);
            DrawNode(g, s.State, cx, NodeY);

            string title = s.Title;
            if (s.Elapsed is { } d && s.State is not (StepState.Pending or StepState.Skipped) && d.TotalSeconds >= 1)
                title += "  ·  " + Short(d);
            Color titleColor = s.State is StepState.Pending or StepState.Skipped ? p.Muted : p.Text;
            var tr = new Rectangle((int)(cx - seg / 2) + 4, NodeY + R + 5, (int)seg - 8, 19);
            TextRenderer.DrawText(g, title, Theme.ButtonFont, tr, titleColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            string detail = s.State == StepState.Pending ? "in attesa" : s.Detail;
            Color detailColor = s.State switch
            {
                StepState.Failed => Theme.Mix(Theme.Danger, Color.White, 0.25f),
                StepState.Warning or StepState.Cancelled => Theme.Warn,
                _ => p.Muted,
            };
            var dr = new Rectangle(tr.X, tr.Bottom - 1, tr.Width, 18);
            TextRenderer.DrawText(g, detail, Theme.Small, dr, detailColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    private void DrawNode(Graphics g, StepState state, float cx, float cy)
    {
        var p = Theme.P;
        var r = new RectangleF(cx - R, cy - R, R * 2, R * 2);
        Color c = StateColor(state);
        switch (state)
        {
            case StepState.Pending:
                using (var pen = new Pen(p.Border, 1.6f)) g.DrawEllipse(pen, r);
                break;

            case StepState.Skipped:
                using (var pen = new Pen(Theme.A(p.Muted, 150), 1.4f) { DashStyle = DashStyle.Dot }) g.DrawEllipse(pen, r);
                using (var pen = new Pen(p.Muted, 1.6f)) g.DrawLine(pen, cx - 4, cy, cx + 4, cy);
                break;

            case StepState.Running:
            {
                using (var halo = new SolidBrush(Theme.A(c, 40))) g.FillEllipse(halo, RectangleF.Inflate(r, 4, 4));
                using (var track = new Pen(Theme.A(c, 60), 2.4f)) g.DrawEllipse(track, r);
                float angle = (Environment.TickCount64 % 1200) / 1200f * 360f;
                using (var arc = new Pen(c, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(arc, r, angle, 110);
                using (var dot = new SolidBrush(c)) g.FillEllipse(dot, cx - 2.5f, cy - 2.5f, 5, 5);
                break;
            }

            default:
            {
                using (var halo = new SolidBrush(Theme.A(c, 45))) g.FillEllipse(halo, RectangleF.Inflate(r, 3, 3));
                using (var fill = new SolidBrush(c)) g.FillEllipse(fill, r);
                Color mark = Theme.Mix(state == StepState.Done ? p.Dial : Color.Black, Color.Black, 0.45f);
                using var pen = new Pen(mark, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                switch (state)
                {
                    case StepState.Done:
                        g.DrawLines(pen, new[] { new PointF(cx - 4.5f, cy + 0.5f), new PointF(cx - 1.2f, cy + 3.8f), new PointF(cx + 4.8f, cy - 3.6f) });
                        break;
                    case StepState.Failed:
                        g.DrawLine(pen, cx - 3.8f, cy - 3.8f, cx + 3.8f, cy + 3.8f);
                        g.DrawLine(pen, cx + 3.8f, cy - 3.8f, cx - 3.8f, cy + 3.8f);
                        break;
                    case StepState.Warning:
                        g.DrawLine(pen, cx, cy - 5, cx, cy + 1);
                        using (var b = new SolidBrush(mark)) g.FillEllipse(b, cx - 1.5f, cy + 3, 3, 3);
                        break;
                    case StepState.Cancelled:
                        g.DrawLine(pen, cx - 4.5f, cy, cx + 4.5f, cy);
                        break;
                }
                break;
            }
        }
    }

    // ------------------------------------------------------------------ suggerimenti

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = -1;
        if (e.Y > NodeY - R - 8)
        {
            int i = (int)((e.X - Side) / SegmentWidth);
            if (i >= 0 && i < _steps.Length) index = i;
        }
        if (index == _tipIndex) return;
        _tipIndex = index;
        _tip.SetToolTip(this, index >= 0 ? TipFor(index) : "");
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _tipIndex = -1;
        _tip.SetToolTip(this, "");
    }

    private string TipFor(int index)
    {
        if (index < 0 || index >= _steps.Length) return "";
        var s = _steps[index];
        string state = s.State switch
        {
            StepState.Pending => "in attesa",
            StepState.Running => "in corso",
            StepState.Done => "completato",
            StepState.Skipped => "non necessario",
            StepState.Warning => "completato con un avviso",
            StepState.Failed => "non riuscito",
            StepState.Cancelled => "annullato",
            _ => "",
        };
        var lines = new List<string> { $"{s.Title} — {state}" + (s.Elapsed is { } d && s.State != StepState.Skipped ? $" ({Short(d)})" : "") };
        lines.Add(Explain(s.Step));
        if (s.Log.Length > 0)
        {
            lines.Add("");
            lines.AddRange(s.Log.TakeLast(10));
        }
        return string.Join("\n", lines);
    }

    private static string Explain(ConnectStep step) => step switch
    {
        ConnectStep.Check => "Controlla computer, monitor scelti e modalità della connessione.",
        ConnectStep.Network => "Risolve il nome del computer e trova la scheda di rete da cui passa il traffico.",
        ConnectStep.Vpn => "Se il traffico non passa dalla VPN della connessione, la avvia e aspetta che sia attiva.",
        ConnectStep.Reach => "Controlla che il computer risponda sulla porta di Desktop remoto.",
        ConnectStep.Prepare => "Scrive le impostazioni (monitor, risorse locali) nel file .rdp della connessione.",
        ConnectStep.Launch => "Avvia Connessione Desktop remoto (mstsc) e rimette a posto Documenti\\Default.rdp.",
        _ => "",
    };
}

/// <summary>
/// Finestrella usata dai collegamenti sul desktop (--connect): mostra i passi della connessione, permette di
/// annullare e, se qualcosa va storto, spiega l'errore invece di chiudersi in silenzio.
/// </summary>
public sealed class ConnectWindow : Form
{
    private readonly ConnectionStore _store;
    private readonly RdpConnection _conn;
    private readonly StepsView _view = new() { Dock = DockStyle.Fill };
    private CancellationTokenSource? _cts;
    private bool _running, _closeWhenDone;

    public int ExitCode { get; private set; } = 1;

    public ConnectWindow(ConnectionStore store, RdpConnection conn)
    {
        _store = store;
        _conn = conn;
        Text = "Desktop Monitor · " + conn.Name;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        if (IconPainter.AppIcon is { } appIcon) Icon = appIcon;
        BackColor = Theme.P.Surface;
        Font = Theme.Body;
        ClientSize = new Size(880, _view.Height);
        Controls.Add(_view);

        _view.ActionButton.Click += (_, _) =>
        {
            if (_running) _cts?.Cancel();
            else Close();
        };
        _view.RetryButton.Click += async (_, _) => await RunAsync();
        Shown += async (_, _) => await RunAsync();
    }

    private ConnectProgress? _progress;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(this);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // non si chiude a metà: durante l'avvio di mstsc Documenti\Default.rdp va ancora rimesso a posto
        if (_running)
        {
            e.Cancel = true;
            _closeWhenDone = true;
            _cts?.Cancel();
        }
        base.OnFormClosing(e);
    }

    private async Task RunAsync()
    {
        if (_running) return;
        _running = true;
        _cts?.Dispose();
        var cts = _cts = new CancellationTokenSource();
        var progress = new ConnectProgress();
        _progress = progress;
        progress.Changed += snap =>
        {
            if (IsHandleCreated && !IsDisposed)
                try { BeginInvoke(() => { if (ReferenceEquals(progress, _progress)) _view.UpdateSteps(snap); }); }
                catch (InvalidOperationException) { }
        };
        _view.Begin(_conn.Name);
        try
        {
            await Task.Run(() =>
            {
                progress.Begin(ConnectStep.Check, "Rilevamento dei monitor…");
                var monitors = MonitorDetector.Detect();
                Launcher.Connect(_store, _conn, monitors.Monitors, progress, cts.Token);
            });
            int warnings = progress.Warnings;
            _view.UpdateSteps(progress.Snapshot());
            _view.Finish(StepsView.Outcome.Succeeded, warnings == 0 ? "Connessione avviata" : $"Connessione avviata con {warnings} avvisi");
            ExitCode = 0;
            _running = false;
            // con avvisi la finestra resta qualche secondo in più, per poterli leggere
            await Task.Delay(warnings == 0 ? 1500 : 8000);
            if (!_running && _view.State == StepsView.Outcome.Succeeded) Close();
        }
        catch (OperationCanceledException)
        {
            progress.Abort(cancelled: true, "annullato");
            _view.UpdateSteps(progress.Snapshot());
            _view.Finish(StepsView.Outcome.Cancelled, "Connessione annullata");
            ExitCode = 1;
        }
        catch (Exception ex)
        {
            var step = progress.Current;
            var info = ErrorInfo.Describe(ex);
            progress.Abort(cancelled: false, info.Message.Split('\n')[0]);
            _view.UpdateSteps(progress.Snapshot());
            _view.Finish(StepsView.Outcome.Failed, "Non riuscita: " + info.Message.Split('\n')[0]);
            ExitCode = 1;
            _running = false;
            if (!_closeWhenDone)
                ErrorDialog.Show(this, "Impossibile connettersi", ex,
                    step is { } st ? $"Connessione \"{_conn.Name}\" · passo non riuscito: {ConnectProgress.TitleOf(st)}" : $"Connessione \"{_conn.Name}\"");
            else ErrorLog.Write($"Connessione \"{_conn.Name}\"", ex);
        }
        finally
        {
            _running = false;
            if (_closeWhenDone) BeginInvoke(Close);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts?.Dispose();
        base.Dispose(disposing);
    }
}
