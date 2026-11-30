# GameTranslator IT 1.1.4

Release correttiva pubblicata dopo `v1.1.3`. L'aggiornamento automatico la rileva e può applicare il differenziale senza reinstallare l'app; la release `v1.1.3` resta disponibile e invariata. Impostazioni, lingue installate e selezioni vengono conservate.

## Novità rispetto a 1.1.3

- **Pannello DISPOSITIVI IN USCITA semplificato**: rimossi il selettore del microfono, il volume delle casse e il volume del microfono dalla finestra principale. Restano il dispositivo audio di uscita, la voce TTS, il volume della voce traduttore e i pulsanti di prova/aggiornamento.
- I controlli reali di **Volume casse / uscita audio** e **Volume microfono** restano disponibili nel pannello di controllo, nel controllo rapido e in **Impostazioni → VOCE**, collegati al dispositivo selezionato o al predefinito di Windows.
- Restano incluse tutte le funzionalità delle versioni precedenti: riepilogo monitor con conteggio e monitor selezionato, frase letta una sola volta con pulsante `Riascolta ultima frase`, correzioni delle ultime tre lingue (`zh-Hans`, `zh-Hant`, `pt-BR`) e supporto completo alle lingue.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.4.exe`: installer EXE, cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.4.zip`: portable con runtime locale; usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.4.zip` e `GameTranslatorIT-1.1.4-(installer|portable)-manifest.json`: aggiornamento solo dei file cambiati, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.4.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.4` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Pannello **DISPOSITIVI IN USCITA** verificato sull'app installata: microfono e volumi di sistema non compaiono più nella finestra principale.
- App installata aggiornata con il fix e riavviata; servizio di traduzione locale raggiungibile.
- Test su un secondo PC fisico con più monitor, monitor/audio reali e aggiornamento delta applicato sull'app installata non eseguiti: la procedura è documentata nel README.
