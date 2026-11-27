using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DesktopMonitor;

// =====================================================================
//  Credenziali salvate da Desktop remoto (Gestione credenziali, TERMSRV/*)
//  Le password non vengono mai lette: si mostra solo se ce n'è una.
// =====================================================================

public record SavedCredential(string Target, string Host, string? User, int Type, int Persist, DateTime LastWritten, bool HasSecret)
{
    public string TypeText => Type switch
    {
        1 => "Generica",
        2 => "Password di dominio",
        _ => $"Tipo {Type}",
    };

    public string PersistText => Persist switch
    {
        1 => "Solo per questa sessione di Windows",
        2 => "Su questo computer",
        3 => "Su questo computer e nel profilo in roaming",
        _ => $"Modalità {Persist}",
    };
}

public static class CredentialStore
{
    private const uint CRED_TYPE_GENERIC = 1, CRED_TYPE_DOMAIN_PASSWORD = 2, CRED_PERSIST_LOCAL_MACHINE = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredEnumerateW")]
    private static extern bool CredEnumerate(string? filter, uint flags, out int count, out IntPtr credentials);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredWriteW")]
    private static extern bool CredWrite(ref CREDENTIAL credential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredDeleteW")]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    public static List<SavedCredential> List()
    {
        var result = new List<SavedCredential>();
        if (!CredEnumerate("TERMSRV/*", 0, out int count, out IntPtr ptr)) return result;
        try
        {
            for (int i = 0; i < count; i++)
            {
                var c = Marshal.PtrToStructure<CREDENTIAL>(Marshal.ReadIntPtr(ptr, i * IntPtr.Size));
                long ft = ((long)c.LastWritten.dwHighDateTime << 32) | (uint)c.LastWritten.dwLowDateTime;
                // per le password di dominio Windows non restituisce mai il segreto: la loro presenza basta
                bool secret = c.Type == CRED_TYPE_DOMAIN_PASSWORD || c.CredentialBlobSize > 0;
                result.Add(new SavedCredential(c.TargetName, HostDiscovery.Normalize(c.TargetName["TERMSRV/".Length..]),
                    c.UserName, (int)c.Type, (int)c.Persist, DateTime.FromFileTime(ft), secret));
            }
        }
        finally { CredFree(ptr); }
        return result;
    }

    public static SavedCredential? Find(string host)
    {
        string h = HostDiscovery.Normalize(host);
        return List().FirstOrDefault(c => c.Host == h);
    }

    /// <summary>Salva le credenziali come fa Desktop remoto ("Memorizza credenziali").</summary>
    public static void Save(string host, string user, string password)
    {
        string target = "TERMSRV/" + HostDiscovery.StripDefaultPort(host.Trim());
        IntPtr blob = Marshal.StringToCoTaskMemUni(password);
        try
        {
            var cred = new CREDENTIAL
            {
                Type = CRED_TYPE_DOMAIN_PASSWORD,
                TargetName = target,
                UserName = user,
                CredentialBlob = blob,
                CredentialBlobSize = (uint)(password.Length * 2),
                Persist = CRED_PERSIST_LOCAL_MACHINE,
            };
            if (!CredWrite(ref cred, 0))
                throw new InvalidOperationException("Windows non ha salvato le credenziali (errore " + Marshal.GetLastWin32Error() + ").");
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(blob); }
    }

    public static void Delete(SavedCredential c)
    {
        if (!CredDelete(c.Target, (uint)c.Type, 0))
            throw new InvalidOperationException("Windows non ha rimosso le credenziali (errore " + Marshal.GetLastWin32Error() + ").");
    }

    // ---- credenziali "generiche" dell'app (es. password della VPN), protette da Windows con l'account utente

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredReadW")]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    public static void SaveGeneric(string target, string user, string password)
    {
        IntPtr blob = Marshal.StringToCoTaskMemUni(password);
        try
        {
            var cred = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = target,
                UserName = user,
                CredentialBlob = blob,
                CredentialBlobSize = (uint)(password.Length * 2),
                Persist = CRED_PERSIST_LOCAL_MACHINE,
            };
            if (!CredWrite(ref cred, 0))
                throw new InvalidOperationException("Windows non ha salvato le credenziali (errore " + Marshal.GetLastWin32Error() + ").");
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(blob); }
    }

    public static (string user, string password)? ReadGeneric(string target)
    {
        if (!CredRead(target, CRED_TYPE_GENERIC, 0, out IntPtr ptr)) return null;
        try
        {
            var c = Marshal.PtrToStructure<CREDENTIAL>(ptr);
            string pw = c.CredentialBlobSize > 0 ? Marshal.PtrToStringUni(c.CredentialBlob, (int)c.CredentialBlobSize / 2) : "";
            return (c.UserName ?? "", pw);
        }
        finally { CredFree(ptr); }
    }

