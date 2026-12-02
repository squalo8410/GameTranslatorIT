# GameTranslator IT 1.1.9

Release correttiva per la scelta del monitor. Impostazioni, lingue installate, modelli e selezioni vengono conservati. Le release precedenti restano disponibili e invariate.

## Novità rispetto a 1.1.8

- **Scelta del monitor finalmente stabile**: l'elenco dei monitor non viene più svuotato e ricostruito ogni 4 secondi. Prima l'aggiornamento automatico azzerava la selezione della tendina e rendeva di fatto impossibile scegliere un monitor; ora le voci vengono aggiornate in place e la selezione resta visibile.
- **Selezione salvata e applicata subito**: scegliendo un monitor la cattura passa a “Schermo intero / monitor selezionato”, la scelta viene salvata e, se la traduzione è attiva, la pipeline riparte sulla nuova area senza perdere impostazioni o riquadri.
- **Selezione sincronizzata tra finestra principale e pannello di controllo**: entrambi i selettori usano lo stesso stato notificante, quindi mostrano sempre il monitor effettivamente scelto.
- **Interfaccia aggiornata**: quando la cattura passa a schermo intero o a finestra di gioco, il pulsante della modalità si aggiorna subito.
- Restano incluse tutte le correzioni di 1.1.8: overlay sempre visibile con la finestra di gioco, anteprima della selezione, etichette chiare del fallback, modalità modifica azzerata all'avvio, voce più fluida, log persistenti e riparazione automatica/manuale del motore locale.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.9.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.9.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.9.zip` e `GameTranslatorIT-1.1.9-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.9.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.9` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Correzione applicata al refresh periodico dei monitor, alla selezione nella finestra principale e al pannello di controllo.
- Test con più monitor fisici non eseguibile in questa sessione (PC di sviluppo con un solo schermo); la logica è stata verificata sul codice e sulla build.
