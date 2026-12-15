using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DesktopMonitor;

public partial class MainForm : Form
{
    // glifi Segoe Fluent Icons
    private const string GAdd = "", GImport = "", GCopy = "", GDelete = "",
        GPlay = "", GSettings = "", GLink = "", GMonitor = "", GRefresh = "";

    private readonly ConnectionStore _store;
    private List<MonitorInfo> _monitors = new();
    private bool _loading;

    private readonly HeaderBar _header = new();
    private readonly StatusBar _status = new();
    private readonly StepsView _steps = new() { Dock = DockStyle.Bottom, Visible = false };
    private readonly Timer _stepsHide = new() { Interval = 12000 };
    private readonly ConnectionList _list = new() { Dock = DockStyle.Fill };
    private readonly InputField _name = new("Nome della connessione", font: Theme.Heading) { Dock = DockStyle.Fill };
    private readonly InputField _host = new("es. 192.168.1.45 oppure pc-ufficio") { Dock = DockStyle.Fill };
    private readonly InputField _user = new("facoltativo, es. DOMINIO\\utente") { Dock = DockStyle.Fill };
    private readonly Segmented _mode = new("Monitor selezionati", "Tutti i monitor", "Finestra") { Width = 480, Margin = Padding.Empty };
    private readonly InputField _winW = new(numeric: true) { Width = 78, Margin = new Padding(0) };
    private readonly InputField _winH = new(numeric: true) { Width = 78, Margin = new Padding(0) };
    private readonly FlowLayoutPanel _winSize = new() { AutoSize = true, WrapContents = false, Margin = new Padding(16, 0, 0, 0) };
    private readonly ToggleChip _winFull = new("Schermo intero") { Margin = new Padding(16, 4, 0, 0) };
    private readonly MonitorLayoutControl _layout = new() { Dock = DockStyle.Fill, MinimumSize = new Size(300, 60), Margin = new Padding(0, 4, 0, 4) };
    private readonly Label _hint = new() { Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _warn = new() { Dock = DockStyle.Fill, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ModernButton _connect = new("Connetti", ButtonKind.Primary, GPlay) { Height = 42, AutoWidth = false, Width = 160 };
    private readonly Panel _sidebar = new() { Dock = DockStyle.Fill, Padding = new Padding(14, 16, 14, 12), Margin = Padding.Empty };
    private readonly Panel _content = new() { Dock = DockStyle.Fill, Padding = new Padding(28, 20, 28, 16), Margin = Padding.Empty };
    private readonly Panel _empty = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly SectionLabel _listTitle = new("Connessioni") { Dock = DockStyle.Top };
    private readonly List<Control> _bgControls = new();
    private readonly ToggleChip _chipClipboard = new("Appunti");
    private readonly ToggleChip _chipPrinters = new("Stampanti");
    private readonly ToggleChip _chipDrives = new("Unità locali");
    private readonly ToggleChip _chipSmartCards = new("Smart card / Windows Hello");
    private readonly ToggleChip _chipWebAuthn = new("WebAuthn (passkey)");
    private List<VpnOption> _vpnOptions = new();
    private Segmented _vpn = null!;
    private readonly FlowLayoutPanel _vpnDetails = new() { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
    private readonly InputField _vpnServer = new("indirizzo del server, es. vpn.azienda.it") { Width = 300, Margin = Padding.Empty };
    private readonly ModernButton _vpnPass = new("Password VPN…", ButtonKind.Secondary) { Margin = new Padding(12, 1, 0, 0) };
    private readonly ModernButton _vpnForget = new("Dimentica", ButtonKind.Ghost) { Margin = new Padding(6, 1, 0, 0) };
    private readonly Label _vpnHint = new() { AutoSize = false, Dock = DockStyle.Fill, Height = 22, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 0, 10) };

    public MainForm()
    {
        Text = "Desktop Monitor";
        Font = Theme.Body;
        MinimumSize = new Size(1040, 760);
        Size = new Size(1200, 960);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        if (IconPainter.AppIcon is { } appIcon) Icon = appIcon;

        _store = LoadStore();
        Theme.Set(_store.Dial);
        BuildUi();
        ApplyTheme();
        Theme.Changed += ApplyTheme;
        RefreshList();
        UpdateEditor();
        Shown += async (_, _) => await DetectMonitorsAsync();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Theme.Changed -= ApplyTheme; _stepsHide.Dispose(); }
        base.Dispose(disposing);
    }

    private static ConnectionStore LoadStore()
    {
        try { return ConnectionStore.Load(); }
        catch (Exception ex)
        {
            // il file non va perso: se ne tiene una copia e, se nemmeno quella riesce, non lo si sovrascrive
            var store = new ConnectionStore();
            string? bak = ConnectionStore.BackupDamaged();
            if (bak == null && ConnectionStore.FileExists) store.SaveBlocked = true;
            ErrorDialog.Show(null, "Connessioni non lette", ex, bak != null
                ? $"Il file originale è stato copiato in {bak}. L'app parte con un elenco vuoto."
                : store.SaveBlocked
                    ? "Il salvataggio è disattivato per non sovrascrivere il file: chiudi l'app e controlla connections.json."
                    : null);
            return store;
        }
    }

    private RdpConnection? Current => _list.SelectedItem as RdpConnection;

    // ------------------------------------------------------------------ UI

    private void BuildUi()
    {
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.Controls.Add(_sidebar, 0, 0);
        body.Controls.Add(_content, 1, 0);
        // Dock: l'ultimo aggiunto va più all'esterno (intestazione, barra di stato, poi i passi sopra di essa)
        Controls.Add(body);
        Controls.Add(_steps);
        Controls.Add(_status);
        Controls.Add(_header);
        _bgControls.Add(body);

        _header.PaletteChosen += pal =>
        {
            _store.Dial = pal.Key;
            Save();
            Theme.Set(pal.Key);
        };

        _steps.ActionButton.Click += (_, _) =>
        {
            if (_connecting) CancelConnect();
            else _steps.Visible = false;
        };
        _steps.RetryButton.Click += (_, _) => { if (_lastTarget is { } t) DoConnect(t); };
        _stepsHide.Tick += (_, _) =>
        {
            _stepsHide.Stop();
            if (!_connecting && _steps.State == StepsView.Outcome.Succeeded) _steps.Visible = false;
        };

        BuildSidebar();
        BuildEditor();
        BuildEmptyState();
        BuildDetails();
    }

    private void BuildSidebar()
    {
        _sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.P.Border);
            e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
        };

