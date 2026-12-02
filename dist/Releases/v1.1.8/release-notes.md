# GameTranslator IT 1.1.8

Release correttiva per l'overlay delle traduzioni. Impostazioni, lingue installate, modelli e selezioni vengono conservati. Le release `v1.1.6` e `v1.1.7` restano disponibili e invariate.

## Novità rispetto a 1.1.7

- **Overlay sempre visibile con la finestra di gioco**: il fallback pensato per lo schermo intero esclusivo non viene più applicato quando la cattura è impostata su “Finestra di gioco”. Anche con il fallback su “Solo voce”, il riquadro con le traduzioni resta visibile.
- **Anteprima della selezione sempre mostrata**: dopo aver creato o modificato un riquadro, l'overlay compare subito anche se la traduzione non è ancora avviata, con il messaggio “premi AVVIA TRADUZIONE per iniziare”. Se la traduzione è attiva resta il messaggio “in attesa di testo…” fino al primo OCR.
- **Impostazioni del fallback più chiare**: le opzioni ora sono “Solo avviso (overlay visibile)”, “Monitor secondario”, “Monitor secondario + voce” e “Solo voce (overlay nascosto)”, con la spiegazione che “Solo voce” nasconde il riquadro.
- **Modalità modifica azzerata all'avvio**: quando parte o si interrompe la traduzione, l'overlay torna bloccato e trasparente ai click, evitando che intercetti i comandi del gioco.
- Restano incluse tutte le funzionalità delle versioni precedenti: voce più fluida con SSML e normalizzazione, riproduzione una sola volta per frase con `Riascolta ultima frase`, log persistenti e console errori, riparazione automatica/manuale del motore locale, runtime LibreTranslate/Python incluso in EXE e portable, pannello **DISPOSITIVI IN USCITA** essenziale, volumi reali casse/microfono negli altri pannelli e supporto completo alle lingue.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.8.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.8.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.8.zip` e `GameTranslatorIT-1.1.8-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.8.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.8` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Correzione verificata sul codice che gestisce avvio/interruzione della pipeline e anteprima della selezione.
- Test su PC fisico reale con overlay sopra un gioco in finestra/borderless non eseguito in questa sessione.
