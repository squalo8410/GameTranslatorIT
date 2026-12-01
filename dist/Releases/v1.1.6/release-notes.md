# GameTranslator IT 1.1.6

Release correttiva per la diagnostica e la riparazione automatica del motore di traduzione locale. Impostazioni, lingue installate, modelli e selezioni vengono conservati. La release `v1.1.5` resta disponibile e invariata.

## Novità rispetto a 1.1.5

- **Log e console errori sempre disponibili**: nuovi pulsanti **Log e errori** nella finestra principale e nel pannello di controllo, più la card **LOG E CONSOLE ERRORI** nelle impostazioni. I file persistenti sono `%LOCALAPPDATA%\GameTranslatorIT\Logs\GameTranslatorIT.log` e `GameTranslatorIT-errors.log`: il supporto può leggerli anche ad app chiusa, con pulsanti **Aggiorna**, **Apri file** e **Copia**.
- **Riparazione automatica del motore locale**: se `Runtime\LibreTranslate` manca o è incompleto dopo un aggiornamento differenziale, quando l'app controlla le lingue o avvia un'installazione scarica la portable ufficiale della release corrente, verifica lo SHA256 e copia **solo** `Runtime\LibreTranslate`. Nessun file dell'utente viene sovrascritto; la copia incompleta viene spostata in un backup con rollback in caso di errore.
- **Pulsante `Ripara motore locale`**: disponibile nella finestra principale e nelle impostazioni per forzare la riparazione manuale senza reinstallare tutta l'app.
- **Console del motore locale**: dalle impostazioni si può avviare LibreTranslate in una finestra console per vedere direttamente gli errori di Python/Argos, oltre a quelli dell'app.
- **Niente più Python casuale dal `PATH`**: se il runtime dell'app non c'è, l'app non prova più con un `python.exe` di sistema qualsiasi, che faceva fallire tutte le 50 lingue. Un Python esplicito configurato in **Impostazioni → LINGUE E TRADUZIONE** continua a essere usato.
- **Fallimenti delle lingue più chiari**: il log riporta il conteggio e fino a 10 dettagli dei singoli fallimenti, oltre al riepilogo già presente.
- Restano incluse tutte le funzionalità delle versioni precedenti: installer EXE e portable con runtime LibreTranslate/Python incluso, pannello **DISPOSITIVI IN USCITA** essenziale, volumi reali casse/microfono negli altri pannelli, riepilogo monitor, frase letta una sola volta con `Riascolta ultima frase`, correzioni `zh-Hans`, `zh-Hant`, `pt-BR` e supporto completo alle lingue.

## Caso corretto

Una 1.1.5 ottenuta con il solo delta da 1.1.4 poteva mostrare la versione nuova senza avere `Runtime\LibreTranslate`: il vecchio updater applicava il differenziale che contiene solo i file dell'app. Con la 1.1.6 quel caso viene rilevato e riparato automaticamente; in alternativa basta il pulsante **Ripara motore locale** o rieseguire `GameTranslatorIT-Setup-1.1.6.exe` sulla stessa cartella.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.6.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.6.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.6.zip` e `GameTranslatorIT-1.1.6-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback. Il runtime non è nel delta: se manca, l'app usa il pacchetto completo oppure la riparazione dedicata.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.6.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.6` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Installer 1.1.5 verificato dall'asset pubblicato: contiene `Runtime\LibreTranslate\Scripts\python.exe`, `Scripts\libretranslate.exe`, `avvia-libretranslate.py` e `Python\python.exe`. La CI 1.1.6 riutilizza lo stesso runtime dalla portable precedente.
- Riparazione del runtime basata solo su asset GitHub ufficiali, con verifica SHA256, backup e rollback.
- Test su un secondo PC fisico pulito senza Python e con il caso reale del delta 1.1.4 → 1.1.5 non eseguito: la procedura è documentata nel README.
