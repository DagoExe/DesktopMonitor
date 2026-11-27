using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopMonitor;

public enum MonitorMode
{
    /// <summary>Schermo intero sui monitor selezionati (use multimon + selectedmonitors).</summary>
    Selected,
    /// <summary>Schermo intero su tutti i monitor.</summary>
    All,
    /// <summary>Finestra aperta sul monitor selezionato.</summary>
    Window,
}

public class RdpConnection
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Nuova connessione";
    public string Host { get; set; } = "";
    public string User { get; set; } = "";
    public MonitorMode Mode { get; set; } = MonitorMode.Selected;

    /// <summary>Monitor scelti, salvati per nome dispositivo Windows (\\.\DISPLAY1, ...).</summary>
    public List<string> Monitors { get; set; } = new();

    /// <summary>Monitor da mettere per primo in selectedmonitors (facoltativo).</summary>
    public string? PrimaryMonitor { get; set; }

    // Risorse locali condivise con il computer remoto (null = usa il valore del file .rdp)
    public bool? Clipboard { get; set; }
    public bool? Printers { get; set; }
    public bool? Drives { get; set; }
    public bool? SmartCards { get; set; }
    public bool? WebAuthn { get; set; }

    /// <summary>
    /// VPN da attivare prima di connettersi: "none", "zyxel", "tailscale" o "ras:&lt;profilo&gt;".
    /// null = non ancora deciso: se il traffico verso il computer passa da una VPN nota, viene impostata da sola.
    /// </summary>
    public string? Vpn { get; set; }

    /// <summary>Server VPN da selezionare in Zyxel SecuExtender (vuoto = quello già scelto nel client).</summary>
    public string? VpnServer { get; set; }

    /// <summary>
    /// Certificato del server VPN ("soggetto | emittente") accettato a mano la prima volta: le volte successive
    /// l'avviso "This Connection is Untrusted" viene confermato dall'app solo se il certificato è identico.
    /// </summary>
    public string? VpnCertificate { get; set; }

    public int WindowWidth { get; set; } = 1600;
    public int WindowHeight { get; set; } = 900;

    /// <summary>
    /// Modalità "Finestra": la sessione si apre già a schermo intero sul monitor scelto
    /// (Ctrl+Alt+Pausa la riporta in finestra, con la dimensione indicata).
    /// </summary>
    public bool WindowFullScreen { get; set; }

    [JsonIgnore]
    public string RdpPath => Path.Combine(ConnectionStore.RdpFolder, Id + ".rdp");

    public override string ToString() => Name;
}

public class ConnectionStore
{
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopMonitor");
    public static readonly string RdpFolder = Path.Combine(Folder, "rdp");
    private static readonly string FilePath = Path.Combine(Folder, "connections.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Colore del quadrante scelto per l'interfaccia (verde, blu, marrone).</summary>
    public string Dial { get; set; } = "verde";

    public List<RdpConnection> Connections { get; set; } = new();

    public static ConnectionStore Load()
    {
        Directory.CreateDirectory(RdpFolder);
        if (!File.Exists(FilePath)) return new ConnectionStore();
        var store = JsonSerializer.Deserialize<ConnectionStore>(File.ReadAllText(FilePath), JsonOpts) ?? new ConnectionStore();
        store.Connections = store.Connections.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return store;
    }

    public void Save()
    {
        Directory.CreateDirectory(RdpFolder);
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
        File.Move(tmp, FilePath, overwrite: true);
    }
}
