# GameTranslator IT 1.1.5

Release correttiva per il motore di traduzione locale. L'aggiornamento automatico la rileva; impostazioni, lingue installate e selezioni vengono conservate. La release `v1.1.4` resta disponibile e invariata.

## Novità rispetto a 1.1.4

- **Installer EXE autonomo**: `GameTranslatorIT-Setup-1.1.5.exe` include il runtime LibreTranslate/Argos con Python. Su un PC nuovo non serve installare Python, creare ambienti virtuali o avere strumenti di sviluppo. Il motore locale parte da `<cartella installazione>\Runtime\LibreTranslate`.
- **Riparazione del caso `127.0.0.1:5000`**: l'errore `HttpRequestException ... Rifiuto persistente del computer di destinazione` e l'installazione delle 58 lingue non funzionante erano causati dal runtime locale assente o non avviabile (tipicamente EXE installato su PC senza Python). Reinstallando con questo Setup il runtime viene installato automaticamente.
- **Aggiornamento auto-riparante**: se il runtime locale manca, l'app non usa il solo differenziale ma scarica il pacchetto completo, che include il motore locale.
- **Messaggi più chiari**: se il motore locale non è presente, il log indica di reinstallare con l'installer più recente o usare la portable, invece di lasciare solo l'errore di connessione.
- Restano incluse tutte le funzionalità delle versioni precedenti: pannello **DISPOSITIVI IN USCITA** essenziale, volumi reali casse/microfono negli altri pannelli, riepilogo monitor, frase letta una sola volta con `Riascolta ultima frase`, correzioni `zh-Hans`, `zh-Hant`, `pt-BR` e supporto completo alle lingue.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.5.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.5.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.5.zip` e `GameTranslatorIT-1.1.5-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback. Il runtime non è nel delta: se manca, l'app usa il pacchetto completo.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.5.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.5` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Installer compilato includendo `Runtime\LibreTranslate\Scripts\python.exe` e `Runtime\LibreTranslate\Python\python.exe`.
- Avvio dell'app da una cartella con runtime incluso: il processo `libretranslate.exe` parte dal runtime dell'app e `http://127.0.0.1:5000/languages` risponde, senza usare il runtime del profilo.
- Aggiornamento differenziale preparato rispetto alla versione installata precedente.
- Test su un secondo PC fisico pulito senza Python, con più monitor e audio reali, non eseguito: la procedura è documentata nel README.
