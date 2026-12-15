using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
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
    /// "mstsc /l" fa suonare a Windows l'avviso di notifica, quindi l'elenco letto viene salvato
    /// insieme alla disposizione dei monitor e riletto solo quando questa cambia o con
    /// <paramref name="force"/> (pulsante "Rileva").
    /// </summary>
    public static DetectionResult Detect(bool force = false)
    {
        var screens = Screen.AllScreens;
        string layout = LayoutKey(screens);
        List<(int id, Rectangle rect)>? mstsc = force ? null : MstscCache.Load(layout);
        string note;
        if (mstsc != null)
        {
            note = "ID letti da \"mstsc /l\" (salvati per questa disposizione dei monitor).";
        }
        else
        {
            try
            {
                mstsc = ReadMstscList();
                note = mstsc == null ? "Impossibile leggere \"mstsc /l\": ID stimati dall'ordine di Windows." : "ID letti da \"mstsc /l\".";
                if (mstsc != null) MstscCache.Save(layout, mstsc);
            }
            catch (Exception ex)
            {
                note = "Errore leggendo \"mstsc /l\" (" + ex.Message + "): ID stimati dall'ordine di Windows.";
            }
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

    /// <summary>Descrive la disposizione dei monitor (nome, posizione, dimensioni, principale).</summary>
    private static string LayoutKey(Screen[] screens) => string.Join(";", screens
        .Select(s => $"{s.DeviceName}={s.Bounds.X},{s.Bounds.Y},{s.Bounds.Width},{s.Bounds.Height}{(s.Primary ? ",P" : "")}")
        .OrderBy(x => x, StringComparer.Ordinal));

    private static int ParseDisplayNumber(string deviceName, int fallback)
    {
        var m = Regex.Match(deviceName, @"(\d+)$");
        return m.Success ? int.Parse(m.Groups[1].Value) : fallback;
    }

    /// <summary>
    /// Avvia "mstsc /l", legge il testo della finestra con UI Automation e la chiude.
    /// La finestra non si vede mai: mstsc parte nascosto e, prima di mostrarla (UI Automation
    /// legge solo finestre visibili), la si rende trasparente, fuori schermo e senza pulsante
    /// sulla barra delle applicazioni.
    /// </summary>
    private static List<(int id, Rectangle rect)>? ReadMstscList()
    {
        using var p = Process.Start(new ProcessStartInfo("mstsc.exe", "/l")
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
        if (p == null) return null;
        IntPtr hwnd = IntPtr.Zero;
        try
        {
            var sw = Stopwatch.StartNew();
            while (hwnd == IntPtr.Zero && sw.ElapsedMilliseconds < 6000)
            {
                Thread.Sleep(50);
                if (p.HasExited) return null;
                hwnd = FindDialog((uint)p.Id);
            }
            if (hwnd == IntPtr.Zero) return null;
            Cloak(hwnd);

            var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            while (sw.ElapsedMilliseconds < 6000)
            {
                var list = new List<(int, Rectangle)>();
                var texts = AutomationElement.FromHandle(hwnd).FindAll(TreeScope.Descendants, textCond);
                foreach (AutomationElement t in texts)
                {
                    foreach (Match m in LineRx.Matches(t.Current.Name ?? ""))
                    {
                        int l = int.Parse(m.Groups["l"].Value), top = int.Parse(m.Groups["t"].Value);
                        int r = int.Parse(m.Groups["r"].Value), b = int.Parse(m.Groups["b"].Value);
                        list.Add((int.Parse(m.Groups["id"].Value), Rectangle.FromLTRB(l, top, r + 1, b + 1)));
                    }
                }
                if (list.Count > 0) return list;
                Thread.Sleep(100);
            }
            return null;
        }
        finally
        {
            try
            {
                if (!p.HasExited)
                {
                    if (hwnd != IntPtr.Zero) PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    if (!p.WaitForExit(1500)) p.Kill();
                }
            }
            catch { /* già chiuso */ }
        }
    }

    /// <summary>Finestra di dialogo (classe #32770) di primo livello del processo indicato.</summary>
    private static IntPtr FindDialog(uint pid)
    {
        IntPtr found = IntPtr.Zero;
        var cls = new StringBuilder(64);
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint wp);
            if (wp != pid) return true;
            cls.Clear();
            GetClassName(h, cls, cls.Capacity);
            if (cls.ToString() != "#32770") return true;
            found = h;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Mostra la finestra in modo invisibile: trasparente, fuori schermo, senza attivarla.</summary>
    private static void Cloak(IntPtr hwnd)
    {
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, (ex | WS_EX_LAYERED | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW);
        SetLayeredWindowAttributes(hwnd, 0, 0, LWA_ALPHA);
        SetWindowPos(hwnd, IntPtr.Zero, -32000, -32000, 0, 0,
            SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_LAYERED = 0x80000;
    private const uint LWA_ALPHA = 0x2;
    private const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    private const uint WM_CLOSE = 0x0010;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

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

/// <summary>
/// Ultimo elenco letto da "mstsc /l", con la disposizione dei monitor a cui si riferisce
/// (%APPDATA%\DesktopMonitor\monitors.json).
/// </summary>
internal static class MstscCache
{
    private static readonly string FilePath = Path.Combine(ConnectionStore.Folder, "monitors.json");

    private sealed class Data
    {
        public string Layout { get; set; } = "";
        public List<Entry> Monitors { get; set; } = new();
    }

    private sealed class Entry
    {
        public int Id { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Right { get; set; }
        public int Bottom { get; set; }
    }

    public static List<(int id, Rectangle rect)>? Load(string layout)
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var d = JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath));
            if (d == null || d.Layout != layout || d.Monitors.Count == 0) return null;
            return d.Monitors.Select(m => (m.Id, Rectangle.FromLTRB(m.Left, m.Top, m.Right, m.Bottom))).ToList();
        }
        catch { return null; }
    }

    public static void Save(string layout, List<(int id, Rectangle rect)> list)
    {
        try
        {
            Directory.CreateDirectory(ConnectionStore.Folder);
            var d = new Data
            {
                Layout = layout,
                Monitors = list.Select(m => new Entry { Id = m.id, Left = m.rect.Left, Top = m.rect.Top, Right = m.rect.Right, Bottom = m.rect.Bottom }).ToList(),
            };
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { /* senza salvataggio si rilegge al prossimo avvio */ }
    }
}
