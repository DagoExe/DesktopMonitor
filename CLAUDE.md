# Desktop Monitor — note per Claude

App WinForms (.NET 9, C#) per Windows che gestisce le connessioni Desktop remoto: scelta dei monitor,
VPN automatica, cronologia. Tutto il testo dell'interfaccia, i commenti e la documentazione sono **in italiano**.

## Comandi

```powershell
dotnet build -c Release
```
```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

Il publish produce `dist\Desktop Monitor.exe`; nella release GitHub l'asset si chiama `DesktopMonitor.exe`.
Non ci sono test automatici: per provare una modifica senza toccare i dati dell'utente conviene un piccolo
progetto a parte che referenzia `bin\Release\net9.0-windows\Desktop Monitor.dll` e disegna i controlli con
`DrawToBitmap` (le classi principali sono pubbliche).

## Architettura

- `src/RdpFile.cs` — `Launcher.Connect` esegue la connessione a passi (`ConnectStep`: Verifica, Rete, VPN,
  Computer, File .rdp, Desktop remoto) e li segnala a un `ConnectProgress` (`src/ConnectSteps.cs`).
  Avvia `mstsc /v:<computer>` dopo aver copiato per un istante il `.rdp` in `Documenti\Default.rdp`,
  che va **sempre** ripristinato (anche in caso di errore o chiusura dell'app).
- `src/StepsView.cs` — pannello dei passi (finestra principale) e `ConnectWindow` per `--connect`.
- `src/Errors.cs` — `ErrorInfo.Describe` traduce le eccezioni in messaggio + suggerimento; `ErrorDialog.Show`
  le registra in `%APPDATA%\DesktopMonitor\errori.log` e le mostra. Per errori già spiegati lanciare
  `ConnectException(messaggio, suggerimento)`.
- `src/Vpn.cs` — controllo della rotta di rete, avvio delle VPN, automazione di Zyxel SecuExtender.
- `src/MainForm*.cs` — finestra principale; `src/Controls.cs` e `src/Theme.cs` — controlli disegnati a mano
  e palette "quadrante".

## Convenzioni

- Gli aggiornamenti dal thread di lavoro arrivano alla UI con `BeginInvoke` e copie immutabili (`StepInfo`).
- Mai `catch { }` silenzioso su operazioni visibili all'utente: almeno `ErrorLog.Write` e un messaggio nella
  barra di stato.
- Le password stanno solo in Gestione credenziali di Windows, mai su file.
- Non scrivere percorsi locali nell'eseguibile (`PathMap` nel `.csproj`).

## Release

1. Aggiornare `<Version>` in `DesktopMonitor.csproj`.
2. README: "Versione attuale" in *Installazione* e una voce in *Versioni*.
3. Commit, tag `vX.Y.Z`, push di branch e tag.
4. `dotnet publish` come sopra, copiare l'exe in `DesktopMonitor.exe` e creare la release con
   `gh release create vX.Y.Z DesktopMonitor.exe --title "Desktop Monitor X.Y.Z"`, note in italiano nello
   stesso formato delle precedenti (Novità, Requisiti, Aggiornamento, SmartScreen, link al confronto).
5. **Controllare la dimensione dell'exe prima di caricarlo** (circa 630 KB). Se il publish fallisce con
   "file in uso" (l'antivirus analizza il file appena creato) resta in `dist` solo l'apphost da ~230 KB, e i
   publish successivi lo considerano aggiornato: pubblicare in una cartella nuova e vuota e ricontrollare.
