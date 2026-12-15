using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;

namespace DesktopMonitor;

/// <summary>Registro degli errori in %APPDATA%\DesktopMonitor\errori.log (il precedente in errori.old.log).</summary>
public static class ErrorLog
{
    private static readonly object Lock = new();
    public static string FilePath => Path.Combine(ConnectionStore.Folder, "errori.log");

    public static void Write(string context, Exception? ex)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(ConnectionStore.Folder);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 512 * 1024)
                    File.Move(FilePath, Path.Combine(ConnectionStore.Folder, "errori.old.log"), overwrite: true);
                string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";
                File.AppendAllText(FilePath,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] v{version}  {context}\r\n{ex}\r\n\r\n", Encoding.UTF8);
            }
        }
        catch { /* il registro non deve mai causare altri errori */ }
    }

    /// <summary>Apre il registro in Esplora file, con il file selezionato.</summary>
    public static void Reveal()
    {
        try
        {
            if (File.Exists(FilePath))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{FilePath}\"") { UseShellExecute = true })?.Dispose();
            else
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ConnectionStore.Folder}\"") { UseShellExecute = true })?.Dispose();
        }
        catch { }
    }
}

/// <summary>Errore spiegato all'utente: cosa è successo e, se possibile, cosa fare.</summary>
public sealed record ErrorInfo(string Message, string? Hint)
{
    public static Exception Unwrap(Exception ex)
    {
        while (true)
        {
            if (ex is AggregateException { InnerExceptions.Count: 1 } ag) ex = ag.InnerExceptions[0];
            else if (ex is TargetInvocationException { InnerException: { } inner }) ex = inner;
            else return ex;
        }
    }

    public static ErrorInfo Describe(Exception ex)
    {
        ex = Unwrap(ex);
        return ex switch
        {
            ConnectException ce => new(ce.Message, ce.Hint),
            UnauthorizedAccessException => new(
                "Windows non permette di accedere a un file necessario:\n" + ex.Message,
                "Controlla che il file non sia di sola lettura o bloccato da un antivirus, poi riprova."),
            FileNotFoundException f => new(
                $"File non trovato: {f.FileName ?? ex.Message}",
                "Il file potrebbe essere stato spostato o eliminato."),
            DirectoryNotFoundException => new(
                "Cartella non trovata:\n" + ex.Message,
                "La cartella potrebbe essere stata spostata o eliminata."),
            IOException => new(
                "Un file necessario è in uso o non è accessibile:\n" + ex.Message,
                "Chiudi i programmi che potrebbero usarlo (per esempio un'altra finestra di Desktop remoto) e riprova."),
            // SocketException deriva da Win32Exception: va prima
            SocketException => new(
                "Errore di rete: " + ex.Message,
                "Controlla la connessione di rete e, se serve, la VPN."),
            Win32Exception { NativeErrorCode: 2 or 3 } => new(
                "Programma non trovato:\n" + ex.Message,
                "Controlla che il programma sia installato e riprova."),
            Win32Exception { NativeErrorCode: 1223 } => new("Operazione annullata.", null),
            Win32Exception => new(ex.Message, null),
            JsonException => new(
                "Il file delle connessioni è danneggiato.",
                "È stata conservata una copia del file in %APPDATA%\\DesktopMonitor."),
            InvalidOperationException or ArgumentException => new(ex.Message, null),
            _ => new(
                "Errore imprevisto: " + ex.Message,
                "I dettagli sono stati salvati nel registro degli errori."),
        };
    }
}

/// <summary>
/// Finestra di errore a tema: messaggio, suggerimento e dettagli tecnici (nascosti finché non servono),
/// con copia negli appunti e apertura del registro. Ogni errore mostrato viene anche scritto nel registro.
/// </summary>
public sealed class ErrorDialog : Form
{
    private const int W = 520;
    private static bool _showing;

