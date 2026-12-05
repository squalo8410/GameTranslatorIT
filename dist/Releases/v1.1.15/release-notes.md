# GameTranslator IT 1.1.15

Release dedicata alla Chat Assistenza tra PC diversi. Impostazioni, lingue installate, modelli, selezioni e dati esistenti restano invariati.

## Novità rispetto a 1.1.14

- **Scambio richieste tra PC con file `.gtiticket`**: l'utente seleziona una richiesta e usa `Esporta…`; l'amministratore la apre con `Importa richiesta da file…` nella dashboard. Dopo la risposta, l'amministratore usa `Esporta richiesta` e l'utente la reimporta con `Importa file…`. Il file contiene conversazione e allegati; i messaggi già presenti non vengono duplicati.
- **Server assistenza condiviso configurabile**: in **Impostazioni → ASSISTENZA** si può indicare l'indirizzo di un server comune (es. `https://assistenza.example.it`). In alternativa si usa la variabile `GTIT_SUPPORT_SERVER`. Con un indirizzo configurato, utente e amministratore leggono lo stesso archivio.
- **Servizio con indirizzo e password configurabili**: avvio con `--server --server-bind 0.0.0.0 --server-port <porta> --server-data <cartella>` (o `GTIT_SERVER_BIND`, `GTIT_SERVER_PORT`, `GTIT_SERVER_DATA`). Alla prima creazione delle credenziali, `GTIT_ADMIN_PASSWORD` imposta una password amministratore robusta, salvata solo come hash PBKDF2.
- **Interfaccia più chiara**: la chat e la dashboard spiegano che, senza server condiviso, le richieste restano sul PC e si trasferiscono con il file `.gtiticket`.
- **Nessun cambiamento funzionale** a traduzione, lingue, impostazioni, banner amministratore e aggiornamenti.

## Come funziona in pratica

1. **Senza server** (predefinito): l'amico esporta la richiesta e invia il file `.gtiticket` all'amministratore. L'amministratore importa, risponde, esporta e restituisce il file. L'amico lo importa e vede la risposta.
2. **Con server condiviso**: si configura lo stesso indirizzo su entrambi i PC; la richiesta compare direttamente nella dashboard dell'amministratore.

Il file `.gtiticket` è JSON leggibile e contiene la conversazione e gli allegati: va trattato come un documento personale.

## Come aggiornare

L'aggiornamento automatico dalla finestra dell'app funziona anche con la Chat Assistenza attiva: viene scaricato solo l'archivio differenziale, ogni file è verificato con SHA256, prima della sostituzione viene creato un backup temporaneo e in caso di errore si ripristina la versione precedente.

In alternativa si può usare l'installer `GameTranslatorIT-Setup-1.1.15.exe` mantenendo la cartella di destinazione già scelta: impostazioni, lingue, selezioni, modelli e dati di assistenza restano invariati.

Le installazioni ferme a 1.1.11 o 1.1.12 non riescono ad aggiornarsi da sole per il vecchio difetto dell'updater: in quel caso va eseguito una volta `GameTranslatorIT-Setup-1.1.15.exe`.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.15.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.15.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello delle release precedenti.
- `GameTranslatorIT-Delta-1.1.15.zip` e `GameTranslatorIT-1.1.15-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.15.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Test su due archivi separati: creazione richiesta, esportazione, importazione amministratore, risposta, esportazione, importazione utente e deduplica dei messaggi. Tutto superato.
- Test del servizio con bind su `0.0.0.0` e login con password iniziale da `GTIT_ADMIN_PASSWORD`; la password iniziale predefinita viene rifiutata.
- Test UI completo su dashboard e chat: login, richiesta, selezione, risposta, cambio stato, logout e presenza dei nuovi comandi Esporta/Importa.
