using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DesktopMonitor;

/// <summary>Schede di dettaglio: Accesso (credenziali), Cronologia, File .rdp; computer trovati in Windows.</summary>
public partial class MainForm
{
    private static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");
    private static readonly Font Mono = new("Cascadia Mono", 8.25f);

    private Control _pageSettings = null!;
    private readonly Panel _tabsBar = new() { Dock = DockStyle.Top, Height = 56 };
    private readonly Segmented _tabs = new("Impostazioni", "Accesso", "Cronologia", "File .rdp") { Width = 600, Location = new Point(0, 0) };
    private readonly Panel _pageLogin = new() { Dock = DockStyle.Fill, Visible = false, AutoScroll = true };
    private readonly Panel _pageHistory = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Panel _pageRdp = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly Panel _found = new() { Dock = DockStyle.Fill, Visible = false, AutoScroll = true };
    private readonly List<Control> _detailBg = new();

    // Accesso
    private readonly KeyValueView _credView = new() { Dock = DockStyle.Top };
    private readonly KeyValueView _accessView = new() { Dock = DockStyle.Top };
    private readonly KeyValueView _lastView = new() { Dock = DockStyle.Top };
    private readonly ModernButton _btnSaveCred = new("Salva o cambia credenziali", ButtonKind.Secondary, "") { Margin = new Padding(0, 0, 10, 0) };
    private readonly ModernButton _btnRemoveCred = new("Rimuovi credenziali", ButtonKind.Danger, "") { Margin = new Padding(0, 0, 10, 0) };
    private readonly ModernButton _btnUseUser = new("Usa questo utente nella connessione", ButtonKind.Ghost, "") { Margin = new Padding(0) };

    // Cronologia
    private readonly DarkList _historyList = new(60) { Dock = DockStyle.Fill };
    private readonly ToggleChip _chipAllHosts = new("Tutti i computer") { Margin = new Padding(0) };
    private readonly SectionLabel _historyTitle = new("Cronologia accessi") { Width = 420, Location = new Point(0, 10) };
    private readonly Label _historyFooter = new() { Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.MiddleLeft };
    private List<RdpSession>? _history;
    private DateTime _historyAt;
    private bool _historyLoading;

    // File .rdp
    private readonly DarkList _rdpList = new(46) { Dock = DockStyle.Fill };
    private readonly Label _rdpPath = new() { Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };

    // Computer trovato
    private readonly Label _foundHost = new() { Dock = DockStyle.Top, Height = 52, TextAlign = ContentAlignment.MiddleLeft };
    private readonly KeyValueView _foundView = new() { Dock = DockStyle.Top };

    private record RdpRow(string Key, string Type, string Value);

    // ------------------------------------------------------------------ costruzione

    private void BuildDetails()
    {
        _tabsBar.Controls.Add(_tabs);
        _tabs.SelectedIndexChanged += (_, _) => { ShowPanels(Current); UpdateDetails(Current); };

        BuildLoginPage();
        BuildHistoryPage();
        BuildRdpPage();
        BuildFoundPanel();
        foreach (var scroller in new Control[] { _pageLogin, _found })
            scroller.HandleCreated += (o, _) => Theme.SetWindowTheme(((Control)o!).Handle, "DarkMode_Explorer", null);

        // le pagine "Fill" prima, la barra delle schede (Top) per ultima
        _content.Controls.Add(_pageLogin);
        _content.Controls.Add(_pageHistory);
        _content.Controls.Add(_pageRdp);
        _content.Controls.Add(_found);
        _content.Controls.Add(_tabsBar);
        _detailBg.AddRange(new Control[] { _tabsBar, _pageLogin, _pageHistory, _pageRdp, _found });
    }

    /// <summary>Aggiunge i controlli a un pannello in ordine dall'alto verso il basso (Dock = Top).</summary>
    private void Stack(Panel panel, params Control[] top)
    {
        for (int i = top.Length - 1; i >= 0; i--)
        {
            if (top[i].Dock == DockStyle.None) top[i].Dock = DockStyle.Top;
            panel.Controls.Add(top[i]);
        }
    }