    /// <summary>Utente salvato, oppure null se non ci sono credenziali.</summary>
    public static string? GenericUser(string target) => ReadGeneric(target)?.user;

    public static void DeleteGeneric(string target) => CredDelete(target, CRED_TYPE_GENERIC, 0);
}

// =====================================================================
//  Cronologia degli accessi dal registro eventi del client Desktop remoto
// =====================================================================

public enum SessionOutcome { Connected, Failed, Running, Unknown }

public record RdpSession(DateTime Start, string Server, DateTime? ConnectedAt, DateTime? End,
    int? Reason, string? Domain, int? SessionId, SessionOutcome Outcome)
{
    public TimeSpan? Duration => ConnectedAt.HasValue && End.HasValue ? End - ConnectedAt : null;
}

public static class RdpHistory
{
    private const string LogName = "Microsoft-Windows-TerminalServices-RDPClient/Operational";

    public static DateTime? OldestEvent { get; private set; }

    public static List<RdpSession> Read()
    {
        var events = new List<(long rec, DateTime time, int id, int pid, IList<EventProperty> props)>();
        var query = new EventLogQuery(LogName, PathType.LogName,
            "*[System[(EventID=1024 or EventID=1025 or EventID=1026 or EventID=1027)]]");
        using (var reader = new EventLogReader(query))
        {
            for (var e = reader.ReadEvent(); e != null; e = reader.ReadEvent())
            {
                using (e)
                {
                    events.Add((e.RecordId ?? 0, e.TimeCreated ?? DateTime.MinValue, e.Id, e.ProcessId ?? 0, e.Properties));
                }
            }
        }
        try
        {
            using var log = new EventLogReader(new EventLogQuery(LogName, PathType.LogName));
            using var first = log.ReadEvent();
            OldestEvent = first?.TimeCreated;
        }
        catch { OldestEvent = events.Count > 0 ? events.Min(e => e.time) : null; }

        var running = new HashSet<int>(Process.GetProcessesByName("mstsc").Select(p => p.Id));
        var sessions = new List<RdpSession>();
        foreach (var group in events.GroupBy(e => e.pid))
        {
            RdpSession? cur = null;
            void Close(SessionOutcome outcome, DateTime? end, int? reason)
            {
                if (cur == null) return;
                sessions.Add(cur with { Outcome = outcome, End = end, Reason = reason });
                cur = null;
            }

            foreach (var e in group.OrderBy(e => e.rec))
            {
                switch (e.id)
                {
                    case 1024: // tentativo di connessione
                        if (cur != null) Close(cur.ConnectedAt.HasValue ? SessionOutcome.Unknown : SessionOutcome.Failed, null, null);
                        string server = e.props.Count > 1 ? e.props[1].Value?.ToString() ?? "" : "";
                        cur = new RdpSession(e.time, server, null, null, null, null, null, SessionOutcome.Unknown);
                        break;
                    case 1025: // connesso
                        if (cur != null && cur.ConnectedAt == null) cur = cur with { ConnectedAt = e.time };
                        break;
                    case 1027: // accesso al dominio con sessione
                        if (cur != null)
                        {
                            string? dom = e.props.Count > 0 ? e.props[0].Value?.ToString() : null;
                            int? sid = e.props.Count > 1 && int.TryParse(e.props[1].Value?.ToString(), out var s) ? s : null;
                            cur = cur with { Domain = dom, SessionId = sid, ConnectedAt = cur.ConnectedAt ?? e.time };
                        }
                        break;
                    case 1026: // disconnesso
                        if (cur == null) break;
                        int reason = e.props.Count > 1 && int.TryParse(e.props[1].Value?.ToString(), out var r) ? r : -1;
                        // 263: negoziazione di sicurezza ripetuta prima dell'accesso, la connessione prosegue
                        if (reason == 263 && cur.ConnectedAt == null) break;
                        Close(cur.ConnectedAt.HasValue ? SessionOutcome.Connected : SessionOutcome.Failed, e.time, reason);
                        break;
                }
            }
            if (cur != null)
                Close(running.Contains(group.Key) && cur.ConnectedAt.HasValue ? SessionOutcome.Running : SessionOutcome.Unknown, null, null);
        }
        return sessions.OrderByDescending(s => s.Start).ToList();
    }

