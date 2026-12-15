using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace DesktopMonitor;

/// <summary>File .rdp standard: righe "chiave:tipo:valore". Mantiene l'ordine e le chiavi sconosciute.</summary>
public class RdpFile
{
    private readonly List<(string key, string type, string value)> _lines = new();

    public static readonly string DefaultContent = string.Join("\r\n", new[]
    {
        "screen mode id:i:2", "use multimon:i:1", "session bpp:i:32", "compression:i:1",
        "keyboardhook:i:2", "audiomode:i:0", "audiocapturemode:i:0", "videoplaybackmode:i:1",
        "connection type:i:7", "networkautodetect:i:1", "bandwidthautodetect:i:1",
        "displayconnectionbar:i:1", "autoreconnection enabled:i:1", "redirectclipboard:i:1",
        "redirectprinters:i:0", "authentication level:i:2", "prompt for credentials:i:0",
        "negotiate security layer:i:1", "smart sizing:i:1", "dynamic resolution:i:1",
    });

    public static RdpFile Load(string path) =>
        Parse(File.Exists(path) ? File.ReadAllText(path) : DefaultContent);

    public static RdpFile Parse(string text)
    {
        var f = new RdpFile();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r', '\0');
            int a = line.IndexOf(':');
            int b = a < 0 ? -1 : line.IndexOf(':', a + 1);
            if (a <= 0 || b < 0) continue;
            f._lines.Add((line[..a], line[(a + 1)..b], line[(b + 1)..]));
        }
        return f;
    }

    public IReadOnlyList<(string key, string type, string value)> Lines => _lines;

    public string? Get(string key) =>
        _lines.Where(l => l.key.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(l => l.value).FirstOrDefault();

    public void Set(string key, string type, string value)
    {
        int i = _lines.FindIndex(l => l.key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) _lines[i] = (key, type, value); else _lines.Add((key, type, value));
    }

    public void SetInt(string key, int value) => Set(key, "i", value.ToString());
    public void SetString(string key, string value) => Set(key, "s", value);

    public void Remove(string key) =>
        _lines.RemoveAll(l => l.key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public void Save(string path)
    {
        var sb = new StringBuilder();
        foreach (var (k, t, v) in _lines) sb.Append(k).Append(':').Append(t).Append(':').Append(v).Append("\r\n");
        // un .rdp nascosto o di sola lettura non si può sovrascrivere: si tolgono quegli attributi
        if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
        // mstsc salva i .rdp in UTF-16 LE con BOM
        File.WriteAllText(path, sb.ToString(), Encoding.Unicode);
    }
}

public static class Launcher
{
    /// <summary>Scrive nel .rdp della connessione le impostazioni gestite dall'app (host, utente, monitor).</summary>
    public static void WriteRdp(RdpConnection c, IReadOnlyList<MonitorInfo> monitors)
    {
        var rdp = RdpFile.Load(c.RdpPath);
        rdp.SetString("full address", c.Host.Trim());
        if (string.IsNullOrWhiteSpace(c.User)) rdp.Remove("username");
        else rdp.SetString("username", c.User.Trim());

        var chosen = c.Monitors
            .Select(d => monitors.FirstOrDefault(m => m.DeviceName.Equals(d, StringComparison.OrdinalIgnoreCase)))
            .Where(m => m != null).Cast<MonitorInfo>().ToList();

        // risorse locali scelte nell'app (null = lascia il valore del file)
        void Flag(string key, bool? v) { if (v.HasValue) rdp.SetInt(key, v.Value ? 1 : 0); }
        Flag("redirectclipboard", c.Clipboard);
        Flag("redirectprinters", c.Printers);
        Flag("redirectsmartcards", c.SmartCards);
        Flag("redirectwebauthn", c.WebAuthn);
        if (c.Drives.HasValue) rdp.SetString("drivestoredirect", c.Drives.Value ? "*" : "");

        rdp.Remove("span monitors");
        switch (c.Mode)
        {
            case MonitorMode.All:
                rdp.SetInt("screen mode id", 2);
                rdp.SetInt("use multimon", 1);
                rdp.Remove("selectedmonitors");
                rdp.Remove("winposstr");
                break;

            case MonitorMode.Selected:
                if (chosen.Count == 0)
                    throw new InvalidOperationException("Seleziona almeno un monitor (oppure scegli \"Tutti i monitor\").");
                // il monitor "principale remoto" va per primo
                var ordered = chosen
                    .OrderByDescending(m => m.DeviceName.Equals(c.PrimaryMonitor, StringComparison.OrdinalIgnoreCase))
                    .ThenBy(m => m.MstscId);
                rdp.SetInt("screen mode id", 2);
                rdp.SetInt("use multimon", 1);
                rdp.SetString("selectedmonitors", string.Join(",", ordered.Select(m => m.MstscId)));
                rdp.Remove("winposstr");
                break;

            case MonitorMode.Window:
                var target = chosen.FirstOrDefault() ?? monitors.FirstOrDefault(m => m.IsWindowsPrimary) ?? monitors.First();
                int w = Math.Min(c.WindowWidth, target.Bounds.Width);
                int h = Math.Min(c.WindowHeight, target.Bounds.Height);
                int x = target.Bounds.Left + (target.Bounds.Width - w) / 2;
                int y = target.Bounds.Top + (target.Bounds.Height - h) / 2;
                rdp.SetInt("use multimon", 0);
                rdp.Remove("selectedmonitors");
                if (c.WindowFullScreen)
                {
                    // schermo intero su un solo monitor: mstsc lo apre sul monitor che contiene winposstr;
                    // la risoluzione remota è quella del monitor, la finestra serve quando si esce (Ctrl+Alt+Pausa)
                    rdp.SetInt("screen mode id", 2);
                    rdp.SetInt("desktopwidth", target.Bounds.Width);
                    rdp.SetInt("desktopheight", target.Bounds.Height);
                }
                else
                {
                    rdp.SetInt("screen mode id", 1);
                    rdp.SetInt("desktopwidth", w);
                    rdp.SetInt("desktopheight", h);
                }
                rdp.SetString("winposstr", $"0,1,{x},{y},{x + w},{y + h}");
                break;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(c.RdpPath)!);
        rdp.Save(c.RdpPath);
    }

    /// <summary>Copia un .rdp nella cartella dell'app come file normale (senza "nascosto"/"sola lettura").</summary>
    public static void CopyRdp(string source, string dest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
        File.Copy(source, dest, overwrite: true);
        File.SetAttributes(dest, FileAttributes.Normal);
    }

    /// <summary>Valore effettivo di una risorsa: quello scelto nell'app o, se non scelto, quello del file .rdp.</summary>
    public static bool Effective(RdpConnection c, bool? value, string key, bool fallback)
    {
        if (value.HasValue) return value.Value;
        try
        {
            if (!File.Exists(c.RdpPath)) return fallback;
            var v = RdpFile.Load(c.RdpPath).Get(key);
            if (v == null) return fallback;
            return key == "drivestoredirect" ? v.Trim().Length > 0 : v.Trim() == "1";
        }
        catch { return fallback; }
    }

    private static readonly object DefaultRdpLock = new();
    private static string DefaultRdpPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Default.rdp");

    /// <summary>
    /// Controlla che la connessione si possa avviare (computer indicato, monitor rilevati e scelti).
    /// Restituisce una descrizione breve della modalità, per l'avanzamento.
    /// </summary>
    public static string Validate(RdpConnection c, IReadOnlyList<MonitorInfo> monitors)
    {
        if (string.IsNullOrWhiteSpace(c.Host))
            throw new ConnectException("Non è indicato il computer a cui collegarsi.",
                "Scrivi il nome o l'indirizzo IP nel campo \"Computer\".");
        if (c.Mode != MonitorMode.All && monitors.Count == 0)
            throw new ConnectException("I monitor non sono ancora stati rilevati.",
                "Attendi la fine del rilevamento (barra di stato) oppure premi \"Rileva\", poi riprova.");

        var chosen = monitors.Where(m => c.Monitors.Contains(m.DeviceName, StringComparer.OrdinalIgnoreCase)).ToList();
        switch (c.Mode)
        {
            case MonitorMode.All:
                return monitors.Count > 0 ? $"tutti i monitor ({monitors.Count})" : "tutti i monitor";
            case MonitorMode.Selected:
                if (chosen.Count == 0)
                    throw new ConnectException(
                        c.Monitors.Count == 0 ? "Nessun monitor selezionato." : "Nessuno dei monitor scelti è collegato ora.",
                        "Fai clic su almeno un monitor nella disposizione oppure scegli \"Tutti i monitor\".");
                return chosen.Count == 1 ? "1 monitor a schermo intero" : $"{chosen.Count} monitor a schermo intero";
            default:
                return c.WindowFullScreen ? "un monitor a schermo intero" : $"finestra {c.WindowWidth}×{c.WindowHeight}";
        }
    }

    /// <summary>
    /// Avvia la connessione con il client standard di Windows (mstsc.exe) senza passare da un file .rdp,
    /// così Windows non mostra l'avviso "connessione remota sconosciuta" (che compare solo aprendo file .rdp).
    /// "mstsc /v:computer" usa le impostazioni di Documenti\Default.rdp: l'app ci copia per un attimo
    /// quelle della connessione e poi rimette il file com'era.
    /// Ogni fase viene segnalata a <paramref name="progress"/> (vedi <see cref="ConnectStep"/>); in caso di errore
    /// l'eccezione esce lasciando "in corso" il passo che non è riuscito.
    /// </summary>
    public static void Connect(ConnectionStore store, RdpConnection c, IReadOnlyList<MonitorInfo> monitors,
        ConnectProgress? progress = null, System.Threading.CancellationToken ct = default)
    {
        var pr = progress ?? new ConnectProgress();
        void Save()
        {
            try { store.Save(); }
            catch (Exception ex) { ErrorLog.Write("Salvataggio delle connessioni durante la connessione", ex); }
        }

        // 1. dati della connessione
        pr.Begin(ConnectStep.Check, "Controllo di computer e monitor…");
        pr.Done(Validate(c, monitors));
        ct.ThrowIfCancellationRequested();

        string host = c.Host.Trim();
        var (hostName, port) = Vpn.SplitHost(host);

        // 2. rete: indirizzo del computer e scheda da cui passa il traffico
        pr.Begin(ConnectStep.Network, $"Ricerca di {hostName}…");
        var (ip, adapter) = Vpn.Route(host);
        if (c.Vpn == null && adapter != null && Vpn.KnownVpn(adapter) is { } learned)
        {
            c.Vpn = learned;
            Save();
        }
        if (ip == null)
            pr.Warn(c.Vpn is null or Vpn.None
                ? $"il nome {hostName} non si risolve"
                : "nome non risolto: forse serve prima la VPN");
        else
            pr.Done(adapter != null ? $"{ip} tramite {adapter.Name}" : $"{ip} · nessuna rotta");
        ct.ThrowIfCancellationRequested();

        // 3. VPN: se serve e non è attiva, la si avvia e si aspetta che il computer sia raggiungibile
        string vpn = c.Vpn ?? Vpn.None;
        if (vpn == Vpn.None)
            pr.Skip(ConnectStep.Vpn, c.Vpn == null ? "nessuna VPN rilevata" : "non necessaria");
        else
        {
            string label = Vpn.Label(vpn);
            pr.Begin(ConnectStep.Vpn, $"Controllo della VPN {label}…");
            bool started = Vpn.EnsureConnected(vpn, host, pr.Detail, ct, c.VpnServer, c.VpnCertificate, cert =>
            {
                c.VpnCertificate = cert;
                Save();
            });
            pr.Done(started ? $"{label} attivata" : $"{label} già attiva");
        }
        ct.ThrowIfCancellationRequested();

        // 4. il computer risponde sulla porta di Desktop remoto? (se no si prova comunque: mstsc spiegherà)
        pr.Begin(ConnectStep.Reach, $"Verifica della porta {port}…");
        var sw = Stopwatch.StartNew();
        if (Vpn.PortOpen(host, 3000))
            pr.Done($"porta {port} aperta · {Math.Max(1, sw.ElapsedMilliseconds)} ms");
        else
            pr.Warn($"nessuna risposta sulla porta {port}: provo comunque");
        ct.ThrowIfCancellationRequested();

        // 5. file .rdp con monitor e risorse locali
        pr.Begin(ConnectStep.Prepare, "Scrittura delle impostazioni…");
        WriteRdp(c, monitors);
        pr.Done(Path.GetFileName(c.RdpPath) + " aggiornato");
        ct.ThrowIfCancellationRequested();

        // 6. avvio di mstsc con Default.rdp temporaneo
        pr.Begin(ConnectStep.Launch, "Avvio di mstsc.exe…");
        string launch;
        bool launchWarn = false;
        string? restoreProblem = null;
        lock (DefaultRdpLock)
        {
            string def = DefaultRdpPath;
            byte[]? original = File.Exists(def) ? File.ReadAllBytes(def) : null;
            FileAttributes attrs = original != null ? File.GetAttributes(def) : FileAttributes.Hidden | FileAttributes.Archive;

            // copia di sicurezza dell'originale (fatta una volta sola)
            if (original != null)
            {
                string bak = Path.Combine(ConnectionStore.Folder, "Default.rdp.originale");
                if (!File.Exists(bak)) File.WriteAllBytes(bak, original);
            }

            try
            {
                if (original != null) File.SetAttributes(def, FileAttributes.Normal);
                File.Copy(c.RdpPath, def, overwrite: true);

                Process? p;
                try
                {
                    p = Process.Start(new ProcessStartInfo("mstsc.exe", "/v:" + host) { UseShellExecute = true });
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    throw new ConnectException("Impossibile avviare Connessione Desktop remoto (mstsc.exe): " + ex.Message,
                        "Controlla che il client Desktop remoto di Windows sia presente e non bloccato da criteri aziendali.", ex);
                }
                launch = "mstsc avviato";
                // mstsc legge Default.rdp all'avvio: si aspetta che compaia la sua finestra
                if (p != null)
                {
                    pr.Detail("Attendo la finestra di Desktop remoto…");
                    var wait = Stopwatch.StartNew();
                    while (wait.ElapsedMilliseconds < 10000)
                    {
                        System.Threading.Thread.Sleep(150);
                        p.Refresh();
                        if (p.HasExited || p.MainWindowHandle != IntPtr.Zero) break;
                    }
                    if (p.HasExited && p.ExitCode != 0)
                    {
                        launch = $"mstsc si è chiuso subito (codice {p.ExitCode})";
                        launchWarn = true;
                    }
                    else if (p.HasExited || p.MainWindowHandle != IntPtr.Zero)
                        launch = "finestra di Desktop remoto aperta";
                    else
                        launch = "mstsc avviato, finestra non ancora visibile";
                    System.Threading.Thread.Sleep(1500);
                    p.Dispose();
                }
            }
            finally
            {
                // Default.rdp va rimesso com'era anche se l'avvio non è riuscito; un errore qui non deve
                // nascondere quello dell'avvio, quindi viene segnalato a parte
                try
                {
                    if (File.Exists(def)) File.SetAttributes(def, FileAttributes.Normal);
                    if (original != null)
                    {
                        File.WriteAllBytes(def, original);
                        File.SetAttributes(def, attrs);
                    }
                    else if (File.Exists(def))
                    {
                        File.Delete(def);
                    }
                }
                catch (Exception ex)
                {
                    restoreProblem = ex.Message;
                    ErrorLog.Write("Ripristino di Documenti\\Default.rdp", ex);
                }
            }
        }
        if (restoreProblem != null)
            pr.Warn("Default.rdp non ripristinato: copia in %APPDATA%\\DesktopMonitor");
        else if (launchWarn)
            pr.Warn(launch);
        else
            pr.Done(launch);
    }

    /// <summary>Apre la finestra standard di Windows per le opzioni avanzate del .rdp.</summary>
    public static Process? EditAdvanced(RdpConnection c, IReadOnlyList<MonitorInfo> monitors)
    {
        WriteRdp(c, monitors);
        var p = Process.Start(new ProcessStartInfo("mstsc.exe", $"/edit \"{c.RdpPath}\"") { UseShellExecute = true });
        if (p != null) p.EnableRaisingEvents = true;
        return p;
    }

    /// <summary>Crea un collegamento sul desktop che avvia direttamente questa connessione.</summary>
    public static string CreateDesktopShortcut(RdpConnection c)
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string safe = string.Concat(c.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        string lnk = Path.Combine(desktop, safe + ".lnk");
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Percorso eseguibile sconosciuto.");

        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell non disponibile.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic sc = shell.CreateShortcut(lnk);
        sc.TargetPath = exe;
        sc.Arguments = $"--connect \"{c.Id}\"";
        sc.WorkingDirectory = Path.GetDirectoryName(exe);
        sc.IconLocation = exe + ",0"; // icona dell'app
        sc.Description = $"Desktop remoto: {c.Name} ({c.Host})";
        sc.Save();
        return lnk;
    }
}
