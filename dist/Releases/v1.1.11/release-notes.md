# GameTranslator IT 1.1.11

Nuova release con **Chat Assistenza** e **Accesso Admin** integrati nella stessa app. Impostazioni, lingue installate, modelli, selezioni e dati esistenti restano invariati. Le release precedenti restano disponibili e invariate.

## Novità rispetto a 1.1.10

- **Un solo programma, due modalità**: l'utente normale continua a usare l'app senza account e senza login. `Accesso Admin` apre un accesso protetto da password con mostra/nascondi, Login e Annulla; il logout riporta subito alla modalità utente normale. Non esiste un secondo eseguibile amministratore e l'installazione/aggiornamento sono gli stessi per tutti.
- **Nessuna sessione automatica**: all'avvio l'app parte sempre in modalità utente normale e non conserva privilegi tra un avvio e l'altro.
- **Verifica lato servizio**: l'autenticazione e ogni azione privilegiata sono controllate da un servizio locale avviato dallo stesso eseguibile con `--server`, in ascolto esclusivamente su `127.0.0.1` con porta dinamica. Il client non può concedersi privilegi modificando flag o file.
- **Password mai in chiaro**: nel file `admin.json` restano solo algoritmo, iterazioni, sale e hash PBKDF2-SHA256; il client non conosce né confronta la password. Le sessioni usano token casuali, sul disco resta solo l'hash SHA256 con scadenza di 2 ore.
- **Messaggi chiari**: con password errata compare esattamente `Password amministratore non corretta.`; sono presenti limiti di 5 tentativi di login al minuto e 20 nuove richieste all'ora.
- **Chat Assistenza**: modulo italiano con `Nome utente` obbligatorio, email facoltativa, categoria (`Problema tecnico`, `Traduzione`, `Audio e voce`, `Aggiornamento`, `Altro`), oggetto, descrizione e fino a 3 allegati da 4 MB. L'utente vede le proprie richieste, la conversazione e le risposte dell'assistenza, e può replicare finché la richiesta non è chiusa.
- **Dashboard amministratore**: elenco e ricerca delle richieste, dettaglio della conversazione, risposta, cambio stato (`Aperto`, `In lavorazione`, `Chiuso`) e download degli allegati. Senza sessione valida la dashboard non è raggiungibile e le API rispondono `401`.
- **Dati separati e persistenti**: credenziali, sessioni, richieste e allegati sono in `%LOCALAPPDATA%\GameTranslatorIT\Server\`, non vengono toccati dagli aggiornamenti e il servizio si arresta dopo 30 minuti di inattività.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.11.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.11.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.11.zip` e `GameTranslatorIT-1.1.11-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.11.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.11` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Test del servizio locale: password errata con messaggio esatto, login corretto, validazione sessione, rifiuto `401` senza token, creazione e lettura richiesta, risposta amministratore, replica utente, allegati, cambio stato, logout e rifiuto del token revocato.
- Test UI Automation completo: avvio senza sessione amministratore, creazione richiesta, replica utente, password errata rifiutata con il messaggio esatto, login corretto, dashboard con richiesta e replica, risposta amministratore, cambio stato, risposta visibile all'utente, replica disabilitata su richiesta chiusa e logout con ritorno alla modalità normale.
- Verifica che password, hash e token non siano presenti nel codice client distribuito.
- Test con più monitor fisici non eseguibile in questa sessione (PC di sviluppo con un solo schermo); la logica preesistente è invariata.
