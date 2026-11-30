# GameTranslator IT 1.1.3

Release correttiva pubblicata dopo `v1.1.2`. L'aggiornamento automatico la rileva e può applicare il differenziale senza reinstallare l'app; la release `v1.1.2` resta disponibile e invariata. Impostazioni, lingue installate e selezioni vengono conservate.

## Novità rispetto a 1.1.2

- **Riepilogo monitor completo**: accanto al selettore compare il numero di monitor rilevati e quale monitor è selezionato, con nome, ruolo (principale/secondario) e risoluzione.
- L'informazione si aggiorna immediatamente quando si cambia monitor sia dalla finestra principale sia dal pannello di controllo; il testo va a capo invece di essere tagliato.
- Restano incluse tutte le funzionalità delle versioni precedenti: voce letta una sola volta con pulsante `Riascolta ultima frase`, correzioni delle ultime tre lingue (`zh-Hans`, `zh-Hant`, `pt-BR`) e supporto completo alle lingue.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.3.exe`: installer EXE, cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.3.zip`: portable con runtime locale; usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.3.zip` e `GameTranslatorIT-1.1.3-(installer|portable)-manifest.json`: aggiornamento solo dei file cambiati, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.3.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.3` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Riepilogo monitor verificato sull'app installata: `1 monitor rilevato · selezionato: Monitor 1 di 1 - \\.\DISPLAY1 - NVIDIA GeForce GTX 1650 (principale, 1920x1080)`.
- App installata aggiornata con il fix e riavviata; servizio di traduzione locale raggiungibile.
- Test su un secondo PC fisico con più monitor, monitor/audio reali e aggiornamento delta applicato sull'app installata non eseguiti: la procedura è documentata nel README.
