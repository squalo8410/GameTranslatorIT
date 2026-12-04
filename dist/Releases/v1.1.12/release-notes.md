# GameTranslator IT 1.1.12

Release di correzione del testo della modalità amministratore. Impostazioni, lingue installate, modelli, selezioni, richieste di assistenza e dati esistenti restano invariati.

## Novità rispetto a 1.1.11

- **Banner amministratore più chiaro**: rimosse le ripetizioni e la formulazione ambigua. Ora mostra `MODALITÀ AMMINISTRATORE ATTIVA` e, sotto, `Sessione valida fino alle HH:mm. Alla chiusura dell'app dovrai effettuare un nuovo accesso.`
- **Nessun cambiamento al comportamento**: password, sessione di 2 ore, logout, verifica lato servizio, Chat Assistenza e dashboard restano invariati.
- **Solo correzione testuale**: nessuna modifica funzionale e nessuna nuova raccolta dati.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.12.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.12.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.12.zip` e `GameTranslatorIT-1.1.12-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.12.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.12` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Test UI Automation: login amministratore, verifica del nuovo testo del banner e logout.
- Test di regressione della Chat Assistenza: creazione richiesta, storico e replica utente.
- Test con più monitor fisici non eseguibile in questa sessione (PC di sviluppo con un solo schermo); la logica preesistente è invariata.