    private Panel Gap(int h)
    {
        var p = new Panel { Dock = DockStyle.Top, Height = h };
        _detailBg.Add(p);
        return p;
    }

    private void BuildLoginPage()
    {
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, WrapContents = false };
        buttons.Controls.Add(_btnSaveCred);
        buttons.Controls.Add(_btnRemoveCred);
        buttons.Controls.Add(_btnUseUser);
        _detailBg.Add(buttons);

        var note = new Label
        {
            Dock = DockStyle.Top, Height = 40,
            Text = "Le password sono conservate cifrate da Windows (Gestione credenziali) e non possono essere visualizzate da nessuna app.",
        };
        note.Tag = "muted";
        _detailBg.Add(note);

        Stack(_pageLogin,
            new SectionLabel("Credenziali salvate in Windows"), _credView, buttons, Gap(14),
            new SectionLabel("Accesso nella connessione"), _accessView,
            new SectionLabel("Ultimi accessi"), _lastView, note);

        _btnSaveCred.Click += (_, _) => SaveCredentials();
        _btnRemoveCred.Click += (_, _) => RemoveCredentials();
        _btnUseUser.Click += (_, _) =>
        {
            if (Current is not { } c || CredentialStore.Find(c.Host)?.User is not { } u) return;
            c.User = u;
            Save();
            UpdateEditor();
            _status.Show($"Utente \"{u}\" impostato nella connessione.", StatusBar.Kind.Ok);
        };
    }

    private void BuildHistoryPage()
    {
        var head = new Panel { Dock = DockStyle.Top, Height = 46 };
        var refresh = new ModernButton("Aggiorna", ButtonKind.Ghost, "") { Anchor = AnchorStyles.Top | AnchorStyles.Right };
        head.Controls.Add(_historyTitle);
        head.Controls.Add(_chipAllHosts);
        head.Controls.Add(refresh);
        head.Resize += (_, _) =>
        {
            refresh.Location = new Point(head.Width - refresh.Width, 2);
            _chipAllHosts.Location = new Point(refresh.Left - _chipAllHosts.Width - 10, 4);
        };
        _detailBg.Add(head);
        _historyFooter.Tag = "muted";
        _detailBg.Add(_historyFooter);

        _pageHistory.Controls.Add(_historyList);
        _pageHistory.Controls.Add(_historyFooter);
        _pageHistory.Controls.Add(head);

        refresh.Click += async (_, _) => await LoadHistoryAsync(force: true);
        _chipAllHosts.CheckedChanged += (_, _) => RefreshHistory(Current);
        _historyList.DrawRow = DrawHistoryRow;
    }

    private void BuildRdpPage()
    {
        var head = new Panel { Dock = DockStyle.Top, Height = 34 };
        var title = new SectionLabel("Impostazioni del file .rdp") { Width = 400, Location = new Point(0, 6) };
        var open = new ModernButton("Apri cartella", ButtonKind.Ghost, "") { Anchor = AnchorStyles.Top | AnchorStyles.Right };
        head.Controls.Add(title);
        head.Controls.Add(open);
        head.Resize += (_, _) => open.Location = new Point(head.Width - open.Width, 0);
        open.Click += (_, _) =>
        {
            if (Current is { } c && File.Exists(c.RdpPath))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{c.RdpPath}\"") { UseShellExecute = true });
        };
        _rdpPath.Tag = "muted";
        var gap = Gap(8);
        _detailBg.AddRange(new Control[] { head, _rdpPath });

        _pageRdp.Controls.Add(_rdpList);
        _pageRdp.Controls.Add(gap);
        _pageRdp.Controls.Add(_rdpPath);
        _pageRdp.Controls.Add(head);
        _rdpList.DrawRow = DrawRdpRow;
    }

    private void BuildFoundPanel()
    {
        var add = new ModernButton("Aggiungi come connessione", ButtonKind.Primary, "") { Height = 42 };
        add.Click += (_, _) => { if (_list.SelectedItem is FoundHost fh) AddFound(fh); };
        var remove = new ModernButton("Rimuovi da Windows", ButtonKind.Danger, "") { Height = 42, Margin = new Padding(10, 0, 0, 0) };
        remove.Click += (_, _) => { if (_list.SelectedItem is FoundHost fh) RemoveFound(fh); };
        var addRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52 };
        addRow.Controls.Add(add);
        addRow.Controls.Add(remove);
        _detailBg.Add(addRow);
        _foundHost.Font = Theme.Heading;
        Stack(_found, new SectionLabel("Computer trovato in Windows"), _foundHost, _foundView, addRow);

        _list.DoubleClick += (_, _) => { if (_list.SelectedItem is FoundHost fh) AddFound(fh); };
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete && _list.SelectedItem is FoundHost fh) RemoveFound(fh); };
    }

    /// <summary>Cancella da Windows credenziali e cronologia di Desktop remoto per un computer non presente nell'app.</summary>
    private void RemoveFound(FoundHost fh)
    {
        List<string> items;
        try { items = HostDiscovery.DescribeRemoval(fh.Host); }
        catch (Exception ex) { ThemedDialog.Info(this, "Rimuovi da Windows", ex.Message); return; }
        if (items.Count == 0)
        {
            RefreshList();
            return;
        }
        string list = string.Join("\n", items.Select(i => "•  " + i));
        if (!ThemedDialog.Confirm(this, "Rimuovi da Windows",
                $"Da Windows verranno eliminati per {fh.Host}:\n{list}\n\nL'operazione non si può annullare: se ti ricolleghi a questo computer dovrai reinserire la password.",
                "Rimuovi", danger: true)) return;
        try
        {
            HostDiscovery.Remove(fh.Host);
            _status.Show($"{fh.Host} rimosso da Windows (credenziali ed elenco recenti di Desktop remoto).", StatusBar.Kind.Ok);
        }
        catch (Exception ex)
        {
            ThemedDialog.Info(this, "Rimuovi da Windows", "Rimozione non completata:\n" + ex.Message);
        }
        int idx = _list.SelectedIndex;
        RefreshList();
        // resta vicino alla posizione precedente nell'elenco
        if (_list.Items.Count > 0)
        {
            int i = Math.Min(idx, _list.Items.Count - 1);
            if (_list.Items[i] is string && i > 0) i--;
            _list.SelectedIndex = i;
        }
    }

    private void ApplyDetailsTheme()
    {
        var p = Theme.P;
        foreach (var c in _detailBg)
        {
            c.BackColor = p.Bg;
            if (c is Label l)
            {
                l.ForeColor = (string?)l.Tag == "muted" ? p.Muted : p.Text;
                if ((string?)l.Tag == "muted") l.Font = Theme.Small;
            }
        }
        _foundHost.BackColor = p.Bg;
        _foundHost.ForeColor = p.Text;
        _rdpPath.Font = Mono;
    }

    // ------------------------------------------------------------------ visibilità

    private void ShowPanels(RdpConnection? c)
    {
        var found = _list.SelectedItem as FoundHost;
        bool hasConn = c != null;
        _empty.Visible = !hasConn && found == null;
        _found.Visible = found != null;
        _tabsBar.Visible = hasConn;
        int tab = _tabs.SelectedIndex;
        _pageSettings.Visible = hasConn && tab == 0;
        _pageLogin.Visible = hasConn && tab == 1;
        _pageHistory.Visible = hasConn && tab == 2;
        _pageRdp.Visible = hasConn && tab == 3;
        if (_empty.Visible) _empty.BringToFront();
        if (_found.Visible) _found.BringToFront();
    }

    private void SkipHeaderRow()
    {
        if (_list.SelectedItem is not string) return;
        int i = _list.SelectedIndex;
        if (i + 1 < _list.Items.Count) _list.SelectedIndex = i + 1;
        else if (i > 0) _list.SelectedIndex = i - 1;
    }

    private void AddFoundHosts()
    {
        List<FoundHost> found;
        try { found = HostDiscovery.Find(_store.Connections); }
        catch { return; }
        if (found.Count == 0) return;
        _list.Items.Add("Trovati in Windows");
        foreach (var f in found) _list.Items.Add(f);
    }

    private void AddFound(FoundHost fh)
    {
        AddConnection(new RdpConnection { Name = fh.Host, Host = fh.Host, User = fh.User ?? "" });
        _status.Show($"{fh.Host} aggiunto alle connessioni.", StatusBar.Kind.Ok);
    }

    private void UpdateDetails(RdpConnection? c)
    {
        if (c == null)
        {
            if (_list.SelectedItem is FoundHost fh) RefreshFound(fh);
            return;
        }
        switch (_tabs.SelectedIndex)
        {
            case 1: RefreshLogin(c); break;
            case 2: RefreshHistory(c); break;
            case 3: RefreshRdp(c); break;
        }
    }

    // ------------------------------------------------------------------ Accesso

    private void RefreshLogin(RdpConnection c)
    {
        var p = Theme.P;
        SavedCredential? cred = null;
        try { cred = CredentialStore.Find(c.Host); } catch { }

        if (cred != null)
        {
            _credView.Rows = new()
            {
                new("Destinazione", cred.Target),
                new("Utente", string.IsNullOrWhiteSpace(cred.User) ? "—" : cred.User),
                new("Password", cred.HasSecret ? "●●●●●●  salvata, cifrata da Windows" : "non salvata", cred.HasSecret ? p.Lume : Theme.Warn),
                new("Tipo", cred.TypeText),
                new("Conservazione", cred.PersistText),
                new("Ultima modifica", When(cred.LastWritten)),
            };
        }
        else
        {
            _credView.Rows = new()
            {
                new("Destinazione", "TERMSRV/" + HostDiscovery.StripDefaultPort(c.Host.Trim())),
                new("Stato", "nessuna credenziale salvata: Windows chiederà utente e password", Theme.Warn),
            };
        }
        _btnRemoveCred.Enabled = cred != null;
        _btnUseUser.Visible = cred?.User is { Length: > 0 } u && !u.Equals(c.User, StringComparison.OrdinalIgnoreCase);

        RdpFile rdp;
        try { rdp = RdpFile.Load(c.RdpPath); } catch { rdp = RdpFile.Parse(RdpFile.DefaultContent); }
        string F(string key, string fallback) =>
            rdp.Get(key) is { } v ? RdpKeyInfo.Format(key, "i", v) : fallback;
        _accessView.Rows = new()
        {
            new("Utente nella connessione", string.IsNullOrWhiteSpace(c.User) ? "non impostato: si usa quello delle credenziali salvate" : c.User),
            new("Chiedi sempre le credenziali", F("prompt for credentials", "no")),
            new("Verifica identità del server", F("authentication level", "avvisa se fallisce (predefinito)")),
            new("Autenticazione a livello di rete", F("enablecredsspsupport", "sì (predefinito)")),
            new("Accesso con Microsoft Entra ID", F("enablerdsaadauth", "no")),
            new("Gateway Desktop remoto", string.IsNullOrWhiteSpace(rdp.Get("gatewayhostname")) ? "nessuno" : rdp.Get("gatewayhostname")!),
        };

        if (_history == null)
        {
            _lastView.Rows = new() { new("Ultimi accessi", "lettura del registro eventi…", p.Muted) };
            _ = LoadHistoryAsync(force: false);
            return;
        }
        var mine = _history.Where(s => HostDiscovery.Normalize(s.Server) == HostDiscovery.Normalize(c.Host)).ToList();
        var ok = mine.FirstOrDefault(s => s.ConnectedAt.HasValue);
        var fail = mine.FirstOrDefault(s => s.Outcome == SessionOutcome.Failed);
        var month = mine.Where(s => s.Start > DateTime.Now.AddDays(-30)).ToList();
        var running = mine.FirstOrDefault(s => s.Outcome == SessionOutcome.Running);
        var rows = new List<KeyValueView.Row>();
        if (running != null)
            rows.Add(new("Sessione aperta ora", $"dal {When(running.ConnectedAt ?? running.Start)}{DomainText(running)}", Theme.Seconds));
        rows.Add(ok != null
            ? new("Ultimo accesso riuscito", When(ok.ConnectedAt!.Value) + DomainText(ok) + (ok.Duration is { } d ? "  ·  durata " + Dur(d) : ""), p.Lume)
            : new("Ultimo accesso riuscito", "nessuno nel registro"));
        rows.Add(fail != null
            ? new("Ultimo tentativo fallito", $"{When(fail.Start)}  ·  {RdpHistory.ReasonWithCode(fail.Reason)}", Theme.Danger)
            : new("Ultimo tentativo fallito", "nessuno"));
        rows.Add(new("Ultimi 30 giorni",
            $"{month.Count(s => s.ConnectedAt.HasValue)} accessi riusciti, {month.Count(s => s.Outcome == SessionOutcome.Failed)} non riusciti"));
        _lastView.Rows = rows;
    }

    private void SaveCredentials()
    {
        if (Current is not { } c) return;
        if (string.IsNullOrWhiteSpace(c.Host))
        {
            ThemedDialog.Info(this, "Credenziali", "Indica prima il computer a cui collegarti.");
            return;
        }
        SavedCredential? cred = null;
        try { cred = CredentialStore.Find(c.Host); } catch { }
        using var dlg = new CredentialDialog(c.Host, cred?.User ?? (string.IsNullOrWhiteSpace(c.User) ? null : c.User));
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            CredentialStore.Save(c.Host, dlg.UserName, dlg.Password);
            _status.Show($"Credenziali salvate in Windows per {c.Host}.", StatusBar.Kind.Ok);
        }
        catch (Exception ex)
        {
            ThemedDialog.Info(this, "Credenziali", ex.Message);
        }
        RefreshLogin(c);
    }

    private void RemoveCredentials()
    {
        if (Current is not { } c) return;
        var cred = CredentialStore.Find(c.Host);
        if (cred == null) return;
        if (!ThemedDialog.Confirm(this, "Rimuovi credenziali",
                $"Rimuovere le credenziali salvate per {cred.Target} ({cred.User})?\nAlla prossima connessione Windows chiederà di nuovo la password.",
                "Rimuovi", danger: true)) return;
        try
        {
            CredentialStore.Delete(cred);
            _status.Show($"Credenziali per {c.Host} rimosse.", StatusBar.Kind.Ok);
        }
        catch (Exception ex)
        {
            ThemedDialog.Info(this, "Credenziali", ex.Message);
        }
        RefreshLogin(c);
    }

    // ------------------------------------------------------------------ Cronologia

    private async Task LoadHistoryAsync(bool force)
    {
        if (_historyLoading) return;
        if (!force && _history != null && DateTime.Now - _historyAt < TimeSpan.FromSeconds(30)) return;
        _historyLoading = true;
        try
        {
            _history = await Task.Run(RdpHistory.Read);
            _historyAt = DateTime.Now;
        }
        catch (Exception ex)
        {
            _history = new List<RdpSession>();
            _status.Show("Impossibile leggere il registro eventi: " + ex.Message, StatusBar.Kind.Warn);
        }
        finally { _historyLoading = false; }
        if (Current is { } c) UpdateDetails(c);
    }

    private void RefreshHistory(RdpConnection? c)
    {
        if (c == null) return;
        bool all = _chipAllHosts.Checked;
        _historyTitle.Text = all ? "Accessi a tutti i computer" : "Accessi a " + HostDiscovery.StripDefaultPort(c.Host.Trim());
        _historyTitle.Invalidate();
        if (_history == null || DateTime.Now - _historyAt > TimeSpan.FromSeconds(30))
        {
            if (_history == null)
            {
                _historyList.Items.Clear();
                _historyFooter.Text = "Lettura del registro eventi…";
            }
            _ = LoadHistoryAsync(force: false);
            if (_history == null) return;
        }
        var items = _history.Where(s => all || HostDiscovery.Normalize(s.Server) == HostDiscovery.Normalize(c.Host)).ToList();
        _historyList.BeginUpdate();
        _historyList.Items.Clear();
        foreach (var s in items) _historyList.Items.Add(s);
        _historyList.EndUpdate();
        string since = RdpHistory.OldestEvent is { } o ? " dal " + o.ToString("d MMMM yyyy", It) : "";
        _historyFooter.Text = items.Count == 0
            ? $"Nessun accesso registrato{since}.  Fonte: registro eventi di Windows (client Desktop remoto)."
            : $"{items.Count} voci{since}  ·  fonte: registro eventi di Windows (client Desktop remoto)";
    }

    private void DrawHistoryRow(Graphics g, Rectangle b, object item, bool hover)
    {
        if (item is not RdpSession s) return;
        var p = Theme.P;
        var r = new RectangleF(b.X, b.Y + 3, b.Width - 4, b.Height - 6);
        if (hover)
        {
            using var path = Theme.Round(r, 9);
            using var hb = new SolidBrush(p.Surface);
            g.FillPath(hb, path);
        }
        (Color color, string tag) = s.Outcome switch
        {
            SessionOutcome.Connected => (p.Lume, "RIUSCITA"),
            SessionOutcome.Failed => (Theme.Danger, "NON RIUSCITA"),
            SessionOutcome.Running => (Theme.Seconds, "IN CORSO"),
            _ => (p.Muted, "INTERROTTA"),
        };
        float cy = r.Y + r.Height / 2;
        using (var halo = new SolidBrush(Theme.A(color, 45))) g.FillEllipse(halo, r.X + 10, cy - 7, 14, 14);
        using (var dot = new SolidBrush(color)) g.FillEllipse(dot, r.X + 13, cy - 4, 8, 8);

        var ts = TextRenderer.MeasureText(tag, Theme.LabelBold);
        var tagRect = new RectangleF(r.Right - ts.Width - 18, cy - 10, ts.Width + 8, 20);
        using (var tp = Theme.Round(tagRect, 5))
        using (var tb = new SolidBrush(Theme.A(color, 26)))
            g.FillPath(tb, tp);
        TextRenderer.DrawText(g, tag, Theme.LabelBold, Rectangle.Round(tagRect), color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        string line1 = When(s.Start) + (_chipAllHosts.Checked ? "   ·   " + s.Server : "");
        string line2 = s.Outcome switch
        {
            SessionOutcome.Connected => "Accesso riuscito" + DomainText(s) +
                (s.Duration is { } d ? "  ·  durata " + Dur(d) : "") +
                (s.Reason.HasValue ? "  ·  " + RdpHistory.ReasonText(s.Reason) : ""),
            SessionOutcome.Failed => "Non riuscita  ·  " + RdpHistory.ReasonWithCode(s.Reason),
            SessionOutcome.Running => "Connessa da " + Dur(DateTime.Now - (s.ConnectedAt ?? s.Start)) + DomainText(s),
            _ => s.ConnectedAt.HasValue ? "Sessione terminata, esito non registrato" + DomainText(s) : "Interrotta prima dell'accesso",
        };
        int tx = (int)r.X + 36, tw = (int)(tagRect.X - tx - 10);
        TextRenderer.DrawText(g, line1, Theme.ButtonFont, new Rectangle(tx, (int)r.Y + 9, tw, 20), p.Text,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, line2, Theme.Small, new Rectangle(tx, (int)r.Y + 30, tw, 18), p.Muted,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        using var sep = new Pen(Theme.A(p.Border, 120));
        g.DrawLine(sep, r.X + 36, b.Bottom - 1, r.Right - 8, b.Bottom - 1);
    }

    // ------------------------------------------------------------------ File .rdp

    private void RefreshRdp(RdpConnection c)
    {
        // il file mostrato è quello che verrà usato alla prossima connessione
        if (_monitors.Count > 0 && !string.IsNullOrWhiteSpace(c.Host))
        {
            try { Launcher.WriteRdp(c, _monitors); } catch { }
        }
        _rdpPath.Text = c.RdpPath;
        _rdpList.BeginUpdate();
        _rdpList.Items.Clear();
        try
        {
            if (File.Exists(c.RdpPath))
                foreach (var (k, t, v) in RdpFile.Load(c.RdpPath).Lines)
                    _rdpList.Items.Add(new RdpRow(k, t, v));
        }
        catch (Exception ex)
        {
            _status.Show("Impossibile leggere il file .rdp: " + ex.Message, StatusBar.Kind.Warn);
        }
        _rdpList.EndUpdate();
        if (_rdpList.Items.Count == 0) _rdpPath.Text = "Il file verrà creato alla prima connessione.";
    }

    private void DrawRdpRow(Graphics g, Rectangle b, object item, bool hover)
    {
        if (item is not RdpRow row) return;
        var p = Theme.P;
        var r = new RectangleF(b.X, b.Y + 2, b.Width - 4, b.Height - 4);
        if (hover)
        {
            using var path = Theme.Round(r, 8);
            using var hb = new SolidBrush(p.Surface);
            g.FillPath(hb, path);
        }
        string value = RdpKeyInfo.Format(row.Key, row.Type, row.Value);
        Color vc = value == "sì" ? p.Lume : value is "no" or "—" or "nessuna" ? p.Muted : p.Text;
        int valueW = (int)(r.Width * 0.42f);
        TextRenderer.DrawText(g, value, Theme.Body, new Rectangle((int)r.Right - valueW - 12, (int)r.Y, valueW, (int)r.Height), vc,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        int lw = (int)(r.Width - valueW - 30);
        TextRenderer.DrawText(g, RdpKeyInfo.Describe(row.Key), Theme.Body, new Rectangle((int)r.X + 12, (int)r.Y + 4, lw, 20),
            RdpKeyInfo.IsKnown(row.Key) ? p.Text : p.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, $"{row.Key}:{row.Type}", Mono, new Rectangle((int)r.X + 12, (int)r.Y + 24, lw, 16), Theme.A(p.Muted, 200),
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        using var sep = new Pen(Theme.A(p.Border, 110));
        g.DrawLine(sep, r.X + 12, b.Bottom - 1, r.Right - 8, b.Bottom - 1);
    }

    // ------------------------------------------------------------------ Computer trovato

    private void RefreshFound(FoundHost fh)
    {
        _foundHost.Text = fh.Host;
        SavedCredential? cred = null;
        try { cred = CredentialStore.Find(fh.Host); } catch { }
        _foundView.Rows = new()
        {
            new("Computer", fh.Host),
            new("Utente", string.IsNullOrWhiteSpace(fh.User) ? "non salvato" : fh.User),
            new("Credenziali salvate", cred != null ? $"sì, {cred.TypeText.ToLowerInvariant()} (modificate il {cred.LastWritten.ToString("d MMMM yyyy", It)})" : "no",
                cred != null ? Theme.P.Lume : null),
            new("Trovato in", string.Join(", ", fh.Sources)),
        };
    }

    // ------------------------------------------------------------------ formattazione

    private static string When(DateTime t) => t.ToString("ddd d MMM yyyy  ·  HH:mm", It);

    private static string Dur(TimeSpan d) =>
        d.TotalSeconds < 60 ? $"{(int)d.TotalSeconds} s" :
        d.TotalMinutes < 60 ? $"{(int)d.TotalMinutes} min" :
        d.TotalHours < 24 ? $"{(int)d.TotalHours} h {d.Minutes} min" :
        $"{(int)d.TotalDays} g {d.Hours} h";

    private static string DomainText(RdpSession s) =>
        s.Domain != null ? $"  ·  {s.Domain}, sessione {s.SessionId}" : "";
}
