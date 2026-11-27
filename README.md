# Desktop Monitor

App Windows (WinForms, .NET 9) per gestire le connessioni Desktop remoto e scegliere **su quali monitor** aprire ogni connessione. La connessione usa sempre il client standard di Windows (`mstsc.exe`) con un normale file `.rdp`.

## Avvio
`dist\Desktop Monitor.exe` (serve il runtime .NET 9 Desktop, già presente con l'SDK).

Ricompilare:
```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

## Aspetto
Tema scuro ispirato ai quadranti opachi del Baltic Hermétique Tourer: indici "lume", minuteria a binario, testi in Bahnschrift.
In alto a destra si sceglie il **quadrante**: Verde (lume C3), Blu (lume BGW9), Marrone (lume C3). La scelta viene ricordata.
I monitor selezionati diventano "quadranti" con il numero luminoso; il triangolo arancione indica il principale remoto.

L'icona dell'app (quadrante con piccolo monitor) è in `assets\DesktopMonitor.ico` ed è disegnata da `src\IconPainter.cs`.
Per rigenerarla, anche con un altro quadrante: `dotnet build -c Release -r win-x64`, poi `pwsh -File tools\make-icon.ps1 -Dial verde` e infine ripubblica.

## Funzioni
- **Monitor per connessione**: clic sui riquadri per scegliere i monitor (schermo intero), oppure "tutti i monitor", oppure "finestra" centrata su un monitor. In "finestra" l'interruttore **Schermo intero** apre la sessione già a schermo intero su quel monitor (risoluzione del monitor); Ctrl+Alt+Pausa la riporta in finestra con la dimensione indicata.
- **Clic destro** su un monitor: lo mette per primo in `selectedmonitors` (principale nella sessione remota).
- Gli **ID di mstsc** (diversi dai numeri di Windows) vengono letti da `mstsc /l` all'avvio: per un attimo compare la sua finestra, che si chiude da sola.
- **Opzioni avanzate di Windows…**: apre la finestra standard (`mstsc /edit`) sul `.rdp` della connessione. Le opzioni salvate lì vengono mantenute; l'app sovrascrive solo computer, utente e impostazioni dei monitor.
- **Connetti senza avviso di sicurezza**: da aprile 2026 Windows mostra "Connessione remota sconosciuta" ogni volta che si apre un file `.rdp`. L'app non apre il file: avvia `mstsc /v:<computer>` (come scrivere il nome nella finestra di Desktop remoto, che non mostra l'avviso). Le impostazioni vengono copiate per un attimo in `Documenti\Default.rdp`, che poi viene ripristinato identico; una copia di sicurezza dell'originale è in `%APPDATA%\DesktopMonitor\Default.rdp.originale`.
- **VPN necessaria**: prima di connettersi l'app controlla da quale scheda di rete passa il traffico verso il computer (non basta un ping: la rete remota può usare gli stessi indirizzi di quella di casa, es. 192.168.1.x). Se non passa dalla VPN scelta, la avvia, aspetta che sia attiva e che la porta di Desktop remoto risponda (fino a 3 minuti; il pulsante diventa "Annulla"), poi apre la sessione. Funziona anche dai collegamenti sul desktop.
  - *Stessi indirizzi a casa e in ufficio*: la rotta della rete di casa ha la metrica più bassa e Windows passa a quella della VPN solo dopo che l'ARP sulla rete di casa fallisce. A VPN attiva l'app manda quindi un ping al computer per far scattare quel controllo, poi ricontrolla la rotta (se a casa esiste davvero un dispositivo con quell'indirizzo, la rotta resta locale e l'app non si connette).
  - *Zyxel SecuExtender* (non ha riga di comando): l'app ne apre la finestra, seleziona il **Server** indicato nella connessione (se non è nell'elenco lo scrive; vuoto = quello già scelto), inserisce utente e password salvati con **Password VPN…** e preme "Connect"; a VPN attiva la rimette nell'area di notifica. Le credenziali sono in Gestione credenziali, una voce per server (`DesktopMonitor/VPN/zyxel/<server>`, con ripiego su `DesktopMonitor/VPN/zyxel`). Se il server cambia e per quello nuovo non c'è una password salvata, l'app non preme "Connect": si digita la password nella finestra di SecuExtender e l'app aspetta.
  - *Certificato non attendibile* ("This Connection is Untrusted", certificato autofirmato del firewall): la prima volta si preme YES a mano; quando la VPN si attiva l'app memorizza quel certificato (soggetto ed emittente) nella connessione e le volte successive preme YES da sola, **solo se il certificato è identico**. Se cambia, l'app non conferma e avvisa nella barra di stato. Cambiando server il certificato memorizzato si azzera.
  - *Tailscale*: `tailscale up`. *VPN di Windows* (Impostazioni › Rete › VPN): `rasdial`, oppure la finestra standard se servono credenziali.
  - Le connessioni mai impostate vengono configurate da sole quando il loro traffico passa già da una VPN nota.
- **Risorse locali condivise** (Appunti, Stampanti, Unità, Smart card, WebAuthn): scelte salvate per ogni connessione, al posto delle caselle dell'avviso.
- **Schede di dettaglio** per ogni connessione:
  - *Accesso*: credenziali salvate in Gestione credenziali (`TERMSRV/<computer>`: utente, tipo, conservazione, ultima modifica; la password non è mai leggibile), pulsanti per salvarle/cambiarle o rimuoverle, impostazioni di accesso del `.rdp` e riepilogo degli ultimi accessi.
  - *Cronologia*: accessi ricostruiti dal registro eventi `Microsoft-Windows-TerminalServices-RDPClient/Operational` (esito, durata, motivo e codice di chiusura, dominio e sessione).
  - *File .rdp*: tutte le impostazioni del file che verrà usato, con descrizione in italiano.
- **Trovati in Windows**: computer usati in passato con Desktop remoto (credenziali salvate, elenco recenti) che non sono ancora nell'app, aggiungibili con un clic. **Rimuovi da Windows** (o tasto Canc) elimina, dopo conferma, le credenziali `TERMSRV/<computer>`, la voce nell'elenco recenti (`HKCU\Software\Microsoft\Terminal Server Client\Default`, MRU) e la chiave `Servers\<computer>` (utente suggerito e certificato accettato).
- **Importa .rdp…**: importa file `.rdp` esistenti (l'originale non viene toccato).
- **Collegamento sul desktop**: crea un `.lnk` che esegue `"Desktop Monitor.exe" --connect "<id>"`.
- Doppio clic o Invio sulla lista = connetti.

## Dati
`%APPDATA%\DesktopMonitor\connections.json` e un `.rdp` per connessione in `%APPDATA%\DesktopMonitor\rdp\`.
Le password restano gestite da Windows (Gestione credenziali), come con il client standard.