    public static string ReasonText(int? code) => code switch
    {
        null => "",
        1 => "chiusa da te",
        2 => "chiusa dall'utente remoto",
        3 => "chiusa dal computer remoto",
        260 => "nome del computer non trovato",
        263 => "autenticazione interrotta",
        264 => "tempo scaduto",
        516 => "computer non raggiungibile",
        520 => "computer non trovato",
        772 => "errore di rete",
        1796 => "tempo scaduto",
        2055 => "accesso non riuscito: credenziali errate",
        2308 => "connessione persa",
        3335 => "account bloccato",
        3847 => "password scaduta",
        _ => $"codice {code}",
    };

    /// <summary>Motivo con il codice tra parentesi (senza ripeterlo se il motivo non è noto).</summary>
    public static string ReasonWithCode(int? code)
    {
        string t = ReasonText(code);
        return code == null || t.StartsWith("codice", StringComparison.Ordinal) ? t : $"{t} (codice {code})";
    }
}

// =====================================================================
//  Computer usati in passato con Desktop remoto ma non ancora nell'app
// =====================================================================

public record FoundHost(string Host, string? User, List<string> Sources);

public static class HostDiscovery
{
    public static string StripDefaultPort(string host) =>
        host.EndsWith(":3389", StringComparison.Ordinal) ? host[..^5] : host;

    public static string Normalize(string host) => StripDefaultPort(host.Trim().ToLowerInvariant());

