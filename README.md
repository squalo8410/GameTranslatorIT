# GameTranslator IT

Software desktop Windows che rileva i sottotitoli dei videogiochi in 58 lingue, li traduce in qualsiasi altra lingua supportata in tempo reale e mostra il risultato in un overlay trasparente sopra il gioco.

**Stato:** FASE 1â€“10 completate. EXE classico, MSIX firmato, copia portable (anche con tutti i 100 modelli inclusi), aggiornamenti automatici e differenziali via GitHub Releases, installazione bulk delle lingue, eliminazione delle selezioni e supporto completo alle lingue richieste. Versione sorgente e ultima release pubblica: **1.1.19** (`v1.1.19`). In caso di errore i log sono copiabili dalla finestra "Log e errori" e si possono inviare su WhatsApp. L'installer EXE e la portable includono il runtime LibreTranslate con Python, quindi non serve installare Python. Log persistenti e console errori sono disponibili dall'app; in caso di errore i log si possono copiare dalla finestra Log e errori e inviare su WhatsApp. se il motore locale manca dopo un aggiornamento differenziale, l'app puÃ² ripararlo da solo o con il pulsante **Ripara motore locale**. Ogni frase viene letta una sola volta e puÃ² essere riascoltata con l'apposito pulsante; il pannello **SCHERMI** indica quanti monitor sono rilevati e quale monitor Ã¨ selezionato. I volumi reali di casse e microfono sono disponibili nel pannello di controllo, nel controllo rapido e nelle impostazioni, mentre il pannello **DISPOSITIVI IN USCITA** resta essenziale.

---

## 1. Requisiti

- Windows 10 versione 19041 o successiva / Windows 11 (x64).
- Pacchetto lingua OCR `en-US` installato (Impostazioni â†’ Lingue â†’ Aggiungi una lingua).
- Almeno una voce TTS italiana installata per la lettura vocale.
- Per la traduzione locale: nessun Python richiesto. L'installer EXE e la portable includono il runtime LibreTranslate/Argos con Python; al primo utilizzo serve Internet **solo** per scaricare i modelli Argos mancanti. Se il motore locale non parte, apri **Log e errori** e premi **Ripara motore locale**: l'app ripristina il runtime dalla release ufficiale senza toccare i tuoi dati. In alternativa reinstalla con l'installer piÃ¹ recente oppure usa la copia portable e premi **INSTALLA TUTTE LE LINGUE**.
- Per leggere sottotitoli in una lingua diversa da inglese/italiano serve il corrispondente pacchetto OCR di Windows (Impostazioni â†’ Lingue â†’ Aggiungi una lingua). Il pulsante **Installa altre lingue OCR di Windowsâ€¦** apre direttamente quella pagina.

---

## 2. Compilazione e avvio

```powershell
# Build
dotnet build GameTranslatorIT.sln

# Avvio in sviluppo
dotnet run --project src\GameTranslatorIT.App\GameTranslatorIT.App.csproj

# Pubblicazione self-contained
.\installer\publish.ps1

# Pacchetti di rilascio completi (EXE + ZIP + MSIX + .sha256)
.\BuildRelease.ps1

# Cambia versione in un solo punto, poi ricostruisci
.\Set-Version.ps1 -Version 1.0.1
.\BuildRelease.ps1 -Version 1.0.1
```

Eseguibile pubblicato: `dist\GameTranslatorIT\GameTranslatorIT.App.exe`.
I pacchetti pronti per GitHub finiscono in `dist\Releases\v<versione>\`.

L'app avvia automaticamente il servizio di traduzione locale usando host e porta configurati in **Impostazioni â†’ LINGUE E TRADUZIONE** (predefinito `http://127.0.0.1:5000`). Premere **Verifica traduzione locale** per controllarlo; se non Ã¨ raggiungibile, la finestra principale mostra il motivo e ritenta l'avvio quando si cambia URL o porta.

Nel pannello **SCHERMI** il riepilogo indica quanti monitor sono rilevati e quale monitor Ã¨ selezionato, con nome, ruolo (principale/secondario) e risoluzione; scegliendo un monitor si attiva la cattura a schermo intero. Nel pannello **GIOCO** si puÃ² scegliere la finestra reale del gioco, usare **Trova il gioco attivo** o lasciare attivato **Rileva automaticamente il gioco in primo piano**. La finestra viene identificata da handle e PID, non solo dal titolo: se il titolo cambia o due finestre hanno lo stesso nome, l'area di cattura resta corretta. Monitor e finestre vengono aggiornati automaticamente ogni pochi secondi.

