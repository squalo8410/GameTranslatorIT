# GameTranslator IT 1.1.7

Release correttiva per la lettura vocale e il feedback visivo delle selezioni. Impostazioni, lingue installate, modelli e selezioni vengono conservati. La release `v1.1.6` resta disponibile e invariata.

## Novità rispetto a 1.1.6

- **Voce più fluida e scandita**: la sintesi vocale usa SSML con `prosody rate` più controllato, normalizza il testo per ridurre spezzature e riutilizza l'audio/gli output audio tra una frase e l'altra per ridurre inceppamenti e ritardi.
- **Riquadro visibile subito dopo la selezione**: quando selezioni o modifichi un'area di cattura e la traduzione è attiva, l'overlay mostra subito un riquadro di anteprima in italiano con il nome della selezione e il messaggio "in attesa di testo…", senza aspettare il primo riconoscimento OCR.
- Restano incluse tutte le funzionalità delle versioni precedenti: log persistenti e console errori, riparazione automatica/manuale del motore locale, runtime LibreTranslate/Python incluso in EXE e portable, pannello **DISPOSITIVI IN USCITA** essenziale, volumi reali casse/microfono negli altri pannelli, riepilogo monitor, frase letta una sola volta con `Riascolta ultima frase`, correzioni `zh-Hans`, `zh-Hant`, `pt-BR` e supporto completo alle lingue.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.7.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.7.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.7.zip` e `GameTranslatorIT-1.1.7-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.7.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.7` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Modifiche limitate a TTS e feedback overlay dopo la selezione della regione.
- Test su PC fisico reale con voci Windows italiane naturali/OneCore e con OCR di gioco in movimento non eseguito: la qualità percepita dipende anche dalla voce TTS installata e dalla leggibilità del testo catturato.