    public static List<FoundHost> Find(IEnumerable<RdpConnection> existing)
    {
        var known = new HashSet<string>(existing.Select(c => Normalize(c.Host)));
        var found = new Dictionary<string, FoundHost>();

        void Add(string host, string? user, string source)
        {
            if (string.IsNullOrWhiteSpace(host)) return;
            string key = Normalize(host);
            if (known.Contains(key)) return;
            if (!found.TryGetValue(key, out var f))
            {
                f = new FoundHost(StripDefaultPort(host.Trim()), null, new List<string>());
                found[key] = f;
            }
            if (string.IsNullOrWhiteSpace(f.User) && !string.IsNullOrWhiteSpace(user)) found[key] = f = f with { User = user };
            if (!f.Sources.Contains(source)) f.Sources.Add(source);
        }

        try
        {
            foreach (var c in CredentialStore.List())
                Add(c.Target["TERMSRV/".Length..], c.User, "credenziali salvate");
        }
        catch { }

        try
        {
            using var mru = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Terminal Server Client\Default");
            if (mru != null)
                foreach (var name in mru.GetValueNames().Where(n => n.StartsWith("MRU", StringComparison.OrdinalIgnoreCase)))
                    Add(mru.GetValue(name)?.ToString() ?? "", null, "elenco recenti di Desktop remoto");

            using var servers = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Terminal Server Client\Servers");
            if (servers != null)
                foreach (var name in servers.GetSubKeyNames())
                {
                    using var k = servers.OpenSubKey(name);
                    Add(name, k?.GetValue("UsernameHint")?.ToString(), "elenco recenti di Desktop remoto");
                }
        }
        catch { }

        return found.Values.OrderBy(f => f.Host, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private const string ClientKey = @"Software\Microsoft\Terminal Server Client";

    /// <summary>Elenco leggibile di cosa verrebbe rimosso da Windows per questo computer.</summary>
    public static List<string> DescribeRemoval(string host)
    {
        string key = Normalize(host);
        var items = new List<string>();
        try
        {
            foreach (var c in CredentialStore.List().Where(c => c.Host == key))
                items.Add($"credenziali salvate {c.Target}" + (string.IsNullOrWhiteSpace(c.User) ? "" : $" ({c.User})"));
        }
        catch { }
        using (var mru = Registry.CurrentUser.OpenSubKey(ClientKey + @"\Default"))
        {
            if (mru != null && mru.GetValueNames().Any(n => n.StartsWith("MRU", StringComparison.OrdinalIgnoreCase) && Normalize(mru.GetValue(n)?.ToString() ?? "") == key))
                items.Add("voce nell'elenco dei computer recenti di Desktop remoto");
        }
        using (var servers = Registry.CurrentUser.OpenSubKey(ClientKey + @"\Servers"))
        {
            foreach (var name in servers?.GetSubKeyNames().Where(n => Normalize(n) == key) ?? Enumerable.Empty<string>())
            {
                using var k = servers!.OpenSubKey(name);
                items.Add(k?.GetValue("CertHash") != null
                    ? "utente suggerito e certificato del server già accettato"
                    : "utente suggerito per questo computer");
            }
        }
        return items;
    }

    /// <summary>
    /// Rimuove da Windows tutto ciò che Desktop remoto ricorda di questo computer:
    /// credenziali TERMSRV/, voce nell'elenco recenti (MRU) e chiave Servers\&lt;computer&gt;.
    /// </summary>
    public static int Remove(string host)
    {
        string key = Normalize(host);
        int removed = 0;

        foreach (var c in CredentialStore.List().Where(c => c.Host == key))
        {
            CredentialStore.Delete(c);
            removed++;
        }

        using (var mru = Registry.CurrentUser.OpenSubKey(ClientKey + @"\Default", writable: true))
        {
            if (mru != null)
            {
                var names = mru.GetValueNames()
                    .Where(n => n.StartsWith("MRU", StringComparison.OrdinalIgnoreCase) && int.TryParse(n[3..], out _))
                    .OrderBy(n => int.Parse(n[3..])).ToList();
                var values = names.Select(n => mru.GetValue(n)?.ToString() ?? "").ToList();
                var keep = values.Where(v => Normalize(v) != key).ToList();
                if (keep.Count != values.Count)
                {
                    // riscrive MRU0..MRUn senza buchi, come li tiene Desktop remoto
                    foreach (var n in names) mru.DeleteValue(n, throwOnMissingValue: false);
                    for (int i = 0; i < keep.Count; i++) mru.SetValue("MRU" + i, keep[i], RegistryValueKind.String);
                    removed += values.Count - keep.Count;
                }
            }
        }

        using (var servers = Registry.CurrentUser.OpenSubKey(ClientKey + @"\Servers", writable: true))
        {
            if (servers != null)
                foreach (var name in servers.GetSubKeyNames().Where(n => Normalize(n) == key))
                {
                    servers.DeleteSubKeyTree(name, throwOnMissingSubKey: false);
                    removed++;
                }
        }
        return removed;
    }
}

// =====================================================================
//  Descrizioni in italiano delle impostazioni .rdp più comuni
// =====================================================================

public static class RdpKeyInfo
{
    private static readonly Dictionary<string, string> Desc = new(StringComparer.OrdinalIgnoreCase)
    {
        ["full address"] = "Computer remoto",
        ["username"] = "Utente",
        ["domain"] = "Dominio",
        ["screen mode id"] = "Modalità schermo",
        ["use multimon"] = "Usa più monitor",
        ["selectedmonitors"] = "Monitor scelti (ID mstsc)",
        ["span monitors"] = "Estendi su più monitor (span)",
        ["desktopwidth"] = "Larghezza desktop",
        ["desktopheight"] = "Altezza desktop",
        ["session bpp"] = "Profondità colore (bit)",
        ["winposstr"] = "Posizione della finestra",
        ["smart sizing"] = "Adatta il desktop alla finestra",
        ["dynamic resolution"] = "Risoluzione dinamica",
        ["desktopscalefactor"] = "Ridimensionamento (%)",
        ["compression"] = "Compressione",
        ["keyboardhook"] = "Combinazioni di tasti Windows",
        ["audiomode"] = "Audio del computer remoto",
        ["audiocapturemode"] = "Registrazione audio (microfono)",
        ["videoplaybackmode"] = "Riproduzione video ottimizzata",
        ["connection type"] = "Tipo di connessione",
        ["networkautodetect"] = "Rileva automaticamente la rete",
        ["bandwidthautodetect"] = "Rileva automaticamente la banda",
        ["displayconnectionbar"] = "Barra di connessione a schermo intero",
        ["pinconnectionbar"] = "Barra di connessione fissa",
        ["enableworkspacereconnect"] = "Riconnessione workspace",
        ["remoteappmousemoveinject"] = "Movimento mouse RemoteApp",
        ["disable wallpaper"] = "Disattiva sfondo",
        ["allow font smoothing"] = "Smussatura caratteri",
        ["allow desktop composition"] = "Composizione desktop",
        ["disable full window drag"] = "Disattiva trascinamento con contenuto",
        ["disable menu anims"] = "Disattiva animazioni dei menu",
        ["disable themes"] = "Disattiva temi",
        ["disable cursor setting"] = "Disattiva impostazioni cursore",
        ["bitmapcachepersistenable"] = "Cache bitmap persistente",
        ["redirectprinters"] = "Condividi stampanti",
        ["redirectlocation"] = "Condividi posizione",
        ["redirectcomports"] = "Condividi porte seriali",
        ["redirectsmartcards"] = "Condividi smart card / Windows Hello",
        ["redirectwebauthn"] = "Condividi WebAuthn (passkey)",
        ["redirectclipboard"] = "Condividi appunti",
        ["redirectposdevices"] = "Condividi dispositivi POS",
        ["drivestoredirect"] = "Unità condivise",
        ["devicestoredirect"] = "Dispositivi condivisi",
        ["camerastoredirect"] = "Fotocamere condivise",
        ["usbdevicestoredirect"] = "Dispositivi USB condivisi",
        ["autoreconnection enabled"] = "Riconnessione automatica",
        ["authentication level"] = "Verifica identità del server",
        ["prompt for credentials"] = "Chiedi sempre le credenziali",
        ["promptcredentialonce"] = "Chiedi le credenziali una volta (gateway)",
        ["negotiate security layer"] = "Negozia livello di sicurezza",
        ["enablecredsspsupport"] = "Autenticazione a livello di rete (CredSSP)",
        ["remoteapplicationmode"] = "Modalità RemoteApp",
        ["alternate shell"] = "Programma all'avvio",
        ["shell working directory"] = "Cartella di lavoro",
        ["gatewayhostname"] = "Gateway Desktop remoto",
        ["gatewayusagemethod"] = "Uso del gateway",
        ["gatewaycredentialssource"] = "Credenziali del gateway",
        ["gatewayprofileusagemethod"] = "Profilo del gateway",
        ["gatewaybrokeringtype"] = "Tipo di brokering del gateway",
        ["use redirection server name"] = "Usa nome server di reindirizzamento",
        ["rdgiskdcproxy"] = "Gateway come proxy KDC",
        ["kdcproxyname"] = "Proxy KDC",
        ["enablerdsaadauth"] = "Accesso con Microsoft Entra ID",
        ["administrative session"] = "Sessione amministrativa (console)",
        ["server port"] = "Porta del server",
    };

    private static readonly HashSet<string> Booleans = new(StringComparer.OrdinalIgnoreCase)
    {
        "use multimon", "span monitors", "smart sizing", "dynamic resolution", "networkautodetect", "bandwidthautodetect",
        "displayconnectionbar", "pinconnectionbar", "enableworkspacereconnect", "remoteappmousemoveinject", "disable wallpaper",
        "allow font smoothing", "allow desktop composition", "disable full window drag", "disable menu anims", "disable themes",
        "disable cursor setting", "bitmapcachepersistenable", "redirectprinters", "redirectlocation", "redirectcomports",
        "redirectsmartcards", "redirectwebauthn", "redirectclipboard", "redirectposdevices", "autoreconnection enabled",
        "prompt for credentials", "promptcredentialonce", "negotiate security layer", "enablecredsspsupport",
        "remoteapplicationmode", "use redirection server name", "rdgiskdcproxy", "enablerdsaadauth", "administrative session",
        "videoplaybackmode", "compression",
    };

    public static string Describe(string key) => Desc.TryGetValue(key, out var d) ? d : key;
    public static bool IsKnown(string key) => Desc.ContainsKey(key);

    public static string Format(string key, string type, string value)
    {
        if (key.StartsWith("password", StringComparison.OrdinalIgnoreCase)) return "●●●●●● (cifrata)";
        if (type == "i" && Booleans.Contains(key)) return value == "1" ? "sì" : value == "0" ? "no" : value;
        return key.ToLowerInvariant() switch
        {
            "screen mode id" => value == "2" ? "schermo intero" : value == "1" ? "finestra" : value,
            "audiomode" => value switch { "0" => "riproduci su questo computer", "1" => "riproduci sul computer remoto", "2" => "non riprodurre", _ => value },
            "audiocapturemode" => value == "1" ? "registra da questo computer" : value == "0" ? "non registrare" : value,
            "keyboardhook" => value switch { "0" => "su questo computer", "1" => "sul computer remoto", "2" => "solo a schermo intero", _ => value },
            "authentication level" => value switch { "0" => "connetti senza avviso", "1" => "non connettere se fallisce", "2" => "avvisa se fallisce", "3" => "nessun requisito", _ => value },
            "connection type" => value switch { "1" => "modem", "2" => "banda larga bassa", "3" => "satellite", "4" => "banda larga alta", "5" => "WAN", "6" => "LAN", "7" => "rilevamento automatico", _ => value },
            "gatewayusagemethod" => value switch { "0" => "non usare", "1" => "usa sempre", "2" => "se necessario", "3" => "predefinito", "4" => "rileva automaticamente", _ => value },
            "drivestoredirect" => value.Length == 0 ? "nessuna" : value == "*" ? "tutte" : value,
            _ => value.Length == 0 ? "—" : value,
        };
    }
}
