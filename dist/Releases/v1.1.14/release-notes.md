# GameTranslator IT 1.1.14

Release di correzione del pannello richieste della modalità amministratore. Impostazioni, lingue installate, modelli, selezioni, richieste di assistenza e dati esistenti restano invariati.

## Novità rispetto a 1.1.13

- **Dashboard amministratore più chiara**: quando non ci sono richieste, l'elenco mostra un messaggio esplicito con le istruzioni per crearne una, invece di lasciare il pannello di destra vuoto e apparentemente non funzionante.
- **Selezione sempre funzionante**: selezionando una richiesta dall'elenco si carica subito il dettaglio, con risposta amministratore e cambio stato disponibili.
- **Meno confusione**: rimosso il menu `Nuovo stato rapido` vuoto e non utilizzato; resta il controllo funzionale `Stato richiesta` con `Applica stato`. L'etichetta `Filtro stato` è ora ben visibile sopra l'elenco.
- **Archivio assistenza più sicuro**: il servizio locale salva automaticamente una copia di sicurezza `tickets.json.bak` e la usa per ripristinare l'archivio se il file principale manca o è corrotto, evitando di perdere tutte le richieste.
- **Nessun cambiamento funzionale** a traduzione, lingue, impostazioni e banner amministratore.

## Come aggiornare

L'aggiornamento automatico dalla finestra dell'app funziona anche con la Chat Assistenza attiva: viene scaricato solo l'archivio differenziale, ogni file è verificato con SHA256, prima della sostituzione viene creato un backup temporaneo e in caso di errore si ripristina la versione precedente.

In alternativa è possibile usare l'installer `GameTranslatorIT-Setup-1.1.14.exe` mantenendo la cartella di destinazione già scelta: impostazioni, lingue, selezioni, modelli e dati di assistenza restano invariati.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.14.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.14.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello delle release precedenti.
- `GameTranslatorIT-Delta-1.1.14.zip` e `GameTranslatorIT-1.1.14-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.14.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Test completo del flusso: dashboard vuota con messaggio esplicito, creazione richiesta dalla Chat Assistenza, selezione nell'elenco, risposta amministratore, cambio stato, risposta visibile all'utente e logout.
- Stesso test ripetuto sull'app installata da sorgente e sulle installazioni locali, con archivio ripulito dai ticket di prova.
- Test della copia di sicurezza `tickets.json.bak`: creazione al salvataggio e ripristino dell'archivio dopo la rimozione del file principale.