Dalla finestra principale, nel pannello **DISPOSITIVI IN USCITA**, si puÃ² scegliere l'uscita audio, la **voce TTS installata in Windows**, il **microfono/ingresso audio** rilevato dal sistema oppure spuntare **Riproduci la voce su tutte le uscite attive**. I cursori reali collegati a Windows **Volume casse / uscita audio** e **Volume microfono** si applicano al dispositivo selezionato (o al predefinito di Windows) e vengono salvati; sono disponibili nel pannello di controllo, nel controllo rapido e in **Impostazioni â†’ VOCE**. Nel pannello **DISPOSITIVI IN USCITA** della finestra principale restano solo uscita audio, voce TTS e volume della voce tradotta; microfono e volumi di sistema sono gestibili dagli altri pannelli. VelocitÃ  e altre opzioni restano in **Impostazioni â†’ VOCE**.

---

## 3. FunzionalitÃ  implementate

| Area | Implementazione reale |
|---|---|
| Acquisizione | GDI `BitBlt` + `GetDIBits` su monitor selezionato o finestra di gioco reale (handle + PID, DPI-aware); hash FNV-1a dei pixel per rilevare le modifiche (solo le modifiche vanno a OCR). Rilevamento automatico della finestra in primo piano. |
| OCR | `Windows.Media.Ocr.OcrEngine` con ritaglio automatico della fascia sottotitoli (o area manuale 0â€“1), ingrandimento e contrasto regolabili. Tutte le 58 lingue sono selezionabili: se il pacchetto Windows manca, l'app usa un riconoscitore installato e avvisa, invece di bloccare la traduzione. |
| Deduplica | Cache degli ultimi 200 testi normalizzati; nessuna ritraduzione di frasi giÃ  viste; coda "latest-wins" che scarta traduzioni obsolete. |
| Traduzione | `CompositeTranslationProvider`: usa sempre `LibreTranslateProvider` locale (`POST /translate`, `q`/`source`/`target`) quando il modello esiste; solo per le 8 lingue senza modello e solo con consenso esplicito usa `OnlineTranslationProvider`. Glossario `chiave=valore` e contesto delle ultime 3 frasi. |
| Overlay | Finestra layered WPF (`WS_EX_LAYERED`, `WS_EX_NOACTIVATE`, `WS_EX_TRANSPARENT`, `WM_NCHITTEST â†’ HTTRANSPARENT`), sempre in primo piano, spostabile/ridimensionabile in modalitÃ  modifica, testo IT o EN+IT. |
| Voce e dispositivi | `SpeechSynthesizer` con qualunque voce Windows installata selezionabile (predefinita: prima italiana); volume/velocitÃ ; uscita instradata tramite `AudioGraph` su un dispositivo scelto o, in parallelo, su tutte le uscite attive. Microfoni/ingressi audio enumerati da Core Audio e WinRT. La lettura non blocca la visualizzazione testuale. Ogni frase viene pronunciata una sola volta: il pulsante **Riascolta ultima frase** riproduce manualmente l'ultima frase letta. |
| Fallback schermo intero | Monitor secondario e/o lettura vocale forzata configurabili; avviso esplicito nell'UI. |
| Impostazioni | Salvataggio atomico in `%APPDATA%\GameTranslatorIT\settings.json` (o in `settings.json` accanto all'exe portable quando presente); file in sola lettura e permessi gestiti con errore esplicito, mai sovrascritti in caso di lettura fallita. |
| Selezioni | `ELIMINA SELEZIONE` rimuove davvero il riquadro scelto, aggiorna `RegionCount` prima del salvataggio, azzera voce/overlay/coda e riavvia la pipeline. `Disattiva` mantiene la selezione salvata. Le due operazioni sono distinte. |
| Lingue | `INSTALLA TUTTE LE LINGUE` installa solo le 50 coppie Argos locali mancanti usando l'indice giÃ  impiegato dall'installer; mostra avanzamento, conteggio installate/mancanti e lingua corrente. `Riprova fallimenti` ripete solo quelle non riuscite. I tag `zh-Hans`/`zh-Hant` e `pt-BR` vengono mappati ai pacchetti reali (`zh`, `pt`) e riconosciuti come installati. |

---

## 4. Limitazioni tecniche reali

1. **Schermo intero esclusivo**: una finestra normale, anche topmost, non puÃ² essere composta sopra il gioco in true exclusive fullscreen. L'overlay non Ã¨ affidabile in quella modalitÃ . Usare "finestra senza bordi" (borderless) oppure il fallback su monitor secondario / sola voce. Non Ã¨ stato scelto l'injection nel processo di gioco perchÃ© Ã¨ fragile e spesso bloccato dagli anti-cheat.
2. **Cattura GDI**: legge il frame composto sul desktop. Funziona in finestra e borderless; in exclusive fullscreen puÃ² restituire contenuto vuoto. WGC resta un'evoluzione possibile ma richiede interoperabilitÃ  Direct3D11 non verificata con librerie di terze parti: non Ã¨ stata introdotta per rispettare il vincolo "non inventare librerie".
3. **Pacchetto MSIX**: dichiara solo `runFullTrust`, necessario per un'applicazione desktop full-trust. Le capability di Windows Graphics Capture non sono dichiarate perchÃ© la cattura usa GDI.
4. **OCR**: Windows OCR puÃ² sbagliare con font decorativi o sfondi estremi. Sono disponibili area manuale, ingrandimento e contrasto.
5. **Traduzione locale**: qualitÃ  inferiore a servizi online e latenza circa 0,5â€“2 s per frase; la coda latest-wins evita accumuli.
6. **Voci TTS**: dipendono dalle voci installate in Windows; l'app segnala se non Ã¨ presente alcuna voce italiana.
7. **Anti-cheat**: alcuni titoli bloccano qualsiasi forma di cattura: nessuna soluzione garantita.
8. **Cinese tradizionale**: Argos/LibreTranslate fornisce un solo modello `zh` per cinese semplificato e tradizionale. Le due voci del catalogo sono installate e traducibili, ma l'output del motore locale Ã¨ in caratteri semplificati; per traduzione in caratteri tradizionali serve il fallback online esplicito.

---

## 5. Installatori (FASE 9)

Tutti gli output sono in `dist\installer\`.

### EXE classico â€” scegli tu la cartella

`GameTranslatorIT-Setup-1.1.19.exe` (interfaccia solo in italiano). L'installer include il runtime LibreTranslate con Python: non serve installare Python nÃ© altri prerequisiti di sviluppo.
Durante l'installazione compare la pagina **Cartella di destinazione**: puoi scegliere qualsiasi cartella. Il predefinito Ã¨ `%LOCALAPPDATA%\Programs\GameTranslatorIT`, scrivibile senza diritti di amministratore.
Al termine avvia l'app e premi **INSTALLA TUTTE LE LINGUE** per scaricare i modelli Argos mancanti.

Ricostruzione:

```powershell
.\installer\publish.ps1
# ISCC.exe viene cercato nel PATH, nelle cartelle standard e in
# %LOCALAPPDATA%\Programs\Inno Setup 6: nessun percorso legato all'utente.
& .\BuildRelease.ps1 -SkipMsix -SkipModelAssets
```

### MSIX â€” firmato, ma senza scelta della cartella

`GameTranslatorIT.msix` (circa 77 MB) Ã¨ firmato con un certificato di sviluppo self-signed generato in `GameTranslatorIT-dev.cer` e giÃ  importato tra i certificati attendibili dell'utente corrente.

- `installer\MSIX\InstallaMsix.cmd` installa il pacchetto (richiede elevazione).
- **Windows non permette di scegliere una cartella arbitraria per un MSIX**: il pacchetto va nel negozio dei pacchetti di Windows. Per scegliere la cartella usa l'EXE classico o la copia portable.

Ricostruzione (makeappx/signtool arrivano dal pacchetto NuGet, senza installare il Windows SDK):

```powershell
dotnet restore installer\MSIX\MsixTools.csproj
.\installer\MSIX\build-msix.ps1
```

### Copia portable â€” scegli tu la cartella

- `GameTranslatorIT-Portable-1.1.19.zip`: cartella `GameTranslatorIT` con app, runtime LibreTranslate autonomo (Python incluso) e launcher. Nessuna installazione, nessun registro modificato. Se accanto alla cartella estrai anche gli archivi `GameTranslatorIT-Models-1.0.9.part*.zip`, l'app li verifica (SHA256) e li estrae automaticamente in `Models\argos-translate\packages` al primo avvio; altrimenti usa i modelli installati nel profilo utente.
- `GameTranslatorIT-Portable-Essenziali-1.1.19.zip`: **non pubblicata nella release CI 1.1.15**, perchÃ© la build salta i modelli da ~10 GB. Resta disponibile `GameTranslatorIT-Portable-Essenziali-1.1.19.zip`; per generarla in locale esegui `BuildRelease.ps1 -Version 1.1.19` senza `-SkipModelAssets`.
- `GameTranslatorIT-Portable-Completo-1.1.19.zip`: portable con **tutti i 100 modelli** (~10 GB). Viene generata solo in locale e non Ã¨ pubblicata su GitHub perchÃ© supera il limite di 2 GB per asset.

`installer\Portable\CopiaPortable.cmd` fa la stessa cosa con una finestra di selezione cartella.

---

## 6. Aggiornamenti automatici e pubblicazione

### Come funzionano gli aggiornamenti

La versione Ã¨ definita una sola volta in `Directory.Build.props`. `Set-Version.ps1` allinea automaticamente assembly, installer Inno, manifest MSIX e README.

All'avvio (dopo 8 secondi) e a intervalli configurabili l'app chiama:

```
GET https://api.github.com/repos/squalo8410/GameTranslatorIT/releases/latest
```

- Per un **repository privato** puoi inserire un token personale in **Impostazioni â†’ AGGIORNAMENTI â†’ Token GitHub** (salvato solo nel profilo Windows dell'utente, mai negli asset distribuiti). In alternativa imposta la variabile `GITHUB_TOKEN` prima di avviare l'app:

  ```powershell
  setx GITHUB_TOKEN "<TOKEN_PERSONALE_SOLO_LETTURA_CONTENTS>"
  ```

  Il token deve avere accesso al repository e il permesso **Contents: read**. La variabile `GITHUB_TOKEN`, se presente, ha la prioritÃ  sul campo delle impostazioni. Non va mai scritto nel codice, nei file distribuiti o nel repository. Dopo `setx` chiudi e riapri l'app (e, se necessario, Explorer). Senza token l'app continua a tradurre: mostra solo un avviso nel log.

- Vengono ignorate le release `draft` e `prerelease`; Ã¨ richiesto un tag `vX.Y.Z`. Una bozza privata non viene scaricata automaticamente nemmeno con token: GitHub esclude le bozze da `/releases/latest`. Per l'aggiornamento autonomo serve una release **pubblicata**.
- L'asset viene scelto in questo ordine: **installer EXE â†’ ZIP portable â†’ MSIX**.
- Per ogni asset la release deve contenere il file `.sha256` corrispondente. L'app scarica in una cartella temporanea, verifica dimensione e SHA256, e **non avvia nulla se il checksum non torna**. Se Ã¨ impostata `GITUPDATER_CERT_THUMBPRINT`, verifica anche la firma Authenticode dell'EXE.
- Per l'EXE viene avviato l'installer con `/VERYSILENT /NORESTART /CLOSEAPPLICATIONS /DIR="<cartella corrente>"`: la cartella scelta dall'utente non cambia. Per lo ZIP la cartella viene sostituita con backup e rollback in caso di errore. Per l'MSIX viene usato `Add-AppxPackage -ForceUpdateFromAnyVersion` (serve pacchetto firmato ed elevazione).
- Prima dell'installazione l'app chiude pipeline, overlay, hotkey e TTS; uno script esterno attende la chiusura dei processi GameTranslatorIT.App, applica l'aggiornamento e riavvia l'app.
- `settings.json` e i modelli LibreTranslate sono in `%APPDATA%` / `%LOCALAPPDATA%`: non vengono toccati nÃ© dalla disinstallazione nÃ© dall'aggiornamento.
- La finestra **Aggiornamento disponibile** mostra note, avanzamento e pulsanti **Ignora questa versione**, **Apri pagina release**, **Chiudi**, **Scarica e installa**.
- In **Impostazioni â†’ AGGIORNAMENTI** si puÃ² disattivare il controllo all'avvio e scegliere l'intervallo (1â€“168 ore; predefinito 6).

### Aggiornamento differenziale (manifest)

Oltre al pacchetto completo, la release puÃ² pubblicare `GameTranslatorIT-<versione>-installer-manifest.json` e `GameTranslatorIT-<versione>-portable-manifest.json`, con il relativo `.sha256`. Il manifest dichiara `schemaVersion`, `version`, `tag`, `channel`, `delta` (asset, URL, SHA256, dimensione), `full` (pacchetto di fallback) e `files[]` (`path`, `sha256`, `size`, `action`, `kind`).

Flusso reale:

1. L'app scarica il manifest del proprio canale e ne verifica l'hash con il `.sha256` vicino; controlla che versione e canale coincidano.
2. Confronta gli hash dei file locali: quelli giÃ  uguali non vengono toccati nÃ© riscaricati.
3. Scarica **solo** `GameTranslatorIT-Delta-<versione>.zip`, ne verifica SHA256/dimensione e verifica nuovamente l'hash di ogni file estratto.
4. Scrive un piano in `%TEMP%\GameTranslatorIT\Updates\<versione>`, avvia uno script PowerShell esterno che attende la chiusura dell'app, crea un backup dei file sostituiti, applica il piano nella **stessa cartella** e riavvia l'app.
5. Al riavvio l'app scrive il file di commit: se non succede entro 90 secondi, lo script ripristina i file dal backup in ordine inverso. L'MSIX resta un aggiornamento completo, perchÃ© Windows non consente la sostituzione dei file dei pacchetti installati.

Dal manifest sono esclusi `settings.json`, `Models/**`, `Runtime/**`, `tools/**`, `__pycache__/**`, `*.pyc`, `unins000.*`, log, glossary e file `.sha256`: impostazioni, selezioni, lingue installate e dati creati dall'utente non vengono mai toccati.

**Cosa devi configurare:** null per usare GitHub Releases del repository `squalo8410/GameTranslatorIT`. Se vuoi una fonte diversa, imposta in **Impostazioni â†’ AGGIORNAMENTI â†’ URL manifest aggiornamenti** un URL HTTPS (oppure la variabile `GITUPDATER_MANIFEST_URL`, che ha prioritÃ ); il manifest puÃ² indicare URL assoluti per l'archivio delta. Per un'API di release alternativa esiste `GITUPDATER_API_URL` (HTTPS, oppure HTTP su localhost per i test). Il token Bearer resta confinato agli host GitHub. Nessun server, URL o credenziale Ã¨ inventato dal codice.

### Preparare una release

```powershell
.\Set-Version.ps1 -Version 1.0.1
git add -A
git commit -m "Release 1.0.1"
git tag v1.0.1
git push origin main --tags

# Build locale completa: scrive su una cartella a scelta e mette la portable completa in Downloads.
# -DeltaBasePath Ã¨ la cartella della versione PRECEDENTE: senza di essa l'archivio
# contiene tutti i file dell'app (fallback valido, ma non differenziale).
.\BuildRelease.ps1 -Version 1.0.7 -ReleaseOutputPath "$env:USERPROFILE\GameTranslatorIT-Releases" `
    -FullPortableOutputPath "$env:USERPROFILE\Downloads" `
    -DeltaBasePath "$env:USERPROFILE\GameTranslatorIT-Releases\v1.0.6\portable-stage\GameTranslatorIT" `
    -PfxPath '...' -PfxPassword '...'
```

Il workflow `.github/workflows/release.yml` pubblica la release quando viene pushato un tag `v*`. Scarica la portable della release precedente, la usa come baseline e pubblica EXE, portable standard, MSIX (se disponibile), archivio delta, manifest `.json` e relativi `.sha256` con la `GITHUB_TOKEN` integrata di Actions. I modelli da 10 GB non vengono costruiti in CI (`-SkipModelAssets`): dopo il workflow carica dalla build locale, con `gh release upload <tag> ... --clobber`, `GameTranslatorIT-Portable-Essenziali-*`, `GameTranslatorIT-Models-*.part*.zip` e tutti i loro `.sha256`.

Per includere l'MSIX firmato configura due secret del repository:

- `MSIX_PFX_BASE64`: contenuto del PFX in Base64 (fra i secret di Actions).
- `MSIX_PFX_PASSWORD`: password del PFX.

Il PFX **non viene mai pubblicato** tra gli asset. Se i secret mancano, il workflow rilascia comunque EXE e ZIP. L'MSIX deve avere la stessa identitÃ /publisher del precedente e una versione superiore; l'installazione richiede elevazione.

Carica nella release anche un `GameTranslatorIT-dev.cer` solo per il sideloading locale: per la produzione usa un certificato Authenticode affidabile e, se vuoi la verifica in app, imposta `GITUPDATER_CERT_THUMBPRINT` sul PC con l'impronta del certificato.

---

## 7. Documentazione ufficiale verificata

- WinRT in app desktop .NET: https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/winrt-com-interop-csharp
- Windows.Graphics.Capture: https://learn.microsoft.com/en-us/uwp/api/windows.graphics.capture.graphicscaptureitem?view=winrt-26100
- Windows.Media.Ocr: https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr.ocrengine?view=winrt-26100
- SoftwareBitmap.CreateCopyFromBuffer: https://learn.microsoft.com/en-us/uwp/api/windows.graphics.imaging.softwarebitmap.createcopyfrombuffer?view=winrt-26100
- SpeechSynthesizer: https://learn.microsoft.com/en-us/uwp/api/windows.media.speechsynthesis.speechsynthesizer?view=winrt-26100
- AudioGraph / PrimaryRenderDevice: https://learn.microsoft.com/en-us/uwp/api/windows.media.audio.audiographsettings.primaryrenderdevice?view=winrt-26100
- Overlay Win32: https://learn.microsoft.com/en-us/windows/win32/winmsg/extended-window-styles
- LibreTranslate API: https://docs.libretranslate.com/
- MSIX: https://learn.microsoft.com/en-us/windows/msix/overview

---

## 8. Struttura

```
src/GameTranslatorIT.App       UI WPF, MVVM, pipeline, overlay host, TTS
src/GameTranslatorIT.Core      modelli, impostazioni JSON, interfacce
src/GameTranslatorIT.Capture   enumerazione monitor/finestre, cattura GDI
src/GameTranslatorIT.Ocr       preprocessing + Windows.Media.Ocr
src/GameTranslatorIT.Translation  provider LibreTranslate locale
src/GameTranslatorIT.Overlay   finestra layered click-through
src/GameTranslatorIT.Tts       voci italiane + AudioGraph
installer/                     publish, Inno Setup, MSIX, portable, setup LibreTranslate
```

---

## 9. SUPPORTO COMPLETO A TUTTE LE LINGUE

Sono selezionabili **58 lingue**: le 55 richieste piÃ¹ azero, esperanto e kirghiso giÃ  presenti nel motore locale.

### Motore locale (50 lingue, nessun dato inviato online)

`albanese, arabo, azero, basco, bengalese, bulgaro, catalano, cinese semplificato, cinese tradizionale, ceco, danese, olandese, esperanto, estone, finlandese, francese, galiziano, tedesco, greco, ebraico, hindi, ungherese, indonesiano, irlandese, inglese, italiano, giapponese, coreano, kirghiso, lettone, lituano, malese, norvegese, persiano, polacco, portoghese, portoghese brasiliano, rumeno, russo, slovacco, sloveno, spagnolo, swahili, svedese, filippino, thai, turco, ucraino, urdu, vietnamita`.

I modelli Argos vengono scaricati dall'app con **INSTALLA TUTTE LE LINGUE**. Dalla versione 1.1.1 la cartella attiva Ã¨ `%LOCALAPPDATA%\GameTranslatorIT\Models\argos-translate\packages`, oppure il percorso impostato in **Impostazioni â†’ LINGUE E TRADUZIONE â†’ Cartella modelli Argos**: in questo modo un junction rotto nel profilo non blocca piÃ¹ l'installazione delle lingue. Le portable includono i modelli (Completo/Essenziali) oppure li ricompono dagli archivi della release; in assenza di archivi l'app usa comunque la cartella configurata. I 100 modelli occupano circa 9,8 GB, per questo su GitHub vengono pubblicati come piÃ¹ archivi separati. Lo script `installer\LibreTranslate\SetupLibreTranslate.ps1` resta solo come riparazione manuale per chi ha un Python di sistema: non Ã¨ piÃ¹ necessario per l'installazione normale.

### Riparazione del motore locale

Se compare `HttpRequestException ... (127.0.0.1:5000)` e **INSTALLA TUTTE LE LINGUE** non parte, il servizio LibreTranslate locale non Ã¨ in esecuzione o il runtime manca:

1. Dalla 1.1.9 premi **Ripara motore locale** nella finestra principale o nelle impostazioni: quando controlla le lingue l'app lo fa anche in automatico. Viene scaricata solo la portable ufficiale della release corrente, verificata con SHA256, e viene copiato esclusivamente `Runtime\LibreTranslate`, con backup e rollback. Impostazioni, selezioni e modelli in `%LOCALAPPDATA%\GameTranslatorIT` restano invariati.
2. Se la riparazione non Ã¨ possibile (per esempio GitHub non Ã¨ raggiungibile), chiudi l'app e reinstalla con `GameTranslatorIT-Setup-<versione>.exe` piÃ¹ recente: l'installer include `Runtime\LibreTranslate` con Python e non richiede Python di sistema.
3. In alternativa usa `GameTranslatorIT-Portable-<versione>.zip` estratto in una cartella qualsiasi e avvia `Avvia GameTranslator IT.cmd`.
4. Apri l'app e controlla **Log e errori** (file anche in `%LOCALAPPDATA%\GameTranslatorIT\Logs`): deve comparire `Cartella modelli Argos attiva: ...` e il servizio deve rispondere su `http://127.0.0.1:5000/languages`.
5. Premi **INSTALLA TUTTE LE LINGUE**: vengono scaricate solo le coppie Argos mancanti; se qualcuna fallisce usa **Riprova fallimenti**. I dettagli dei fallimenti sono nel log.
6. Se la porta 5000 Ã¨ occupata da un altro programma, chiudilo oppure cambia URL/porta in **Impostazioni â†’ LINGUE E TRADUZIONE**.

L'app elimina automaticamente i processi LibreTranslate obsoleti rimasti appesi, ma non tocca altri programmi che non siano Python/LibreTranslate della propria cartella o in ascolto sulla porta configurata.

### Log e console errori

Dal pulsante **Log e errori** (finestra principale, pannello di controllo o impostazioni) si apre la console con gli ultimi eventi e gli errori. I file restano su disco in `%LOCALAPPDATA%\GameTranslatorIT\Logs\GameTranslatorIT.log` e `GameTranslatorIT-errors.log`, anche dopo la chiusura dell'app: usa **Copia** per incollarli in una segnalazione. Dalle impostazioni puoi anche avviare il motore locale in una finestra console per vedere gli errori diretti di LibreTranslate/Argos.

### Fallback online esplicito (8 lingue)

Islandese, croato, serbo, macedone, tamil, telugu, gallese e latino **non hanno alcun modello nell'indice Argos ufficiale**: l'app non li dichiara mai "locali". Per tradurli occorre spuntare in **Impostazioni â†’ LINGUE E TRADUZIONE â†’ Fallback online**. In quel caso, e solo per una coppia non coperta dal modello locale, il testo viene inviato a un servizio online. Senza il consenso l'app mostra un errore chiaro invece di tradurre male o fingere supporto.

### Rilevamento automatico e cambio lingua

- La voce **Rilevamento automatico della lingua** Ã¨ la prima del menu sorgente: il motore locale usa `source=auto` (API `/detect` verificata) e rileva la lingua dalla frase letta.
- Windows deve comunque sapere **quale alfabeto leggere dallo schermo**: per questo esiste il menu separato **Lingua OCR (lettura)**. Se la sorgente Ã¨ esplicita, la lettura segue automaticamente quella lingua.
- Lingue sorgente, destinazione e OCR possono essere cambiate mentre la traduzione Ã¨ in funzione: la pipeline sostituisce il riconoscitore e il provider senza riavviare l'app e senza interrompere la cattura.

### Caratteri speciali e scrittura da destra a sinistra

Le richieste usano UTF-8 (form-urlencoded o query codificata). L'overlay adotta un elenco di font con fallback (`Segoe UI, Microsoft YaHei, Arial Unicode MS, Tahoma, SimSun, Yu Gothic, Malgun Gothic, Noto Sans`) e imposta `FlowDirection=RightToLeft` sull'intero blocco del riquadro quando il testo contiene caratteri arabi, ebraici, persiani o urdu, mantenendo la direzione corretta anche per il testo originale: niente quadratini e ordine di lettura corretto.

### Verifiche eseguite prima della release

- Menu sorgente: 58 lingue + auto; menu destinazione: 58 lingue.
- Le 50 lingue locali dichiarate sono tutte presenti in `/languages` del servizio reale.
- Le 8 lingue online sono state tradotte una per una con esito non vuoto.
- `source=auto` traduce correttamente (inglese, giapponese, arabo, russo).
- Con fallback disattivato le 8 lingue vengono rifiutate con un messaggio in italiano.
- Cambio lingua e provider applicati a caldo, senza riavvio dell'applicazione.

---

---

## 11. Verifiche eseguite e procedura per PC pulito

### Verifiche eseguite in questa sessione

- `dotnet build GameTranslatorIT.sln -c Release`: **0 avvisi, 0 errori**.
- DLL e PDB distribuiti: **nessun percorso assoluto del PC di sviluppo** (`PathMap` in `Directory.Build.props`, verificato con ricerca nei binari).
- `BuildRelease.ps1`: sintassi PowerShell valida; generazione manifest/delta testata con cartella corrente e baseline simulata. Verificato che il ZIP contenga **solo i file cambiati**, che i file rimossi abbiano `action=delete`, che `settings.json` e `Models/**` siano esclusi e che SHA256/dimensione del manifest coincidano con l'archivio.
- Updater esterno differenziale: script generato valido; test di **sostituzione + commit** (file aggiornato, `settings.json` invariato, journal `committed`) e test di **fallimento + rollback** (primo file ripristinato, journal `failed`) superati.
- Persistenza: test isolato su `JsonSettingsService` con `settings.json` portable, file in sola lettura, ID duplicati corretti, **eliminazione reale persistita dopo riavvio** e file corrotto segnalato senza sovrascrittura.
- Log/diagnostica: la finestra log e console errori permette di selezionare e copiare il testo (o usare "Copia tutto") per inviarlo.
- Correzione testo banner amministratore (1.1.12): test UI Automation su login, verifica del nuovo testo senza ripetizioni, logout e ritorno alla modalitÃ  normale.
- Correzione aggiornamento automatico (1.1.13): test mirato con servizio locale `--server` attivo nella cartella di destinazione; l'updater arresta il servizio e sostituisce correttamente tutti i file bloccati, confermando `version.json` e il journal `committed`.
- Verifiche giÃ  eseguite nelle fasi precedenti: rilevamento 58 lingue, 50 modelli locali presenti in `/languages`, 8 lingue online tradotte una per una, cambio lingua a caldo, end-to-end `1.0.8 â†’ 1.0.9` con profilo pulito.

### Verifiche NON eseguite

- **Installazione su un secondo PC fisico pulito**: non disponibile in questa sessione.
- Monitor/finestre reali, audio/TTS, creazione/edizione selezioni, installazione di una singola lingua e di tutte le lingue mancanti, riscaricamento zero, aggiornamento di un singolo file nella cartella reale, conservazione dei dati e rollback **sull'app installata**: non eseguiti su PC diverso da quello di sviluppo. I test qui sopra sono simulazioni isolate e non sostituiscono la verifica hardware.

### Procedura da eseguire su PC pulito

1. Copiare `GameTranslatorIT-Setup-<versione>.exe` e il relativo `.sha256` su un PC senza Python e senza profilo `GameTranslatorIT`. Verificare con `Get-FileHash -Algorithm SHA256` che l'hash coincida.
2. Eseguire l'EXE, scegliere una cartella qualsiasi e confermare il collegamento desktop se previsto. Controllare che la cartella predefinita sia `%LOCALAPPDATA%\Programs\GameTranslatorIT`, che non servano diritti di amministratore e che nel log non compaia alcun percorso `C:\Users\corci`. Verificare che esista `<cartella>\Runtime\LibreTranslate\Scripts\python.exe` e che l'app avvii il servizio locale senza Python installato nel sistema.
3. Avviare l'app: verificare enumerazione monitor e finestre, **Trova il gioco attivo**, overlay su gioco in finestra/borderless e fallback su monitor secondario o sola voce in schermo intero esclusivo.
4. Nei dispositivi scegliere uscita audio, microfono e voce TTS italiana reali; provare F1â€“F12 (muto), Ctrl+F1â€“F12 (selezione) e Ctrl+Alt+F1â€“F12 (disattiva).
5. Creare quattro selezioni, eliminarne una con **ELIMINA SELEZIONE**, confermare e riavviare l'app: la selezione eliminata non deve ricomparire, le altre devono restare identiche. Verificare che **Disattiva** invece la mantenga salvata.
6. Avviare il servizio locale e premere **INSTALLA TUTTE LE LINGUE**: verificare progresso, conteggio installate/mancanti e lingua corrente; ripetere per controllare il messaggio `" tutte le lingue sono giÃ  installate "`. Disconnettere la rete durante un pacchetto e usare **Riprova fallimenti**: non devono essere reinstallate quelle riuscite.
7. Per l'aggiornamento differenziale reale, pubblicare un manifest con un solo file modificato e verificare nel log `"1 file da sostituire, N invariati"`, il controllo SHA256, la stessa cartella di installazione e la conservazione di impostazioni/selezioni/modelli. Rimuovendo il file `commit-<versione>.json` prima del riavvio si deve verificare il rollback dal backup in `%TEMP%`.
8. Estrarre la portable ZIP in una cartella a piacere su PC senza Python: il launcher `Avvia GameTranslator IT.cmd` deve avviare l'app con il runtime incluso, senza richiedere il percorso della macchina di build.











