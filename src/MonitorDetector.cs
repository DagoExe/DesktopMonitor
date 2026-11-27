using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace DesktopMonitor;

public record MonitorInfo(
    int MstscId,          // ID usato da mstsc in "selectedmonitors"
    string DeviceName,    // \\.\DISPLAY1
    int DisplayNumber,    // numero mostrato da Windows (Impostazioni > Schermo)
    Rectangle Bounds,     // coordinate fisiche sul desktop virtuale
    bool IsWindowsPrimary)
{
    public string Label => $"Schermo {DisplayNumber}";
}

public record DetectionResult(List<MonitorInfo> Monitors, bool FromMstsc, string Note);

public static class MonitorDetector
{
    private static readonly Regex LineRx = new(
        @"(?<id>\d+)\s*:\s*(?<w>\d+)\s*x\s*(?<h>\d+)\s*;\s*\(\s*(?<l>-?\d+)\s*,\s*(?<t>-?\d+)\s*,\s*(?<r>-?\d+)\s*,\s*(?<b>-?\d+)\s*\)",
        RegexOptions.Compiled);

    /// <summary>
    /// Rileva i monitor e li associa agli ID di mstsc. Gli ID di mstsc non coincidono
    /// con i numeri di Windows, quindi si legge l'elenco reale da "mstsc /l"
    /// e lo si abbina ai monitor per coordinate.
    /// </summary>
    public static DetectionResult Detect()
    {
        var screens = Screen.AllScreens;
        List<(int id, Rectangle rect)>? mstsc = null;
        string note;
        try
        {
            mstsc = ReadMstscList();
            note = mstsc == null ? "Impossibile leggere \"mstsc /l\": ID stimati dall'ordine di Windows." : "ID letti da \"mstsc /l\".";
        }
        catch (Exception ex)
        {
            note = "Errore leggendo \"mstsc /l\" (" + ex.Message + "): ID stimati dall'ordine di Windows.";
        }

        var result = new List<MonitorInfo>();
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            int id = i;
            if (mstsc != null)
            {
                var match = mstsc.FirstOrDefault(m => m.rect.Left == s.Bounds.Left && m.rect.Top == s.Bounds.Top);
                if (match.rect != Rectangle.Empty) id = match.id;
            }
            result.Add(new MonitorInfo(id, s.DeviceName, ParseDisplayNumber(s.DeviceName, i + 1), s.Bounds, s.Primary));
        }
        return new DetectionResult(result.OrderBy(m => m.DisplayNumber).ToList(), mstsc != null, note);
    }

    private static int ParseDisplayNumber(string deviceName, int fallback)
    {
        var m = Regex.Match(deviceName, @"(\d+)$");
        return m.Success ? int.Parse(m.Groups[1].Value) : fallback;
    }

    /// <summary>Avvia "mstsc /l", legge il testo della finestra con UI Automation e la chiude.</summary>
    private static List<(int id, Rectangle rect)>? ReadMstscList()
    {
        using var p = Process.Start(new ProcessStartInfo("mstsc.exe", "/l") { UseShellExecute = true });
        if (p == null) return null;
        try
        {
            var cond = new PropertyCondition(AutomationElement.ProcessIdProperty, p.Id);
            AutomationElement? win = null;
            var sw = Stopwatch.StartNew();
            while (win == null && sw.ElapsedMilliseconds < 6000)
            {
                Thread.Sleep(100);
                win = AutomationElement.RootElement.FindFirst(TreeScope.Children, cond);
            }
            if (win == null) return null;

            var list = new List<(int, Rectangle)>();
            var texts = win.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            foreach (AutomationElement t in texts)
            {
                foreach (Match m in LineRx.Matches(t.Current.Name ?? ""))
                {
                    int l = int.Parse(m.Groups["l"].Value), top = int.Parse(m.Groups["t"].Value);
                    int r = int.Parse(m.Groups["r"].Value), b = int.Parse(m.Groups["b"].Value);
                    list.Add((int.Parse(m.Groups["id"].Value), Rectangle.FromLTRB(l, top, r + 1, b + 1)));
                }
            }
            return list.Count > 0 ? list : null;
        }
        finally
        {
            try
            {
                if (!p.HasExited)
                {
                    p.CloseMainWindow();
                    if (!p.WaitForExit(1500)) p.Kill();
                }
            }
            catch { /* già chiuso */ }
        }
    }

    /// <summary>True se i monitor formano un blocco unico (mstsc rifiuta selezioni non adiacenti).</summary>
    public static bool AreContiguous(IReadOnlyList<MonitorInfo> mons)
    {
        if (mons.Count <= 1) return true;
        var seen = new HashSet<int> { 0 };
        var queue = new Queue<int>(new[] { 0 });
        while (queue.Count > 0)
        {
            var a = mons[queue.Dequeue()].Bounds;
            for (int j = 0; j < mons.Count; j++)
            {
                if (seen.Contains(j)) continue;
                var b = mons[j].Bounds;
                bool touchX = (a.Right == b.Left || b.Right == a.Left) && a.Top < b.Bottom && b.Top < a.Bottom;
                bool touchY = (a.Bottom == b.Top || b.Bottom == a.Top) && a.Left < b.Right && b.Left < a.Right;
                if (touchX || touchY) { seen.Add(j); queue.Enqueue(j); }
            }
        }
        return seen.Count == mons.Count;
    }
}
