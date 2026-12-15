<div align="center">

<img src="assets/icon.png" alt="Desktop Monitor" width="112" height="112">

# Desktop Monitor

**Gestione delle connessioni Desktop remoto con scelta precisa dei monitor, VPN automatica e cronologia degli accessi.**

[![Release](https://img.shields.io/github/v/release/DagoExe/DesktopMonitor?label=release)](https://github.com/DagoExe/DesktopMonitor/releases/latest)
![Piattaforma](https://img.shields.io/badge/piattaforma-Windows%2010%20%7C%2011-0078D4)
![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)
![UI](https://img.shields.io/badge/UI-WinForms-555)
[![Licenza](https://img.shields.io/badge/licenza-MIT-green)](LICENSE)

<br>

<img src="assets/screenshot.png" alt="Finestra principale di Desktop Monitor: elenco delle connessioni, impostazioni della connessione, scelta dei monitor e pannello dei passi durante una connessione" width="860">

</div>

---

## Indice

- [Panoramica](#panoramica)
- [Funzionalità](#funzionalità)
- [Requisiti](#requisiti)
- [Installazione](#installazione)
- [Guida rapida](#guida-rapida)
- [Monitor](#monitor)
- [Passi della connessione](#passi-della-connessione)
- [Connessione senza avviso di sicurezza](#connessione-senza-avviso-di-sicurezza)
- [VPN automatica](#vpn-automatica)
- [Credenziali, cronologia e file .rdp](#credenziali-cronologia-e-file-rdp)
- [Riga di comando e collegamenti](#riga-di-comando-e-collegamenti)
- [Dati e sicurezza](#dati-e-sicurezza)
- [Aspetto e personalizzazione](#aspetto-e-personalizzazione)
- [Compilazione dai sorgenti](#compilazione-dai-sorgenti)
- [Struttura del progetto](#struttura-del-progetto)
- [Risoluzione dei problemi](#risoluzione-dei-problemi)
- [Versioni](#versioni)
- [Licenza](#licenza)

---

## Panoramica

**Desktop Monitor** è un'app per Windows che raccoglie in un unico posto le connessioni Desktop remoto e permette di decidere, per ognuna, **su quali monitor aprirla**: alcuni monitor a schermo intero, tutti i monitor, oppure una finestra su un monitor preciso.

L'app non sostituisce il client di Windows: ogni sessione viene aperta da **`mstsc.exe`** con un normale file `.rdp`. Desktop Monitor prepara le impostazioni giuste, attiva la VPN se serve e avvia la connessione. Tutto ciò che funziona con Connessione Desktop remoto continua a funzionare allo stesso modo.

Problemi che risolve:

| Problema con il client standard | Come lo risolve Desktop Monitor |
| --- | --- |
| Gli ID dei monitor di `mstsc` non coincidono con i numeri di Windows e `selectedmonitors` va scritto a mano | Mostra la disposizione reale dei monitor; si sceglie con un clic e gli ID vengono letti da `mstsc /l` |
| Da aprile 2026 ogni file `.rdp` mostra l'avviso "Connessione remota sconosciuta" | Avvia la sessione con `mstsc /v:<computer>`, che non mostra l'avviso |
| Prima di collegarsi bisogna ricordarsi di accendere la VPN | Controlla da quale rete passa il traffico e, se serve, avvia la VPN e aspetta che sia attiva |
| Credenziali, elenco recenti e certificati sono sparsi in Windows | Li mostra per ogni connessione e permette di rimuoverli |

## Funzionalità

- **Monitor per connessione**: monitor scelti a schermo intero, tutti i monitor, oppure finestra su un monitor (anche già a schermo intero).
- **Monitor principale remoto**: con il clic destro si sceglie quale monitor è il principale nella sessione remota.
- **Nessun avviso di sicurezza** all'apertura della connessione.
- **Passi della connessione visibili**: verifica, rete, VPN, computer, file `.rdp` e avvio, ognuno con stato, tempo e dettagli; in caso di errore si vede dove si è fermata e si può riprovare.
- **Errori spiegati**: cosa è successo, cosa fare e dettagli tecnici da copiare, con un registro degli errori.
- **VPN automatica**: Zyxel SecuExtender, Tailscale e VPN di Windows, con controllo della rotta di rete.
- **Risorse locali** salvate per ogni connessione: Appunti, Stampanti, Unità, Smart card, WebAuthn.
- **Schede di dettaglio**: credenziali salvate, cronologia degli accessi dal registro eventi, impostazioni del file `.rdp` spiegate in italiano.
- **Trovati in Windows**: elenca i computer già usati con Desktop remoto e li aggiunge con un clic.
- **Importazione** di file `.rdp` esistenti.
- **Collegamenti sul desktop** che aprono direttamente una connessione.
- **Opzioni avanzate**: apre la finestra standard di Windows (`mstsc /edit`) sul file `.rdp` della connessione.
- **Tema scuro** ispirato ai quadranti degli orologi, in tre colori.

## Requisiti

| Requisito | Note |
| --- | --- |
| Windows 10 o 11 (x64) | Usa il client Desktop remoto incluso in Windows (`mstsc.exe`) |
| [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) | Già presente se è installato l'SDK .NET 9 |
| *(facoltativo)* Zyxel SecuExtender, Tailscale o un profilo VPN di Windows | Solo per le connessioni che passano da una VPN |

Non servono privilegi di amministratore.

## Installazione

Versione attuale: **[1.1.1](https://github.com/DagoExe/DesktopMonitor/releases/tag/v1.1.1)**.

1. Scaricare `DesktopMonitor.exe` dall'ultima [release](https://github.com/DagoExe/DesktopMonitor/releases/latest).
2. Copiarlo in una cartella a scelta, per esempio `%LOCALAPPDATA%\Programs\Desktop Monitor`.
3. Avviarlo. Non c'è un programma di installazione e l'app non modifica il registro di sistema per funzionare.

**Aggiornamento:** chiudere l'app e sostituire `DesktopMonitor.exe` con quello nuovo. Connessioni e impostazioni restano in `%APPDATA%\DesktopMonitor`, e i collegamenti sul desktop continuano a funzionare se l'eseguibile resta nella stessa cartella.

> [!NOTE]
> L'eseguibile non è firmato digitalmente: al primo avvio Windows SmartScreen può mostrare un avviso. Scegliere **Ulteriori informazioni › Esegui comunque**.

## Guida rapida

1. **Aggiungere una connessione**: inserire nome, computer (nome o indirizzo IP) e utente. In alternativa usare **Importa .rdp…** oppure la sezione **Trovati in Windows**.
2. **Scegliere i monitor**: fare clic sui riquadri dei monitor da usare. Con il clic destro si indica il monitor principale della sessione remota.
3. **Impostare la VPN** se il computer si raggiunge solo da una rete privata (vedi [VPN automatica](#vpn-automatica)).
4. **Connettersi** con il pulsante *Connetti*, con un doppio clic sulla connessione o con **Invio**.

| Comando | Azione |
| --- | --- |
| Doppio clic / Invio | Connette la connessione selezionata |
| Canc | Elimina la connessione selezionata, dopo conferma (in *Trovati in Windows*: rimuove le tracce da Windows) |
| Pulsante *Rileva* | Rilegge i monitor collegati e i loro ID da `mstsc /l` |
| Clic destro su un monitor | Lo imposta come principale nella sessione remota |
| Ctrl+Alt+Pausa (nella sessione) | Passa da schermo intero a finestra e viceversa |

## Monitor

Ogni connessione può usare una di tre modalità:

| Modalità | Comportamento | Impostazioni `.rdp` |
| --- | --- | --- |
| **Monitor scelti** | Schermo intero sui monitor selezionati | `screen mode id:i:2`, `use multimon:i:1`, `selectedmonitors:s:…` |
| **Tutti i monitor** | Schermo intero su tutti i monitor | `screen mode id:i:2`, `use multimon:i:1` |
| **Finestra** | Finestra centrata sul monitor scelto, con dimensioni configurabili | `use multimon:i:0`, `winposstr` |

In modalità *Finestra* l'interruttore **Schermo intero** apre la sessione già a schermo intero su quel monitor, alla sua risoluzione. Ctrl+Alt+Pausa la riporta in finestra con le dimensioni indicate.

**Come vengono riconosciuti i monitor.** `mstsc` numera i monitor diversamente da Windows. L'app esegue `mstsc /l` senza mostrarne la finestra, legge l'elenco reale e lo abbina ai monitor di Windows in base alle coordinate. Siccome `mstsc /l` fa suonare a Windows l'avviso di notifica, l'elenco viene salvato insieme alla disposizione dei monitor e riletto solo quando questa cambia (monitor collegati, scollegati o spostati) oppure con il pulsante **Rileva**: negli altri avvii non si sente nulla. Se la lettura non riesce, gli ID vengono stimati dall'ordine di Windows e la barra di stato lo segnala. I monitor scelti vengono salvati con il nome del dispositivo (`\\.\DISPLAY1`, …), quindi restano corretti anche se gli ID cambiano.

## Passi della connessione

Premendo *Connetti* compare, sopra la barra di stato, un pannello con i passi della connessione. Ogni passo mostra lo stato, il tempo impiegato e l'ultimo messaggio; passando sopra un passo con il mouse se ne leggono la descrizione e la cronologia dei messaggi (per esempio gli stati della VPN).

| Passo | Cosa fa |
| --- | --- |
| **Verifica** | Controlla che il computer sia indicato e che i monitor scelti siano collegati e rilevati |
| **Rete** | Risolve il nome del computer e trova la scheda di rete da cui passa il traffico |
| **VPN** | Se il traffico non passa dalla VPN della connessione, la avvia e aspetta che sia attiva |
| **Computer** | Controlla che il computer risponda sulla porta di Desktop remoto (3389, o quella indicata con `computer:porta`) |
| **File .rdp** | Scrive monitor e risorse locali nel file `.rdp` della connessione |
| **Desktop remoto** | Avvia `mstsc`, aspetta la sua finestra e rimette a posto `Documenti\Default.rdp` |

| Indicatore | Significato |
| --- | --- |
| Cerchio vuoto | In attesa |
| Anello che gira | In corso |
| ✓ | Completato |
| Trattino | Non necessario (per esempio nessuna VPN) |
| ! arancione | Completato con un avviso: la connessione prosegue (per esempio il computer non risponde sulla porta, ma `mstsc` prova comunque) |
| × rosso | Non riuscito: la connessione si ferma |

Durante la connessione *Connetti* diventa **Annulla** (anche nel pannello). Se un passo non riesce, il pannello resta aperto con l'errore e il pulsante **Riprova**; se va tutto bene si chiude da solo dopo qualche secondo. Chiudendo l'app a metà connessione, l'app annulla e si chiude solo dopo aver rimesso a posto `Default.rdp`.

I **collegamenti sul desktop** mostrano gli stessi passi in una piccola finestra, che si chiude da sola quando la sessione è avviata.

### Errori

Gli errori vengono mostrati in una finestra che spiega **cosa è successo**, **cosa si può fare** e, con *Dettagli tecnici*, l'errore completo; *Copia dettagli* lo copia negli appunti, *Apri registro* apre il registro degli errori (`%APPDATA%\DesktopMonitor\errori.log`). Anche gli errori imprevisti vengono registrati e spiegati invece di chiudere l'app.

Se `connections.json` non si riesce a leggere (per esempio è danneggiato), l'app ne salva una copia (`connections.danneggiato-<data>.json`) prima di partire con un elenco vuoto; se nemmeno la copia riesce, il salvataggio resta disattivato per non sovrascrivere il file.

## Connessione senza avviso di sicurezza

Da aprile 2026 Windows mostra l'avviso **"Connessione remota sconosciuta"** ogni volta che si apre un file `.rdp`. Con l'opzione **Connetti senza avviso di sicurezza** l'app non apre il file:

1. copia per un istante le impostazioni della connessione in `Documenti\Default.rdp`;
2. avvia `mstsc /v:<computer>`, come se il nome fosse stato scritto nella finestra di Desktop remoto (che non mostra l'avviso);
3. ripristina `Default.rdp` identico a prima.

Una copia di sicurezza del `Default.rdp` originale viene conservata in `%APPDATA%\DesktopMonitor\Default.rdp.originale`.

Le **risorse locali condivise** (Appunti, Stampanti, Unità, Smart card, WebAuthn) si scelgono nell'app e vengono salvate per ogni connessione, al posto delle caselle dell'avviso.

## VPN automatica

Prima di connettersi l'app controlla **da quale scheda di rete passa il traffico** verso il computer remoto. Un semplice ping non basta: la rete remota può usare gli stessi indirizzi di quella di casa (per esempio `192.168.1.x`) e senza VPN si finirebbe su un altro dispositivo.

Se il traffico non passa dalla VPN scelta, l'app:

1. avvia la VPN;
2. aspetta che sia attiva e che la porta di Desktop remoto (3389) risponda, fino a **3 minuti** (nel frattempo il pulsante diventa *Annulla*);
3. apre la sessione.

Funziona anche dai collegamenti sul desktop. Le connessioni senza VPN impostata vengono configurate da sole quando il loro traffico passa già da una VPN nota.

| VPN | Come viene avviata |
| --- | --- |
| **Zyxel SecuExtender** | Automazione della finestra del client (non ha una riga di comando) |
| **Tailscale** | `tailscale up` |
| **VPN di Windows** (Impostazioni › Rete › VPN) | `rasdial`, oppure la finestra standard se servono credenziali |

<details>
<summary><strong>Dettagli su Zyxel SecuExtender</strong></summary>

- L'app apre la finestra di SecuExtender, seleziona il **server** indicato nella connessione (se non è nell'elenco lo scrive; vuoto = quello già scelto), inserisce utente e password salvati con **Password VPN…** e preme *Connect*. A VPN attiva la rimette nell'area di notifica.
- Le credenziali sono in Gestione credenziali di Windows, una voce per server: `DesktopMonitor/VPN/zyxel/<server>`, con ripiego su `DesktopMonitor/VPN/zyxel`.
- Se per il server scelto non c'è una password salvata, l'app non preme *Connect*: si digita la password nella finestra di SecuExtender e l'app aspetta.
- **Certificato non attendibile** ("This Connection is Untrusted", tipico dei certificati autofirmati dei firewall): la prima volta si conferma a mano. Quando la VPN si attiva, l'app memorizza soggetto ed emittente del certificato e le volte successive conferma da sola, **solo se il certificato è identico**. Se cambia non conferma e avvisa nella barra di stato. Cambiando server il certificato memorizzato si azzera.

</details>

<details>
<summary><strong>Stessi indirizzi a casa e in ufficio</strong></summary>

Quando la rete di casa e quella remota usano gli stessi indirizzi, la rotta della rete di casa ha la metrica più bassa: Windows passa a quella della VPN solo dopo che la risoluzione ARP sulla rete di casa fallisce. A VPN attiva l'app manda quindi un ping al computer per far scattare quel controllo, poi ricontrolla la rotta.

Se a casa esiste davvero un dispositivo con quell'indirizzo, la rotta resta locale e l'app **non si connette**, per non aprire la sessione sul computer sbagliato.

</details>

## Credenziali, cronologia e file .rdp

Ogni connessione ha tre schede di dettaglio:

- **Accesso**: credenziali salvate in Gestione credenziali di Windows (`TERMSRV/<computer>`): utente, tipo, conservazione e ultima modifica. La password non è mai leggibile, nemmeno dall'app. Pulsanti per salvare, cambiare o rimuovere le credenziali, impostazioni di accesso del file `.rdp` e riepilogo degli ultimi accessi.
- **Cronologia**: accessi ricostruiti dal registro eventi `Microsoft-Windows-TerminalServices-RDPClient/Operational`, con esito, durata, motivo e codice di chiusura, dominio e sessione.
- **File .rdp**: tutte le impostazioni del file che verrà usato, ognuna con una descrizione in italiano.

**Opzioni avanzate di Windows…** apre la finestra standard (`mstsc /edit`) sul file `.rdp` della connessione. Le opzioni salvate lì vengono mantenute: l'app sovrascrive solo computer, utente e impostazioni dei monitor.

### Trovati in Windows

La sezione elenca i computer usati in passato con Desktop remoto (credenziali salvate, elenco dei recenti) che non sono ancora nell'app; si aggiungono con un clic.

**Rimuovi da Windows** (o Canc), dopo una conferma, elimina:

- le credenziali `TERMSRV/<computer>`;
- la voce nell'elenco dei recenti (`HKCU\Software\Microsoft\Terminal Server Client\Default`);
- la chiave `HKCU\Software\Microsoft\Terminal Server Client\Servers\<computer>` (utente suggerito e certificato accettato).

L'operazione non si può annullare.

## Riga di comando e collegamenti

Una connessione si può aprire direttamente, senza mostrare la finestra principale:

```powershell
& "Desktop Monitor.exe" --connect "<nome o id della connessione>"
```

| Codice di uscita | Significato |
| --- | --- |
| `0` | Connessione avviata |
| `1` | Connessione non trovata o errore |
| `2` | Argomento mancante |

Il pulsante **Collegamento sul desktop** crea un file `.lnk` che esegue esattamente questo comando con l'ID della connessione. La VPN viene gestita anche in questo caso.

## Dati e sicurezza

| Dato | Posizione |
| --- | --- |
| Connessioni e preferenze | `%APPDATA%\DesktopMonitor\connections.json` |
| File `.rdp` (uno per connessione) | `%APPDATA%\DesktopMonitor\rdp\<id>.rdp` |
| Copia di `Default.rdp` | `%APPDATA%\DesktopMonitor\Default.rdp.originale` |
| ID dei monitor letti da `mstsc /l` | `%APPDATA%\DesktopMonitor\monitors.json` |
| Registro degli errori | `%APPDATA%\DesktopMonitor\errori.log` (il precedente in `errori.old.log`) |
| Password di Desktop remoto | Gestione credenziali di Windows (`TERMSRV/<computer>`) |
| Password VPN | Gestione credenziali di Windows (`DesktopMonitor/VPN/…`) |

- **Le password non vengono mai scritte su file.** Sono conservate cifrate da Windows in Gestione credenziali, come fa il client standard, e nessuna app può rileggerle in chiaro.
- L'app non invia dati in rete: l'unico traffico è quello di Desktop remoto e della VPN.
- `connections.json` è un normale file JSON: si può salvare o copiare su un altro PC per spostare le connessioni (le password andranno reinserite).

## Aspetto e personalizzazione

Il tema scuro è ispirato ai quadranti opachi degli orologi da campo: indici luminosi, minuteria a binario e testi in Bahnschrift. I monitor selezionati diventano piccoli quadranti con il numero luminoso; il triangolo arancione indica il monitor principale nella sessione remota.

In alto a destra si sceglie il **quadrante**; la scelta viene ricordata.

| Quadrante | Colore dell'indice |
| --- | --- |
| Verde | lume C3 |
| Blu | lume BGW9 |
| Marrone | lume C3 |

### Icona

L'icona (`assets/DesktopMonitor.ico`) è disegnata via codice da `src/IconPainter.cs`. Per rigenerarla, anche con un altro quadrante:

```powershell
dotnet build -c Release -r win-x64
```
```powershell
pwsh -File tools\make-icon.ps1 -Dial verde
```

Lo script scrive anche `assets/icon-preview.png` con l'anteprima di tutte le dimensioni su sfondo chiaro e scuro. Dopo averla rigenerata, ripubblicare l'app.

## Compilazione dai sorgenti

Serve l'[SDK .NET 9](https://dotnet.microsoft.com/download/dotnet/9.0).

```powershell
git clone https://github.com/DagoExe/DesktopMonitor.git
```
```powershell
cd DesktopMonitor
```
```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

Il risultato è `dist\Desktop Monitor.exe`, un unico file che richiede il .NET 9 Desktop Runtime. Per un eseguibile che funziona anche senza runtime installato usare `--self-contained true` (il file sarà molto più grande).

## Struttura del progetto

```
DesktopMonitor/
├── DesktopMonitor.csproj      Progetto .NET 9 (WinForms + UIAutomation)
├── assets/                    Icona dell'app e anteprime
├── tools/
│   └── make-icon.ps1          Rigenera l'icona da IconPainter
└── src/
    ├── Program.cs             Avvio, AppUserModelID, opzione --connect
    ├── Connection.cs          Modello delle connessioni e salvataggio in JSON
    ├── RdpFile.cs             Lettura/scrittura dei file .rdp e avvio di mstsc a passi (Launcher)
    ├── ConnectSteps.cs        Passi della connessione e loro avanzamento (ConnectProgress)
    ├── StepsView.cs           Pannello dei passi e finestrella dei collegamenti sul desktop
    ├── Errors.cs              Spiegazione degli errori, finestra di errore e registro
    ├── MonitorDetector.cs     Rilevamento dei monitor e abbinamento con "mstsc /l"
    ├── MonitorLayoutControl.cs  Disegno interattivo della disposizione dei monitor
    ├── Vpn.cs                 Controllo della rotta, avvio delle VPN, automazione di SecuExtender
    ├── WindowsData.cs         Gestione credenziali, cronologia dal registro eventi, computer trovati
    ├── MainForm.cs            Finestra principale
    ├── MainForm.Details.cs    Schede Accesso, Cronologia, File .rdp e Trovati in Windows
    ├── Controls.cs            Controlli grafici personalizzati (pulsanti, liste, dialoghi)
    ├── Theme.cs               Palette dei quadranti e disegno degli elementi a tema
    └── IconPainter.cs         Disegno dell'icona dell'app
```

## Risoluzione dei problemi

**All'avvio si sente il suono di notifica di Windows.**
È `mstsc /l`, usato per leggere gli ID dei monitor: Windows emette il suono quando crea la sua finestra, che resta comunque invisibile. Succede solo al primo avvio, dopo un cambio di monitor o premendo **Rileva**; negli altri avvii gli ID salvati vengono riusati.

**Non è chiaro perché la connessione non parte.**
Il pannello dei passi indica quello che non è riuscito; passandoci sopra si leggono tutti i messaggi. Nella finestra di errore *Dettagli tecnici* e *Apri registro* mostrano l'errore completo, utile da allegare a una segnalazione.

**La sessione si apre sui monitor sbagliati.**
Controllare nella barra di stato se gli ID sono stati letti da `mstsc /l`. Se sono stati stimati, premere **Rileva** per ripetere la lettura. Dopo un cambio di monitor gli ID vengono riletti da soli al successivo avvio; se l'app era già aperta, premere **Rileva** prima di connettersi.

**La VPN si attiva ma l'app non si connette.**
Se la rete di casa usa gli stessi indirizzi di quella remota e a casa esiste un dispositivo con lo stesso indirizzo del computer remoto, l'app si ferma volutamente per non aprire la sessione sul dispositivo sbagliato. La soluzione è cambiare gli indirizzi della rete di casa (per esempio dal router) in modo che non coincidano con quelli remoti.

**SecuExtender non preme "Connect".**
Per il server scelto non c'è una password salvata: inserirla con **Password VPN…** oppure digitarla nella finestra di SecuExtender; l'app aspetta.

**L'avviso "This Connection is Untrusted" non viene più confermato da solo.**
Il certificato del server VPN è cambiato. Verificare che il cambio sia atteso, confermare a mano una volta: il nuovo certificato verrà memorizzato.

## Versioni

### [1.1.1](https://github.com/DagoExe/DesktopMonitor/releases/tag/v1.1.1)

- Con il pannello dei passi aperto i pulsanti *Connetti/Annulla*, *Opzioni avanzate* e *Collegamento sul desktop* restano sempre visibili: prima, alla dimensione predefinita della finestra, la mappa dei monitor li copriva.
- Pannello dei passi più compatto; mentre è aperto la mappa dei monitor si restringe e la riga di aiuto sotto le modalità si nasconde.

### [1.1.0](https://github.com/DagoExe/DesktopMonitor/releases/tag/v1.1.0)

- **Passi della connessione**: un pannello mostra verifica, rete, VPN, computer, file `.rdp` e avvio di Desktop remoto, ognuno con stato, durata e messaggi; *Annulla* e *Riprova* direttamente dal pannello.
- Nuovi controlli prima di avviare `mstsc`: nome del computer, scheda di rete usata e risposta sulla porta di Desktop remoto (segnalati come avvisi, senza bloccare).
- I collegamenti sul desktop mostrano i passi in una piccola finestra invece di connettersi senza dire nulla.
- **Errori spiegati**: finestra con messaggio, suggerimento, dettagli tecnici copiabili e registro `errori.log`; gli errori imprevisti non chiudono più l'app.
- Messaggi più chiari quando la VPN non si attiva, quando SecuExtender o Tailscale non sono installati, quando i monitor non sono ancora rilevati o non sono collegati.
- `connections.json` danneggiato: ne viene salvata una copia invece di sovrascriverlo.
- Chiudendo l'app durante una connessione, `Documenti\Default.rdp` viene sempre ripristinato.

### [1.0.1](https://github.com/DagoExe/DesktopMonitor/releases/tag/v1.0.1)

- All'avvio non compare più per un attimo la finestra di Desktop remoto: `mstsc /l` viene letto senza mostrarla.
- All'avvio non si sente più il suono di notifica di Windows: gli ID dei monitor vengono salvati insieme alla disposizione dei monitor e `mstsc /l` viene rieseguito solo se questa cambia o premendo **Rileva**. L'avvio è anche più rapido.

### [1.0.0](https://github.com/DagoExe/DesktopMonitor/releases/tag/v1.0.0)

- Prima versione.

## Licenza

Distribuito con licenza [MIT](LICENSE). © 2026 Claudio D'Agosta.
