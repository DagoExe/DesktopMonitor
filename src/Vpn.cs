using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopMonitor;

public record VpnOption(string Key, string Label);

/// <summary>
/// VPN necessaria per raggiungere un computer. Prima di connettersi si controlla da quale scheda di rete
/// passa il traffico verso il computer: se non passa dalla VPN scelta, la VPN viene avviata e si aspetta
/// che sia attiva. Il controllo sul percorso (e non un semplice ping) serve perché la rete remota può avere
/// gli stessi indirizzi di quella di casa (es. 192.168.1.x): senza VPN si finirebbe su un altro computer.
/// </summary>
public static class Vpn
{
    public const string None = "none", Zyxel = "zyxel", Tailscale = "tailscale", RasPrefix = "ras:";

    private static string ProgramFilesX86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    private static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    public static string ZyxelExe => Path.Combine(ProgramFilesX86, "Zyxel", "ZyWALL SecuExtender", "SecuExtender.exe");
    public static string TailscaleExe => Path.Combine(ProgramFiles, "Tailscale", "tailscale.exe");

    /// <summary>Tempo massimo di attesa della VPN (con SecuExtender può servire digitare la password).</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    // ------------------------------------------------------------ elenco

    /// <summary>VPN disponibili su questo computer, più quelle già usate da qualche connessione.</summary>
    public static List<VpnOption> Available(IEnumerable<string?> inUse)
    {
        var list = new List<VpnOption> { new(None, "Nessuna") };
        if (File.Exists(ZyxelExe)) list.Add(new(Zyxel, "Zyxel SecuExtender"));
        if (File.Exists(TailscaleExe)) list.Add(new(Tailscale, "Tailscale"));
        foreach (var name in WindowsVpnProfiles()) list.Add(new(RasPrefix + name, name));
        foreach (var key in inUse.Where(k => !string.IsNullOrEmpty(k)).Distinct())
            if (list.All(o => o.Key != key)) list.Add(new(key!, Label(key)));
        return list;
    }

    public static string Label(string? key) => key switch
    {
        null or "" or None => "Nessuna",
        Zyxel => "Zyxel SecuExtender",
        Tailscale => "Tailscale",
        _ when key.StartsWith(RasPrefix) => key[RasPrefix.Length..],
        _ => key,
    };