    private ErrorDialog(string title, ErrorInfo info, Exception? ex, string? context)
    {
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        if (IconPainter.AppIcon is { } appIcon) Icon = appIcon;
        StartPosition = FormStartPosition.CenterParent;
        Text = title;
        BackColor = Theme.P.Surface;
        Font = Theme.Body;
        Padding = new Padding(24, 18, 24, 16);
        int inner = W - Padding.Horizontal;

        Label Para(string text, Font font, Color color, int top = 0)
        {
            int h = TextRenderer.MeasureText(text, font, new Size(inner, 2000), TextFormatFlags.WordBreak).Height;
            return new Label
            {
                Text = text, Font = font, ForeColor = color, Dock = DockStyle.Top, Height = h + top + 4,
                Padding = new Padding(0, top, 0, 0), UseMnemonic = false,
            };
        }

        var head = new Label
        {
            Text = "⚠  " + title, Dock = DockStyle.Top, Height = 36, ForeColor = Theme.Mix(Theme.Danger, Color.White, 0.25f), Font = Theme.Title,
        };
        var msg = Para(info.Message, Theme.Body, Theme.P.Text);
        var parts = new System.Collections.Generic.List<Control> { head };
        if (context != null) parts.Add(Para(context, Theme.Small, Theme.P.Muted));
        parts.Add(msg);
        if (info.Hint != null) parts.Add(Para("Cosa puoi fare: " + info.Hint, Theme.Small, Theme.Warn, top: 6));

        string details = BuildDetails(title, info, ex, context);
        var box = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false,
            Text = details, Dock = DockStyle.Top, Height = 150, Visible = false, BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.P.Bg, ForeColor = Theme.P.Muted, Font = new Font("Cascadia Mono", 8.25f),
        };
        var gap = new Panel { Dock = DockStyle.Top, Height = 10 };
        parts.Add(gap);
        parts.Add(box);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, BackColor = BackColor, Padding = new Padding(0, 8, 0, 0) };
        var ok = new ModernButton("OK", ButtonKind.Primary) { Margin = new Padding(8, 0, 0, 0) };
        ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        var copy = new ModernButton("Copia dettagli", ButtonKind.Secondary) { Margin = new Padding(8, 0, 0, 0) };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(details); copy.Text = "Copiati ✓"; }
            catch { copy.Text = "Appunti non disponibili"; }
        };
        var log = new ModernButton("Apri registro", ButtonKind.Ghost) { Margin = new Padding(8, 0, 0, 0) };
        log.Click += (_, _) => ErrorLog.Reveal();
        var more = new ModernButton("Dettagli tecnici", ButtonKind.Ghost) { Margin = new Padding(0) };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(copy);
        buttons.Controls.Add(log);
        if (ex != null) buttons.Controls.Add(more);
        AcceptButton = ok;
        CancelButton = ok;

        // Dock Top: l'ultimo aggiunto va più in alto
        for (int i = parts.Count - 1; i >= 0; i--) Controls.Add(parts[i]);
        Controls.Add(buttons);

        int baseH = Padding.Vertical + buttons.Height + gap.Height;
        foreach (var c in parts) if (c != box && c != gap) baseH += c.Height;
        ClientSize = new Size(W, Math.Max(180, baseH));
        more.Click += (_, _) =>
        {
            box.Visible = !box.Visible;
            more.Text = box.Visible ? "Nascondi dettagli" : "Dettagli tecnici";
            ClientSize = new Size(W, Math.Max(180, baseH) + (box.Visible ? box.Height : 0));
        };
    }

    private static string BuildDetails(string title, ErrorInfo info, Exception? ex, string? context)
    {
        var sb = new StringBuilder();
        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";
        sb.AppendLine($"Desktop Monitor {version} · {Environment.OSVersion.VersionString} · {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(title);
        if (context != null) sb.AppendLine(context);
        sb.AppendLine(info.Message);
        if (info.Hint != null) sb.AppendLine("Suggerimento: " + info.Hint);
        if (ex != null) { sb.AppendLine(); sb.AppendLine(ex.ToString()); }
        return sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n");
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(this);
    }

    /// <summary>Scrive l'errore nel registro e lo mostra spiegato. Restituisce la spiegazione usata.</summary>
    public static ErrorInfo Show(IWin32Window? owner, string title, Exception ex, string? context = null)
    {
        var info = ErrorInfo.Describe(ex);
        ErrorLog.Write(context != null ? $"{title} · {context}" : title, ex);
        ShowInfo(owner, title, info, ex, context);
        return info;
    }

    /// <summary>Mostra un errore già spiegato (senza eccezione, o già registrato).</summary>
    public static void ShowInfo(IWin32Window? owner, string title, ErrorInfo info, Exception? ex = null, string? context = null)
    {
        // un errore mentre si mostra un errore (es. durante il disegno) non deve aprire finestre a catena
        if (_showing) return;
        _showing = true;
        try
        {
            using var d = new ErrorDialog(title, info, ex, context);
            if (owner is Control { IsDisposed: true }) owner = null;
            d.ShowDialog(owner);
        }
        catch (Exception inner)
        {
            ErrorLog.Write("Impossibile mostrare la finestra di errore", inner);
            MessageBox.Show(info.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _showing = false; }
    }
}
