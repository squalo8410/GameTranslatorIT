# GameTranslator IT 1.1.13

Release di correzione dell'aggiornamento automatico. Impostazioni, lingue installate, modelli, selezioni, richieste di assistenza e dati esistenti restano invariati.

## Novità rispetto a 1.1.12

- **Aggiornamento in-app corretto**: prima della sostituzione dei file l'updater arresta anche il servizio locale di assistenza (`GameTranslatorIT.App.exe --server`), che teneva bloccati `GameTranslatorIT.App.dll`, `GameTranslatorIT.App.exe` e gli altri componenti. Era questa la causa dell'errore `Impossibile creare un file, se il file esiste già.` e del mancato aggiornamento da 1.1.11 a 1.1.12.
- **Sostituzione più robusta**: i file vengono rimpiazzati in modo atomico, con nuovi tentativi automatici se un file è ancora momentaneamente in uso.
- **Pacchetto completo**: la stessa pulizia dei processi viene eseguita anche dal percorso installer/portable, così il servizio locale non blocca più nemmeno quel tipo di aggiornamento.
- **Nessun cambiamento funzionale**: Chat Assistenza, modalità amministratore, traduzione, lingue e impostazioni restano invariati.

## Nota importante per chi usa la 1.1.11 o la 1.1.12

L'updater della 1.1.11 e della 1.1.12 contiene il difetto corretto in questa versione, quindi **non riesce a installare da solo la 1.1.13**. Per il primo passaggio è necessario usare una volta l'installer EXE `GameTranslatorIT-Setup-1.1.13.exe`: la cartella di destinazione può restare quella già scelta e impostazioni, lingue, selezioni, modelli e dati di assistenza restano invariati. Dalla 1.1.13 in poi l'aggiornamento automatico dalla finestra dell'app funziona regolarmente, anche con la Chat Assistenza attiva.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.13.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.13.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.13.zip` e `GameTranslatorIT-1.1.13-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.13.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.13` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Test mirato del blocco: servizio locale attivo nella cartella di destinazione, aggiornamento differenziale completato su tutti i file, servizio arrestato e versione aggiornata.
- Test della copia installata 1.1.13: avvio della finestra principale, servizio locale e motore di traduzione attivi, chiusura regolare; impostazioni e dati di assistenza invariati rispetto alla 1.1.11.
- Test con più monitor fisici non eseguibile in questa sessione (PC di sviluppo con un solo schermo); la logica preesistente è invariata.