    /// <summary>Profili VPN di Windows (Impostazioni › Rete › VPN), letti dalle rubriche rasphone.pbk.</summary>
    public static List<string> WindowsVpnProfiles()
    {
        var names = new List<string>();
        foreach (var folder in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                 })
        {
            string pbk = Path.Combine(folder, "Microsoft", "Network", "Connections", "Pbk", "rasphone.pbk");
            try
            {
                if (!File.Exists(pbk)) continue;
                foreach (var line in File.ReadLines(pbk))
                {
                    var t = line.Trim();
                    if (t.Length > 2 && t[0] == '[' && t[^1] == ']') names.Add(t[1..^1]);
                }
            }
            catch { }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ------------------------------------------------------------ controllo

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterfaceEx(byte[] destAddr, out uint bestIfIndex);

    /// <summary>Separa "computer:porta" (porta predefinita 3389, accetta anche [IPv6]:porta).</summary>
    public static (string host, int port) SplitHost(string raw)
    {
        string h = raw.Trim();
        int port = 3389;
        if (h.StartsWith('['))
        {
            int end = h.IndexOf(']');
            if (end > 0)
            {
                if (end + 2 < h.Length && h[end + 1] == ':' && int.TryParse(h[(end + 2)..], out var p6)) port = p6;
                return (h[1..end], port);
            }
        }
        int colon = h.IndexOf(':');
        if (colon > 0 && colon == h.LastIndexOf(':'))
        {
            if (int.TryParse(h[(colon + 1)..], out var p)) port = p;
            h = h[..colon];
        }
        return (h, port);
    }

    public static IPAddress? Resolve(string host)
    {
        if (IPAddress.TryParse(host, out var ip)) return ip;
        try
        {
            // un nome che si risolve solo con il DNS della VPN può far aspettare: si taglia a 3 secondi
            var t = Dns.GetHostAddressesAsync(host);
            if (!t.Wait(3000)) return null;
            return t.Result.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? t.Result.FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>Scheda di rete che Windows userebbe ora per raggiungere il computer (null se il nome non si risolve).</summary>
    public static NetworkInterface? RouteInterface(string rawHost) => Route(rawHost).adapter;

    /// <summary>Indirizzo del computer e scheda di rete da cui passerebbe il traffico (null dove non determinabili).</summary>
    public static (IPAddress? ip, NetworkInterface? adapter) Route(string rawHost)
    {
        var ip = Resolve(SplitHost(rawHost).host);
        if (ip == null) return (null, null);
        return (ip, InterfaceFor(ip));
    }

    private static NetworkInterface? InterfaceFor(IPAddress ip)
    {
        // sockaddr_in (16 byte) o sockaddr_in6 (28 byte), con la famiglia nei primi due byte
        var bytes = new byte[ip.AddressFamily == AddressFamily.InterNetworkV6 ? 28 : 16];
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            BitConverter.GetBytes((ushort)AddressFamily.InterNetwork).CopyTo(bytes, 0);
            ip.GetAddressBytes().CopyTo(bytes, 4);
        }
        else
        {
            BitConverter.GetBytes((ushort)AddressFamily.InterNetworkV6).CopyTo(bytes, 0);
            ip.GetAddressBytes().CopyTo(bytes, 8);
            BitConverter.GetBytes((uint)ip.ScopeId).CopyTo(bytes, 24);
        }
        if (GetBestInterfaceEx(bytes, out uint index) != 0) return null;

        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            try
            {
                var props = ni.GetIPProperties();
                int? idx = ip.AddressFamily == AddressFamily.InterNetwork
                    ? props.GetIPv4Properties()?.Index
                    : props.GetIPv6Properties()?.Index;
                if (idx == index) return ni;
            }
            catch (NetworkInformationException) { }
        }
        return null;
    }

    private static bool Matches(string key, NetworkInterface ni)
    {
        if (ni.OperationalStatus != OperationalStatus.Up) return false;
        return key switch
        {
            Zyxel => ni.Description.Contains("SecuExtender", StringComparison.OrdinalIgnoreCase),
            Tailscale => ni.Description.Contains("Tailscale", StringComparison.OrdinalIgnoreCase),
            _ when key.StartsWith(RasPrefix) => ni.Name.Equals(key[RasPrefix.Length..], StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    /// <summary>True se il traffico verso il computer passa già dalla VPN indicata.</summary>
    public static bool IsUp(string key, string host)
    {
        if (key == None) return true;
        if (RouteInterface(host) is { } ni && Matches(key, ni)) return true;
        if (!AdapterUp(key)) return false;
        // Rete di casa e rete remota con gli stessi indirizzi (es. 192.168.1.x): la rotta locale ha la metrica
        // più bassa e Windows passa a quella della VPN solo dopo che la richiesta ARP sulla rete di casa fallisce.
        // Senza traffico verso il computer quel controllo non avviene mai: lo si provoca con un ping.
        // Se a casa c'è davvero un dispositivo con quell'indirizzo, l'ARP riesce e la rotta resta locale (giusto).
        Probe(host);
        return RouteInterface(host) is { } again && Matches(key, again);
    }

    /// <summary>True se la scheda di rete della VPN è attiva (anche se la rotta verso il computer non passa da lì).</summary>
    private static bool AdapterUp(string key)
    {
        try { return NetworkInterface.GetAllNetworkInterfaces().Any(ni => Matches(key, ni)); }
        catch (NetworkInformationException) { return false; }
    }

    /// <summary>Manda un ping al computer (fa provare a Windows la rotta preferita, che se irraggiungibile viene scartata).</summary>
    private static void Probe(string rawHost)
    {
        var ip = Resolve(SplitHost(rawHost).host);
        if (ip == null) return;
        try
        {
            using var ping = new Ping();
            ping.Send(ip, 2000);
        }
        catch (PingException) { }
        catch (InvalidOperationException) { }
    }

    /// <summary>VPN da cui passa ora il traffico verso il computer (per configurarla da sola), oppure null.</summary>
    public static string? Detect(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || RouteInterface(host) is not { } ni) return null;
        return KnownVpn(ni);
    }

    /// <summary>VPN nota a cui appartiene la scheda di rete, oppure null.</summary>
    public static string? KnownVpn(NetworkInterface ni)
    {
        foreach (var key in new[] { Zyxel, Tailscale }.Concat(WindowsVpnProfiles().Select(n => RasPrefix + n)))
            if (Matches(key, ni)) return key;
        return null;
    }

    /// <summary>True se il computer accetta connessioni sulla porta di Desktop remoto entro il tempo indicato.</summary>
    public static bool PortOpen(string rawHost, int timeoutMs)
    {
        var (host, port) = SplitHost(rawHost);
        try
        {
            using var tcp = new TcpClient();
            return tcp.ConnectAsync(host, port).Wait(timeoutMs) && tcp.Connected;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------ avvio

    /// <summary>
    /// Se il computer non è raggiungibile attraverso la VPN indicata, la avvia e aspetta che sia attiva.
    /// Restituisce true se la VPN è stata avviata ora, false se era già attiva.
    /// </summary>
    /// <param name="trustedCertificate">Certificato del server VPN già accettato dall'utente (Zyxel), oppure null.</param>
    /// <param name="rememberCertificate">Chiamato quando l'utente accetta a mano un certificato e la VPN si attiva.</param>
    public static bool EnsureConnected(string key, string host, Action<string>? progress, CancellationToken ct,
        string? vpnServer = null, string? trustedCertificate = null, Action<string>? rememberCertificate = null)
    {
        if (key == None || IsUp(key, host)) return false;
        string label = Label(key);
        if (key == Zyxel && !File.Exists(ZyxelExe))
            throw new ConnectException("Zyxel SecuExtender non è installato su questo computer.",
                "Installa SecuExtender oppure scegli un'altra VPN nella connessione.");
        if (key == Tailscale && !File.Exists(TailscaleExe))
            throw new ConnectException("Tailscale non è installato su questo computer.",
                "Installa Tailscale oppure scegli un'altra VPN nella connessione.");
        progress?.Invoke($"{host} non passa dalla VPN {label}: avvio della VPN…");

        bool rehideZyxel = false;
        switch (key)
        {
            case Zyxel:
                rehideZyxel = ZyxelClient.Start(vpnServer, progress, ct);
                break;
            case Tailscale:
                progress?.Invoke("Esecuzione di \"tailscale up\"…");
                int code = RunHidden(TailscaleExe, "up", 30000);
                if (code != 0) progress?.Invoke(code < 0
                    ? "\"tailscale up\" non ha risposto entro 30 secondi: attendo comunque la VPN…"
                    : $"\"tailscale up\" ha restituito il codice {code}: attendo comunque la VPN…");
                break;
            default:
                if (key.StartsWith(RasPrefix)) StartWindowsVpn(key[RasPrefix.Length..], progress);
                break;
        }

        var sw = Stopwatch.StartNew();
        string last = "";
        string? manualCert = null;   // certificato mostrato all'utente perché lo accetti lui
        while (!IsUp(key, host))
        {
            ct.ThrowIfCancellationRequested();
            if (sw.Elapsed > Timeout)
            {
                bool adapterUp = AdapterUp(key);
                throw new ConnectException(
                    adapterUp
                        ? $"La VPN {label} è attiva, ma il traffico verso {host} non passa da lì (dopo {Timeout.TotalMinutes:0} minuti)."
                        : $"La VPN {label} non risulta attiva dopo {Timeout.TotalMinutes:0} minuti: {host} non è raggiungibile.",
                    adapterUp
                        ? "Probabilmente la rete di casa usa gli stessi indirizzi di quella remota e a casa esiste un dispositivo con lo stesso indirizzo: l'app si ferma per non aprire la sessione sul computer sbagliato. Cambia gli indirizzi della rete di casa o usa il nome del computer."
                        : key == Zyxel
                            ? "Controlla la finestra di SecuExtender: password, server e certificato. Poi premi Riprova."
                            : "Controlla che la VPN si colleghi (credenziali, rete), poi premi Riprova.");
            }
            if (key == Zyxel)
            {
                var (check, cert) = ZyxelClient.HandleCertificatePrompt(trustedCertificate);
                if (check == ZyxelClient.CertificateCheck.Accepted)
                    progress?.Invoke("Certificato del server VPN riconosciuto: accettato.");
                else if (check == ZyxelClient.CertificateCheck.NeedsUser && cert != manualCert)
                {
                    manualCert = cert;
                    progress?.Invoke(trustedCertificate == null
                        ? $"SecuExtender chiede di accettare il certificato del server ({cert}): se è il tuo firewall premi YES, le prossime volte lo farà l'app."
                        : $"ATTENZIONE: il certificato del server VPN ({cert}) è diverso da quello accettato in passato ({trustedCertificate}). Controlla prima di premere YES.");
                }
                if (ZyxelClient.StatusText() is { Length: > 0 } st && st != last)
                {
                    last = st;
                    progress?.Invoke($"VPN {label}: {st}");
                }
            }
            Thread.Sleep(1000);
        }
        // l'utente ha accettato a mano il certificato e la VPN è salita: le prossime volte lo accetta l'app
        if (manualCert != null && manualCert != trustedCertificate) rememberCertificate?.Invoke(manualCert);

        progress?.Invoke($"VPN {label} attiva: attendo che {host} risponda…");
        // dopo l'avvio della VPN le rotte possono impiegare qualche secondo: si attende la porta di Desktop remoto
        var wait = Stopwatch.StartNew();
        while (wait.ElapsedMilliseconds < 20000 && !PortOpen(host, 1500)) ct.ThrowIfCancellationRequested();

        if (rehideZyxel) ZyxelClient.Hide();
        return true;
    }

    private static int RunHidden(string exe, string args, int timeoutMs)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        });
        if (p == null) return -1;
        p.StandardOutput.ReadToEndAsync();
        p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs)) return -1;
        return p.ExitCode;
    }