        ModernButton Side(string text, ButtonKind kind, string glyph, EventHandler click)
        {
            var b = new ModernButton(text, kind, glyph) { AutoWidth = false, Width = 128, Margin = new Padding(0, 0, 8, 8) };
            b.Click += click;
            return b;
        }

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 150, Padding = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(Side("Nuova", ButtonKind.Secondary, GAdd, (_, _) => AddConnection(new RdpConnection())));
        buttons.Controls.Add(Side("Importa", ButtonKind.Secondary, GImport, (_, _) => ImportRdp()));
        buttons.Controls.Add(Side("Duplica", ButtonKind.Secondary, GCopy, (_, _) => Duplicate()));
        buttons.Controls.Add(Side("Elimina", ButtonKind.Danger, GDelete, (_, _) => DeleteCurrent()));
        buttons.Controls.Add(Side("Identifica", ButtonKind.Ghost, GMonitor, (_, _) => IdentifyOverlay.Show(_monitors)));
        buttons.Controls.Add(Side("Rileva", ButtonKind.Ghost, GRefresh, async (_, _) => await DetectMonitorsAsync(force: true)));

        var spacer = new Panel { Dock = DockStyle.Top, Height = 6 };
        _sidebar.Controls.Add(_list);
        _sidebar.Controls.Add(spacer);
        _sidebar.Controls.Add(_listTitle);
        _sidebar.Controls.Add(buttons);
        _bgControls.AddRange(new Control[] { buttons, spacer });