    private static void StartWindowsVpn(string name, Action<string>? progress)
    {
        // rasdial usa le credenziali salvate nel profilo; se non bastano si apre la finestra standard di Windows
        int code = RunHidden("rasdial.exe", $"\"{name}\"", 60000);
        if (code == 0) return;
        progress?.Invoke($"Completa l'accesso alla VPN {name} nella finestra di Windows…");
        Process.Start(new ProcessStartInfo("rasphone.exe", $"-d \"{name}\"") { UseShellExecute = true })?.Dispose();
    }

    // ------------------------------------------------------------ password (Gestione credenziali)

    public static string CredentialTarget(string key) => "DesktopMonitor/VPN/" + key;

    /// <summary>Credenziali di SecuExtender: una voce per server (senza server, quella generica).</summary>
    public static string ZyxelCredentialTarget(string? server) =>
        string.IsNullOrWhiteSpace(server)
            ? CredentialTarget(Zyxel)
            : CredentialTarget(Zyxel) + "/" + server.Trim().ToLowerInvariant();

    /// <summary>Credenziali per il server indicato, oppure quelle generiche salvate senza server.</summary>
    public static (string user, string password)? ReadZyxelCredential(string? server) =>
        CredentialStore.ReadGeneric(ZyxelCredentialTarget(server)) ?? CredentialStore.ReadGeneric(CredentialTarget(Zyxel));
}

/// <summary>
/// Pilota il client Zyxel SecuExtender, che non ha opzioni da riga di comando: trova i suoi controlli per
/// nome (WM_GETCONTROLNAME, lo stesso meccanismo dei programmi di test per WinForms), inserisce le
/// credenziali salvate nell'app se i campi sono vuoti e preme "Connect".
/// </summary>
public static class ZyxelClient
{
    private const int SW_HIDE = 0, SW_RESTORE = 9;
    private const uint WM_SETTEXT = 0x000C, WM_GETTEXT = 0x000D, WM_GETTEXTLENGTH = 0x000E,
        WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, SMTO_ABORTIFHUNG = 0x0002;

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string s);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeoutText(IntPtr hwnd, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeoutBuf(IntPtr hwnd, uint msg, IntPtr w, StringBuilder l, uint flags, uint timeout, out IntPtr result);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern IntPtr VirtualAllocEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type, uint protect);
    [DllImport("kernel32.dll")] private static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type);
    [DllImport("kernel32.dll")] private static extern bool ReadProcessMemory(IntPtr proc, IntPtr addr, byte[] buf, IntPtr size, out IntPtr read);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private static Process? FindProcess() => Process.GetProcessesByName("SecuExtender").FirstOrDefault();

    /// <summary>Finestra principale di SecuExtender (anche se nascosta nell'area di notifica).</summary>
    private static IntPtr FindForm() => FindWindowWith("connect_btn", visibleOnly: false);

    /// <summary>Finestra di primo livello di SecuExtender che contiene il controllo indicato.</summary>
    private static IntPtr FindWindowWith(string controlName, bool visibleOnly)
    {
        using var p = FindProcess();
        if (p == null) return IntPtr.Zero;
        uint pid = (uint)p.Id;
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out uint wp);
            if (wp != pid || (visibleOnly && !IsWindowVisible(h))) return true;
            var cls = new StringBuilder(256);
            GetClassName(h, cls, cls.Capacity);
            if (!cls.ToString().StartsWith("WindowsForms10.Window", StringComparison.Ordinal)) return true;
            if (Controls(h).ContainsKey(controlName)) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public enum CertificateCheck { None, Accepted, NeedsUser }

    /// <summary>
    /// Avviso "This Connection is Untrusted" (certificato autofirmato del firewall). Si preme YES solo se il
    /// certificato è lo stesso già accettato una volta dall'utente; altrimenti si lascia decidere all'utente.
    /// </summary>
    public static (CertificateCheck result, string? certificate) HandleCertificatePrompt(string? trusted)
    {
        try
        {
            var form = FindWindowWith("subject_text", visibleOnly: true);
            if (form == IntPtr.Zero) return (CertificateCheck.None, null);
            var c = Controls(form);
            if (!c.TryGetValue("ok_btn", out var yes)) return (CertificateCheck.None, null);
            string subject = c.TryGetValue("subject_text", out var s) ? Text(s).Trim() : "";
            string issuer = c.TryGetValue("issuer_text", out var i) ? Text(i).Trim() : "";
            if (subject.Length == 0) return (CertificateCheck.None, null);
            string cert = subject + " | " + issuer;
            if (trusted != null && cert.Equals(trusted, StringComparison.Ordinal))
            {
                SetForegroundWindow(form);
                Thread.Sleep(150);
                Click(yes);
                Thread.Sleep(800);
                return (CertificateCheck.Accepted, cert);
            }
            return (CertificateCheck.NeedsUser, cert);
        }
        catch { return (CertificateCheck.None, null); }
    }

    /// <summary>Controlli della finestra per nome WinForms (es. "password_text", "connect_btn").</summary>
    private static Dictionary<string, IntPtr> Controls(IntPtr form)
    {
        var map = new Dictionary<string, IntPtr>(StringComparer.Ordinal);
        GetWindowThreadProcessId(form, out uint pid);
        uint msg = RegisterWindowMessage("WM_GETCONTROLNAME");
        IntPtr proc = OpenProcess(0x0008 | 0x0010 | 0x0020 | 0x0400, false, pid);
        if (proc == IntPtr.Zero) return map;
        const int size = 1024;
        IntPtr mem = VirtualAllocEx(proc, IntPtr.Zero, (UIntPtr)size, 0x3000, 0x04);
        try
        {
            if (mem == IntPtr.Zero) return map;
            var handles = new List<IntPtr> { form };
            EnumChildWindows(form, (c, _) => { handles.Add(c); return true; }, IntPtr.Zero);
            var buf = new byte[size];
            foreach (var h in handles)
            {
                Array.Clear(buf);
                SendMessageTimeout(h, msg, (IntPtr)(size / 2), mem, SMTO_ABORTIFHUNG, 1000, out _);
                if (!ReadProcessMemory(proc, mem, buf, (IntPtr)size, out _)) continue;
                string name = Encoding.Unicode.GetString(buf).Split('\0')[0];
                if (name.Length > 0) map.TryAdd(name, h);
            }
        }
        finally
        {
            if (mem != IntPtr.Zero) VirtualFreeEx(proc, mem, UIntPtr.Zero, 0x8000);
            CloseHandle(proc);
        }
        return map;
    }

    private static int TextLength(IntPtr h)
    {
        SendMessageTimeout(h, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 1000, out var r);
        return (int)r;
    }

    private static string Text(IntPtr h)
    {
        var sb = new StringBuilder(256);
        SendMessageTimeoutBuf(h, WM_GETTEXT, (IntPtr)sb.Capacity, sb, SMTO_ABORTIFHUNG, 1000, out _);
        return sb.ToString();
    }

    private static void SetText(IntPtr h, string text) =>
        SendMessageTimeoutText(h, WM_SETTEXT, IntPtr.Zero, text, SMTO_ABORTIFHUNG, 2000, out _);

    /// <summary>Clic al centro del controllo (la finestra deve essere visibile e in primo piano).</summary>
    private static void Click(IntPtr h)
    {
        GetClientRect(h, out var r);
        int x = (r.Right - r.Left) / 2, y = (r.Bottom - r.Top) / 2;
        var lp = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(h, WM_LBUTTONDOWN, (IntPtr)1, lp);
        PostMessage(h, WM_LBUTTONUP, IntPtr.Zero, lp);
    }

    private const uint WM_COMMAND = 0x0111, CB_SETCURSEL = 0x014E, CB_FINDSTRINGEXACT = 0x0158;
    private const int CBN_SELCHANGE = 1, CBN_EDITCHANGE = 5;

    /// <summary>Avvisa la finestra che contiene la casella combinata, come farebbe Windows dopo un'azione dell'utente.</summary>
    private static void NotifyCombo(IntPtr combo, int code)
    {
        var wParam = (IntPtr)((code << 16) | (GetDlgCtrlID(combo) & 0xFFFF));
        SendMessageTimeout(GetParent(combo), WM_COMMAND, wParam, combo, SMTO_ABORTIFHUNG, 2000, out _);
    }

    /// <summary>
    /// Sceglie il server nella casella di SecuExtender: se è già nell'elenco lo seleziona, altrimenti lo scrive.
    /// Restituisce true se il server è cambiato.
    /// </summary>
    private static bool SelectServer(IntPtr combo, string server)
    {
        server = server.Trim();
        if (Text(combo).Trim().Equals(server, StringComparison.OrdinalIgnoreCase)) return false;
        SendMessageTimeoutText(combo, CB_FINDSTRINGEXACT, (IntPtr)(-1), server, SMTO_ABORTIFHUNG, 2000, out var found);
        int index = (int)(long)found;
        if (index >= 0)
        {
            SendMessageTimeout(combo, CB_SETCURSEL, (IntPtr)index, IntPtr.Zero, SMTO_ABORTIFHUNG, 2000, out _);
            NotifyCombo(combo, CBN_SELCHANGE);
        }
        else
        {
            SetText(combo, server);
            NotifyCombo(combo, CBN_EDITCHANGE);
        }
        Thread.Sleep(200);
        return true;
    }

    /// <summary>Stato mostrato da SecuExtender (es. "Connected"), vuoto se non disponibile.</summary>
    public static string StatusText()
    {
        try
        {
            var form = FindForm();
            if (form == IntPtr.Zero) return "";
            return Controls(form).TryGetValue("status_text", out var h) ? Text(h).Trim() : "";
        }
        catch { return ""; }
    }

    public static void Hide()
    {
        var form = FindForm();
        if (form != IntPtr.Zero) ShowWindow(form, SW_HIDE);
    }

    /// <summary>
    /// Avvia SecuExtender se serve, ne mostra la finestra, compila le credenziali salvate e preme "Connect".
    /// Restituisce true se la finestra era nascosta (così, a VPN attiva, si può rimettere nell'area di notifica).
    /// </summary>
    public static bool Start(string? server, Action<string>? progress, CancellationToken ct)
    {
        if (FindProcess() is not { } running)
        {
            progress?.Invoke("Avvio di Zyxel SecuExtender…");
            Process.Start(new ProcessStartInfo(Vpn.ZyxelExe) { UseShellExecute = true })?.Dispose();
        }
        else running.Dispose();

        IntPtr form = IntPtr.Zero;
        var sw = Stopwatch.StartNew();
        while ((form = FindForm()) == IntPtr.Zero)
        {
            ct.ThrowIfCancellationRequested();
            if (sw.ElapsedMilliseconds > 20000)
                throw new ConnectException("La finestra di Zyxel SecuExtender non è comparsa entro 20 secondi.",
                    "Apri SecuExtender dall'area di notifica, controlla che funzioni e premi Riprova.");
            Thread.Sleep(300);
        }

        bool wasHidden = !IsWindowVisible(form);
        ShowWindow(form, SW_RESTORE);
        SetForegroundWindow(form);
        Thread.Sleep(500);

        var c = Controls(form);
        if (c.TryGetValue("login_b", out var loginTab)) { Click(loginTab); Thread.Sleep(300); }

        if (!c.TryGetValue("connect_btn", out var connect) || !c.TryGetValue("password_text", out var pass)
            || !c.TryGetValue("username_text", out var user))
        {
            progress?.Invoke("Premi \"Connect\" nella finestra di Zyxel SecuExtender…");
            return wasHidden;
        }

        // già in connessione: si aspetta e basta ("Connect" resta disattivato anche con i campi vuoti,
        // quindi lo stato si legge dal testo e non dal pulsante)
        string status = c.TryGetValue("status_text", out var st) ? Text(st).Trim() : "";
        if (status.StartsWith("Connecting", StringComparison.OrdinalIgnoreCase))
        {
            progress?.Invoke("Zyxel SecuExtender sta già stabilendo la connessione…");
            return wasHidden;
        }

        // server scelto per la connessione (vuoto = si lascia quello già selezionato in SecuExtender)
        bool serverChanged = false;
        if (!string.IsNullOrWhiteSpace(server) && c.TryGetValue("server_cmb", out var combo))
        {
            serverChanged = SelectServer(combo, server);
            if (serverChanged) progress?.Invoke($"Server VPN impostato su {server.Trim()}…");
        }

        var saved = Vpn.ReadZyxelCredential(server);
        if (saved is { } s)
        {
            // con un server diverso utente e password nei campi potrebbero essere di un altro server: si sostituiscono
            if ((serverChanged || TextLength(user) == 0) && !string.IsNullOrEmpty(s.user)) SetText(user, s.user);
            if ((serverChanged || TextLength(pass) == 0) && !string.IsNullOrEmpty(s.password)) SetText(pass, s.password);
        }

        // server cambiato e nessuna password salvata: i campi sono di un altro server, non si preme "Connect"
        bool canClick = !serverChanged || saved != null;
        if (canClick && TextLength(user) > 0 && TextLength(pass) > 0)
        {
            // il pulsante si attiva quando i campi sono compilati
            var wait = Stopwatch.StartNew();
            while (!IsWindowEnabled(connect) && wait.ElapsedMilliseconds < 3000) Thread.Sleep(100);
            SetForegroundWindow(form);
            Thread.Sleep(150);
            Click(connect);
            progress?.Invoke("Connessione VPN Zyxel SecuExtender in corso…");
        }
        else
        {
            progress?.Invoke(TextLength(user) == 0
                ? "Inserisci utente e password nella finestra di Zyxel SecuExtender e premi \"Connect\" (o salvali con \"Password VPN…\")"
                : "Inserisci la password nella finestra di Zyxel SecuExtender e premi \"Connect\" (o salvala con \"Password VPN…\")");
        }
        return wasHidden;
    }
}