        _list.SelectedIndexChanged += (_, _) => { if (!_loading) { SkipHeaderRow(); UpdateEditor(); } };
        _list.DoubleClick += (_, _) => DoConnect();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) DoConnect();
            if (e.KeyCode == Keys.Delete) DeleteCurrent();
        };
    }

    private void BuildEditor()
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(Control c, SizeType st = SizeType.AutoSize, float h = 0)
        {
            grid.RowStyles.Add(new RowStyle(st, h));
            if (c is SectionLabel) c.Dock = DockStyle.Fill;
            grid.Controls.Add(c, 0, grid.RowCount++);
        }

        Row(new SectionLabel("Connessione"));
        _name.Margin = new Padding(0, 0, 0, 12);
        Row(_name);

        var twoCols = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, AutoSize = true, Margin = new Padding(0, 0, 0, 12) };
        twoCols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        twoCols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        twoCols.Controls.Add(new SectionLabel("Computer") { Dock = DockStyle.Fill }, 0, 0);
        twoCols.Controls.Add(new SectionLabel("Utente") { Dock = DockStyle.Fill, Margin = new Padding(14, 0, 0, 4) }, 1, 0);
        _host.Margin = new Padding(0);
        _user.Margin = new Padding(14, 0, 0, 0);
        twoCols.Controls.Add(_host, 0, 1);
        twoCols.Controls.Add(_user, 1, 1);
        Row(twoCols);

        Row(new SectionLabel("VPN necessaria"));
        _vpnOptions = Vpn.Available(_store.Connections.Select(c => c.Vpn));
        _vpn = new Segmented(_vpnOptions.Select(o => o.Label).ToArray())
        {
            Width = Math.Min(640, 150 * _vpnOptions.Count), Margin = Padding.Empty,
        };
        var vpnRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = Padding.Empty };
        vpnRow.Controls.Add(_vpn);
        Row(vpnRow);
        // server, utente e password di SecuExtender (visibili solo con Zyxel)
        var serverLabel = new Label { Text = "Server", AutoSize = true, Margin = new Padding(0, 10, 10, 0), Font = Theme.Small };
        _vpnDetails.Controls.Add(serverLabel);
        _vpnDetails.Controls.Add(_vpnServer);
        _vpnDetails.Controls.Add(_vpnPass);
        _vpnDetails.Controls.Add(_vpnForget);
        Row(_vpnDetails);
        Row(_vpnHint);
        _bgControls.AddRange(new Control[] { vpnRow, _vpnDetails, serverLabel });
        _vpn.SelectedIndexChanged += (_, _) =>
        {
            Edited(c => c.Vpn = _vpnOptions[_vpn.SelectedIndex].Key);
            UpdateVpnHint();
        };
        _vpnServer.Box.TextChanged += (_, _) =>
        {
            Edited(c =>
            {
                string server = _vpnServer.Box.Text.Trim();
                // un altro server ha un altro certificato: andrà riaccettato a mano la prima volta
                if (!string.Equals(c.VpnServer ?? "", server, StringComparison.OrdinalIgnoreCase)) c.VpnCertificate = null;
                c.VpnServer = server;
            });
            if (!_loading) UpdateVpnHint();
        };
        _vpnPass.Click += (_, _) => EditVpnPassword();
        _vpnForget.Click += (_, _) =>
        {
            string? server = Current?.VpnServer;
            CredentialStore.DeleteGeneric(Vpn.ZyxelCredentialTarget(server));
            UpdateVpnHint();
            _status.Show("Password della VPN rimossa da Gestione credenziali.", StatusBar.Kind.Ok);
        };

        Row(new SectionLabel("Risorse locali condivise"));
        var chips = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
        foreach (var (chip, apply) in new (ToggleChip, Action<RdpConnection, bool>)[]
        {
            (_chipClipboard, (c, v) => c.Clipboard = v),
            (_chipPrinters, (c, v) => c.Printers = v),
            (_chipDrives, (c, v) => c.Drives = v),
            (_chipSmartCards, (c, v) => c.SmartCards = v),
            (_chipWebAuthn, (c, v) => c.WebAuthn = v),
        })
        {
            var ch = chip;
            ch.CheckedChanged += (_, _) => Edited(c => apply(c, ch.Checked));
            chips.Controls.Add(ch);
        }
        Row(chips);
        _bgControls.Add(chips);

        Row(new SectionLabel("Monitor"));
        var modeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 2) };
        modeRow.Controls.Add(_mode);
        _winSize.Controls.Add(_winW);
        var times = new Label { Text = "×", AutoSize = true, Margin = new Padding(8, 9, 8, 0), Font = Theme.Title };
        _winSize.Controls.Add(times);
        _winSize.Controls.Add(_winH);
        _winSize.Controls.Add(_winFull);
        modeRow.Controls.Add(_winSize);
        Row(modeRow);
        Row(_hint, SizeType.Absolute, 34);
        // con il pannello dei passi aperto lo spazio serve alla mappa dei monitor: l'aiuto si nasconde
        var hintRow = grid.RowStyles[grid.RowStyles.Count - 1];
        _steps.VisibleChanged += (_, _) =>
        {
            hintRow.Height = _steps.Visible ? 0 : 34;
            _hint.Visible = !_steps.Visible;
        };
        Row(_layout, SizeType.Percent, 100);
        Row(_warn, SizeType.Absolute, 28);

        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        _connect.Margin = new Padding(0, 0, 12, 0);
        actions.Controls.Add(_connect);
        var adv = new ModernButton("Opzioni avanzate di Windows", ButtonKind.Secondary, GSettings) { Height = 42, Margin = new Padding(0, 0, 10, 0) };
        adv.Click += (_, _) => EditAdvanced();
        var lnk = new ModernButton("Collegamento sul desktop", ButtonKind.Secondary, GLink) { Height = 42, Margin = new Padding(0) };
        lnk.Click += (_, _) => CreateShortcut();
        actions.Controls.Add(adv);
        actions.Controls.Add(lnk);
        Row(actions);

        _pageSettings = grid;
        _content.Controls.Add(grid);
        _content.Controls.Add(_empty);
        _bgControls.AddRange(new Control[] { grid, twoCols, modeRow, _winSize, actions, times });

        _connect.Click += (_, _) => DoConnect();
        AcceptButton = _connect;

        _name.Box.TextChanged += (_, _) => Edited(c => c.Name = _name.Box.Text, refreshListText: true);
        _host.Box.TextChanged += (_, _) => Edited(c => c.Host = _host.Box.Text, refreshListText: true);
        _user.Box.TextChanged += (_, _) => Edited(c => c.User = _user.Box.Text);
        _winW.Box.TextChanged += (_, _) => Edited(c => { if (_winW.IntValue is >= 640 and <= 7680 and var w) c.WindowWidth = w; });
        _winH.Box.TextChanged += (_, _) => Edited(c => { if (_winH.IntValue is >= 480 and <= 4320 and var h) c.WindowHeight = h; });
        _winFull.CheckedChanged += (_, _) =>
        {
            Edited(c => c.WindowFullScreen = _winFull.Checked, refreshListText: true);
            ApplyModeToLayout();
        };
        _mode.SelectedIndexChanged += (_, _) =>
        {
            Edited(c => c.Mode = ModeFromUi(), refreshListText: true);
            ApplyModeToLayout();
        };
        _layout.SelectionChanged += (_, _) => Edited(c =>
        {
            c.Monitors = _layout.Selected.ToList();
            c.PrimaryMonitor = _layout.PrimaryMonitor;
        }, refreshListText: true);
    }

    private void BuildEmptyState()
    {
        var newBtn = new ModernButton("Nuova connessione", ButtonKind.Primary, GAdd) { Height = 42, Margin = new Padding(0, 0, 10, 0) };
        newBtn.Click += (_, _) => AddConnection(new RdpConnection());
        var impBtn = new ModernButton("Importa file .rdp", ButtonKind.Secondary, GImport) { Height = 42, Margin = new Padding(0) };
        impBtn.Click += (_, _) => ImportRdp();
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        row.Controls.Add(newBtn);
        row.Controls.Add(impBtn);
        _empty.Controls.Add(row);
        _bgControls.Add(row);

        ClockTicker.Tick += (_, _) =>
        {
            if (_empty.Visible && WindowState != FormWindowState.Minimized)
                _empty.Invalidate(new Rectangle(_empty.Width / 2 - 72, _empty.Height / 2 - 152, 144, 144));
        };
        _empty.Resize += (_, _) => row.Location = new Point((_empty.Width - row.Width) / 2, _empty.Height / 2 + 90);
        _empty.Paint += (_, e) =>
        {
            var g = e.Graphics;
            var p = Theme.P;
            float cx = _empty.Width / 2f, cy = _empty.Height / 2f;
            DialPainter.Draw(g, new RectangleF(cx - 70, cy - 150, 140, 140), p, time: DateTime.Now);
            TextRenderer.DrawText(g, "Nessuna connessione", Theme.Heading,
                new Rectangle(0, (int)cy + 8, _empty.Width, 34), p.Text, TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, "Crea una connessione oppure importa un file .rdp esistente.", Theme.Body,
                new Rectangle(0, (int)cy + 46, _empty.Width, 24), p.Muted, TextFormatFlags.HorizontalCenter);
        };
    }

    private void ApplyTheme()
    {
        var p = Theme.P;
        BackColor = p.Bg;
        ForeColor = p.Text;
        _sidebar.BackColor = p.Surface;
        _list.BackColor = p.Surface;
        foreach (var c in _sidebar.Controls.OfType<Control>().Where(c => c != _list)) c.BackColor = p.Surface;
        _content.BackColor = p.Bg;
        _empty.BackColor = p.Bg;
        foreach (var c in _bgControls)
        {
            c.BackColor = c.Parent == _sidebar ? p.Surface : p.Bg;
            c.ForeColor = p.Muted;
        }
        _hint.BackColor = _warn.BackColor = _vpnHint.BackColor = p.Bg;
        _hint.ForeColor = _vpnHint.ForeColor = p.Muted;
        _vpnHint.Font = Theme.Small;
        _warn.ForeColor = Theme.Warn;
        _hint.Font = Theme.Small;
        _warn.Font = Theme.Small;
        ApplyDetailsTheme();
        Theme.ApplyWindowChrome(this);
        InvalidateAll(this);
    }

    private static void InvalidateAll(Control c)
    {
        c.Invalidate();
        foreach (Control child in c.Controls) InvalidateAll(child);
    }

    private MonitorMode ModeFromUi() => _mode.SelectedIndex switch
    {
        1 => MonitorMode.All,
        2 => MonitorMode.Window,
        _ => MonitorMode.Selected,
    };

    private void ApplyModeToLayout()
    {
        var mode = ModeFromUi();
        _layout.SelectionEnabled = mode != MonitorMode.All;
        _layout.SingleSelect = mode == MonitorMode.Window;
        _winSize.Visible = mode == MonitorMode.Window;
        _hint.Text = mode switch
        {
            MonitorMode.Selected => "Clic su un monitor per aggiungerlo o toglierlo  ·  clic destro per renderlo il principale nella sessione remota",
            MonitorMode.Window when _winFull.Checked =>
                "Clic sul monitor da usare a schermo intero  ·  Ctrl+Alt+Pausa torna alla finestra della dimensione indicata",
            MonitorMode.Window => "Clic sul monitor dove aprire la finestra  ·  imposta la dimensione a destra",
            _ => "La sessione userà tutti i monitor collegati",
        };
        _layout.Invalidate();
        UpdateWarning();
    }

    private void UpdateWarning()
    {
        var c = Current;
        string w = "";
        if (c != null && c.Mode == MonitorMode.Selected)
        {
            var chosen = _monitors.Where(m => c.Monitors.Contains(m.DeviceName, StringComparer.OrdinalIgnoreCase)).ToList();
            if (c.Monitors.Count > 0 && chosen.Count < c.Monitors.Count && _monitors.Count > 0)
                w = "⚠  Alcuni monitor salvati non sono collegati ora: verranno ignorati.";
            if (chosen.Count == 0 && _monitors.Count > 0)
                w = "⚠  Nessun monitor selezionato.";
            else if (!MonitorDetector.AreContiguous(chosen))
                w = "⚠  I monitor scelti non sono adiacenti: Desktop remoto potrebbe non accettare la selezione.";
        }
        _warn.Text = w;
    }

    // -------------------------------------------------------------- dati

    private void RefreshList(RdpConnection? select = null)
    {
        var keep = select ?? Current;
        _loading = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var c in _store.Connections.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
            _list.Items.Add(c);
        AddFoundHosts();
        _list.EndUpdate();
        if (keep != null && _list.Items.Contains(keep)) _list.SelectedItem = keep;
        else if (_store.Connections.Count > 0) _list.SelectedIndex = 0;
        _loading = false;
        _listTitle.Text = $"Connessioni  ·  {_store.Connections.Count}";
        _listTitle.Invalidate();
        UpdateEditor();
    }

    private void UpdateEditor()
    {
        var c = Current;
        _loading = true;
        ShowPanels(c);
        _name.Box.Text = c?.Name ?? "";
        _host.Box.Text = c?.Host ?? "";
        _user.Box.Text = c?.User ?? "";
        _winW.Box.Text = (c?.WindowWidth ?? 1600).ToString();
        _winH.Box.Text = (c?.WindowHeight ?? 900).ToString();
        _winFull.Checked = c?.WindowFullScreen ?? false;
        _mode.SelectedIndex = (c?.Mode ?? MonitorMode.Selected) switch
        {
            MonitorMode.All => 1,
            MonitorMode.Window => 2,
            _ => 0,
        };
        _layout.SetSelection(c?.Monitors ?? new List<string>(), c?.PrimaryMonitor);
        SelectVpn(c);
        if (c != null)
        {
            _chipClipboard.Checked = Launcher.Effective(c, c.Clipboard, "redirectclipboard", true);
            _chipPrinters.Checked = Launcher.Effective(c, c.Printers, "redirectprinters", false);
            _chipDrives.Checked = Launcher.Effective(c, c.Drives, "drivestoredirect", false);
            _chipSmartCards.Checked = Launcher.Effective(c, c.SmartCards, "redirectsmartcards", false);
            _chipWebAuthn.Checked = Launcher.Effective(c, c.WebAuthn, "redirectwebauthn", false);
        }
        _loading = false;
        ApplyModeToLayout();
        UpdateDetails(c);
        if (c is { Vpn: null } && !string.IsNullOrWhiteSpace(c.Host)) _ = DetectVpnAsync(c);
    }

    // -------------------------------------------------------------- VPN

    private void SelectVpn(RdpConnection? c)
    {
        bool old = _loading;
        _loading = true;
        int i = _vpnOptions.FindIndex(o => o.Key == (c?.Vpn ?? Vpn.None));
        _vpn.SelectedIndex = Math.Max(0, i);
        _vpnServer.Box.Text = c?.VpnServer ?? "";
        _loading = old;
        UpdateVpnHint();
    }

    private void UpdateVpnHint()
    {
        string key = Current?.Vpn ?? Vpn.None;
        bool zyxel = key == Vpn.Zyxel;
        string? server = Current?.VpnServer;
        bool saved = zyxel && Vpn.ReadZyxelCredential(server) != null;
        _vpnDetails.Visible = zyxel;
        _vpnForget.Visible = saved && CredentialStore.GenericUser(Vpn.ZyxelCredentialTarget(server)) != null;
        string where = string.IsNullOrWhiteSpace(server) ? "il server già scelto in SecuExtender" : server.Trim();
        _vpnHint.Text = key switch
        {
            Vpn.None => Current?.Vpn == null
                ? "Se il computer risulta raggiungibile tramite una VPN, verrà impostata qui da sola"
                : "Connessione diretta, senza VPN",
            Vpn.Zyxel => saved
                ? $"Se il computer non passa dalla VPN, SecuExtender si collega da solo a {where} (password salvata)"
                : $"Se il computer non passa dalla VPN, SecuExtender si apre su {where}: inserisci la password e premi Connect (oppure salvala qui)",
            _ => $"Se il computer non passa dalla VPN {Vpn.Label(key)}, viene avviata prima di connettersi",
        };
        if (zyxel && Current?.VpnCertificate is { } cert)
            _vpnHint.Text += $"  ·  certificato accettato: {cert.Split(" | ")[0]}";
        _vpnHint.Invalidate();
    }

    /// <summary>Per le connessioni senza VPN impostata: se il traffico passa già da una VPN nota, la si memorizza.</summary>
    private async Task DetectVpnAsync(RdpConnection c)
    {
        string host = c.Host;
        var found = await Task.Run(() => { try { return Vpn.Detect(host); } catch { return null; } });
        if (found == null || c.Vpn != null || c.Host != host) return;
        c.Vpn = found;
        Save();
        if (Current == c) SelectVpn(c);
        _status.Show($"\"{c.Name}\" passa dalla VPN {Vpn.Label(found)}: verrà avviata da sola quando serve.", StatusBar.Kind.Ok);
    }

    private void EditVpnPassword()
    {
        string? server = Current?.VpnServer;
        string target = Vpn.ZyxelCredentialTarget(server);
        string serverText = string.IsNullOrWhiteSpace(server) ? "Zyxel SecuExtender" : server.Trim();
        using var dlg = new CredentialDialog(serverText, Vpn.ReadZyxelCredential(server)?.user,
            title: "Password VPN · " + serverText, heading: "Accesso alla VPN",
            noteText: "Salvate in Gestione credenziali di Windows (protette dal tuo account). Vengono inserite in SecuExtender solo quando serve avviare la VPN.");
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            CredentialStore.SaveGeneric(target, dlg.UserName, dlg.Password);
            _status.Show("Credenziali della VPN salvate in Gestione credenziali di Windows.", StatusBar.Kind.Ok);
        }
        catch (Exception ex) { ErrorDialog.Show(this, "Password VPN", ex, "Impossibile salvare in Gestione credenziali di Windows."); }
        UpdateVpnHint();
    }

    private void Edited(Action<RdpConnection> apply, bool refreshListText = false)
    {
        if (_loading || Current is not { } c) return;
        apply(c);
        Save();
        if (refreshListText) _list.Invalidate();
        UpdateWarning();
    }

    private bool _saveErrorShown;

    private void Save()
    {
        try
        {
            _store.Save();
            _saveErrorShown = false;
        }
        catch (Exception ex)
        {
            _status.Show("Modifiche non salvate: " + ErrorInfo.Describe(ex).Message.Split('\n')[0], StatusBar.Kind.Warn);
            // la finestra si mostra una volta sola finché il salvataggio non torna a funzionare (si salva a ogni tasto)
            if (!_saveErrorShown)
            {
                _saveErrorShown = true;
                BeginInvoke(() => ErrorDialog.Show(this, "Modifiche non salvate", ex,
                    "Le connessioni restano modificate solo finché l'app è aperta."));
            }
            else ErrorLog.Write("Salvataggio delle connessioni", ex);
        }
    }

    private void AddConnection(RdpConnection c)
    {
        if (c.Monitors.Count == 0)
        {
            var primary = _monitors.FirstOrDefault(m => m.IsWindowsPrimary);
            if (primary != null) c.Monitors.Add(primary.DeviceName);
        }
        _store.Connections.Add(c);
        Save();
        RefreshList(c);
        _name.Box.Focus();
        _name.Box.SelectAll();
    }

    private void Duplicate()
    {
        if (Current is not { } src) return;
        var copy = new RdpConnection
        {
            Name = src.Name + " (copia)",
            Host = src.Host,
            User = src.User,
            Mode = src.Mode,
            Monitors = src.Monitors.ToList(),
            PrimaryMonitor = src.PrimaryMonitor,
            WindowWidth = src.WindowWidth,
            WindowHeight = src.WindowHeight,
            WindowFullScreen = src.WindowFullScreen,
            Clipboard = src.Clipboard,
            Printers = src.Printers,
            Drives = src.Drives,
            SmartCards = src.SmartCards,
            WebAuthn = src.WebAuthn,
            Vpn = src.Vpn,
            VpnServer = src.VpnServer,
            VpnCertificate = src.VpnCertificate,
        };
        if (File.Exists(src.RdpPath)) Launcher.CopyRdp(src.RdpPath, copy.RdpPath);
        AddConnection(copy);
    }

    private void DeleteCurrent()
    {
        if (Current is not { } c) return;
        if (!ThemedDialog.Confirm(this, "Elimina connessione",
                $"Eliminare \"{c.Name}\"?\nIl file .rdp gestito dall'app verrà rimosso; eventuali file importati originali restano dove sono.",
                "Elimina", danger: true)) return;
        _store.Connections.Remove(c);
        string? leftover = null;
        try { if (File.Exists(c.RdpPath)) File.Delete(c.RdpPath); }
        catch (Exception ex)
        {
            leftover = c.RdpPath;
            ErrorLog.Write("Eliminazione del file .rdp", ex);
        }
        Save();
        RefreshList();
        if (leftover == null) _status.Show($"Connessione \"{c.Name}\" eliminata.");
        else _status.Show($"Connessione \"{c.Name}\" eliminata, ma il file {leftover} non si è potuto rimuovere.", StatusBar.Kind.Warn);
    }

    private void ImportRdp()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = "Connessione Desktop remoto (*.rdp)|*.rdp",
            Multiselect = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        RdpConnection? last = null;
        int ok = 0;
        var failed = new List<string>();
        foreach (var file in dlg.FileNames)
        {
            try
            {
                var rdp = RdpFile.Load(file);
                var c = new RdpConnection
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Host = rdp.Get("full address") ?? "",
                    User = rdp.Get("username") ?? "",
                };
                bool multi = rdp.Get("use multimon") == "1";
                bool full = rdp.Get("screen mode id") != "1";
                var sel = (rdp.Get("selectedmonitors") ?? "")
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(s => int.TryParse(s, out var n) ? n : -1).ToList();
                var mapped = sel.Select(id => _monitors.FirstOrDefault(m => m.MstscId == id)).Where(m => m != null).Cast<MonitorInfo>().ToList();

                if (!full) c.Mode = MonitorMode.Window;
                else if (multi && mapped.Count == 0) c.Mode = MonitorMode.All;
                else c.Mode = MonitorMode.Selected;
                c.Monitors = mapped.Select(m => m.DeviceName).ToList();
                c.PrimaryMonitor = mapped.FirstOrDefault()?.DeviceName;
                if (int.TryParse(rdp.Get("desktopwidth"), out var w) && w >= 640) c.WindowWidth = w;
                if (int.TryParse(rdp.Get("desktopheight"), out var h) && h >= 480) c.WindowHeight = h;

                // copia l'originale così restano tutte le opzioni avanzate
                Launcher.CopyRdp(file, c.RdpPath);
                _store.Connections.Add(c);
                last = c;
                ok++;
            }
            catch (Exception ex)
            {
                failed.Add(Path.GetFileName(file));
                ErrorDialog.Show(this, "Importazione non riuscita", ex, "File: " + file);
            }
        }
        Save();
        RefreshList(last);
        if (failed.Count > 0)
            _status.Show($"Importate {ok} connessioni su {ok + failed.Count}: non importati {string.Join(", ", failed)}.", StatusBar.Kind.Warn);
        else if (ok > 0)
            _status.Show($"Importate {ok} connessioni. I file originali non sono stati modificati.", StatusBar.Kind.Ok);
    }

    // ------------------------------------------------------------ azioni

    private async Task DetectMonitorsAsync(bool force = false)
    {
        _status.Show("Rilevamento monitor in corso…", StatusBar.Kind.Busy);
        UseWaitCursor = true;
        try
        {
            var res = await Task.Run(() => MonitorDetector.Detect(force));
            _monitors = res.Monitors;
            _layout.Monitors = _monitors;
            _status.Show($"{_monitors.Count} monitor rilevati  ·  {res.Note}", res.FromMstsc ? StatusBar.Kind.Ok : StatusBar.Kind.Warn);
            UpdateWarning();
            Activate();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Rilevamento dei monitor", ex);
            _status.Show("Monitor non rilevati: " + ErrorInfo.Describe(ex).Message.Split('\n')[0] + "  ·  premi \"Rileva\" per riprovare",
                StatusBar.Kind.Warn);
        }
        finally { UseWaitCursor = false; }
    }

    private bool _connecting, _closeAfterConnect;
    private System.Threading.CancellationTokenSource? _connectCts;
    private ConnectProgress? _activeProgress;
    private RdpConnection? _lastTarget;

    private void CancelConnect()
    {
        if (_connectCts is not { IsCancellationRequested: false } cts) return;
        cts.Cancel();
        _status.Show("Annullamento in corso: termino il passo attuale…", StatusBar.Kind.Busy);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // chiudendo a metà connessione Documenti\Default.rdp potrebbe restare modificato: si annulla e si chiude dopo
        if (_connecting)
        {
            e.Cancel = true;
            _closeAfterConnect = true;
            CancelConnect();
        }
        base.OnFormClosing(e);
    }

    private void OnStepsChanged(ConnectProgress progress, StepInfo[] snap)
    {
        // aggiornamenti arrivati in ritardo da una connessione già conclusa: si ignorano
        if (!ReferenceEquals(progress, _activeProgress)) return;
        _steps.UpdateSteps(snap);
        if (snap.FirstOrDefault(s => s.State == StepState.Running) is { } run)
            _status.Show($"{run.Title}: {run.Detail}", StatusBar.Kind.Busy);
    }

    private async void DoConnect(RdpConnection? target = null)
    {
        // durante la connessione il pulsante diventa "Annulla"
        if (_connecting) { CancelConnect(); return; }
        if ((target ?? Current) is not { } c || !_store.Connections.Contains(c)) return;
        _connecting = true;
        _lastTarget = c;
        _stepsHide.Stop();
        using var cts = new System.Threading.CancellationTokenSource();
        _connectCts = cts;
        var progress = new ConnectProgress();
        _activeProgress = progress;
        progress.Changed += snap =>
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(() => OnStepsChanged(progress, snap)); }
            catch (InvalidOperationException) { }
        };
        _connect.Text = "Annulla";
        _connect.Invalidate();
        _steps.Begin(c.Name);
        _steps.Visible = true;
        _status.Show($"Connessione a {c.Name}…", StatusBar.Kind.Busy);
        try
        {
            var monitors = _monitors;
            string? vpnBefore = c.Vpn;
            await Task.Run(() => Launcher.Connect(_store, c, monitors, progress, cts.Token));
            if (c.Vpn != vpnBefore && Current == c) SelectVpn(c);
            int warnings = progress.Warnings;
            _activeProgress = null;
            _steps.UpdateSteps(progress.Snapshot());
            if (warnings == 0)
            {
                _steps.Finish(StepsView.Outcome.Succeeded, "Connessione avviata");
                _status.Show($"Connessione a {c.Host} avviata con Connessione Desktop remoto.", StatusBar.Kind.Ok);
                _stepsHide.Start();
            }
            else
            {
                // con avvisi il pannello resta aperto: passando sopra ai passi si leggono i dettagli
                var w = progress.Snapshot().First(s => s.State == StepState.Warning);
                string first = $"{w.Title}: {w.Detail}";
                _steps.Finish(StepsView.Outcome.Succeeded, warnings == 1 ? "Avviata con un avviso" : $"Avviata con {warnings} avvisi");
                _status.Show($"Connessione a {c.Host} avviata  ·  {first}", StatusBar.Kind.Warn);
            }
        }
        catch (OperationCanceledException)
        {
            progress.Abort(cancelled: true, "annullato");
            _activeProgress = null;
            _steps.UpdateSteps(progress.Snapshot());
            _steps.Finish(StepsView.Outcome.Cancelled, "Connessione annullata");
            _status.Show("Connessione annullata.", StatusBar.Kind.Warn);
        }
        catch (Exception ex)
        {
            var step = progress.Current;
            var info = ErrorInfo.Describe(ex);
            string firstLine = info.Message.Split('\n')[0];
            progress.Abort(cancelled: false, firstLine);
            _activeProgress = null;
            _steps.UpdateSteps(progress.Snapshot());
            _steps.Finish(StepsView.Outcome.Failed, "Non riuscita: " + firstLine);
            _status.Show("Connessione non riuscita: " + firstLine, StatusBar.Kind.Warn);
            string context = step is { } st
                ? $"Connessione \"{c.Name}\" · passo non riuscito: {ConnectProgress.TitleOf(st)}"
                : $"Connessione \"{c.Name}\"";
            if (_closeAfterConnect) ErrorLog.Write(context, ex);
            else ErrorDialog.Show(this, "Impossibile connettersi", ex, context);
        }
        finally
        {
            _connecting = false;
            _connectCts = null;
            _connect.Text = "Connetti";
            _connect.Invalidate();
            if (_closeAfterConnect) BeginInvoke(Close);
        }
    }

    private void EditAdvanced()
    {
        if (Current is not { } c) return;
        try
        {
            var p = Launcher.EditAdvanced(c, _monitors);
            _status.Show("Modifica le opzioni e premi \"Salva\" nella finestra di Windows. Computer e utente verranno riletti alla chiusura.", StatusBar.Kind.Busy);
            if (p == null) return;
            p.Exited += (_, _) => BeginInvoke(() =>
            {
                try
                {
                    var rdp = RdpFile.Load(c.RdpPath);
                    c.Host = rdp.Get("full address") ?? c.Host;
                    c.User = rdp.Get("username") ?? "";
                    // le risorse scelte nella finestra di Windows diventano quelle della connessione
                    c.Clipboard = c.Printers = c.Drives = c.SmartCards = c.WebAuthn = null;
                    Save();
                    if (Current == c) UpdateEditor();
                    _list.Invalidate();
                    _status.Show("Opzioni avanzate aggiornate. I monitor restano gestiti da questa app.", StatusBar.Kind.Ok);
                }
                catch (Exception ex)
                {
                    ErrorLog.Write("Rilettura del file .rdp dopo le opzioni avanzate", ex);
                    _status.Show("Impossibile rileggere il file .rdp dopo le opzioni avanzate: " + ErrorInfo.Describe(ex).Message.Split('\n')[0],
                        StatusBar.Kind.Warn);
                }
                p.Dispose();
            });
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Opzioni avanzate", ex, $"Connessione \"{c.Name}\"");
        }
    }

    private void CreateShortcut()
    {
        if (Current is not { } c) return;
        try
        {
            var path = Launcher.CreateDesktopShortcut(c);
            _status.Show("Collegamento creato: " + path, StatusBar.Kind.Ok);
        }
        catch (Exception ex)
        {
            ErrorDialog.Show(this, "Collegamento sul desktop", ex, "Impossibile creare il collegamento sul desktop.");
        }
    }
}
