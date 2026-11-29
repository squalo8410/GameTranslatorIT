# GameTranslator IT 1.1.1

Release correttiva pubblicata dopo `v1.1.0`. L'aggiornamento automatico rileva questa versione e può applicare il differenziale senza reinstallare l'app; la release `v1.1.0` resta disponibile e invariata. Impostazioni, lingue installate e selezioni vengono conservate.

## Fix rispetto a 1.1.0

- **Ultime tre lingue installabili**: `Cinese semplificato` (`zh-Hans`), `Cinese tradizionale` (`zh-Hant`) e `Portoghese (Brasile)` (`pt-BR`) venivano cercate nell'indice Argos con tag non esistenti. Ora vengono convertite nei pacchetti reali `zh` e `pt`; l'installazione bulk le completa e il conteggio delle lingue mancanti arriva a zero.
- **Traduzione coerente**: le stesse tre voci vengono indirizzate al motore locale con i codici accettati da LibreTranslate. `en → zh-Hans`, `en → zh-Hant` e `en → pt-BR` usano il provider locale senza passare online.
- **Cartella modelli configurabile**: l'installazione non dipende più da un junction rotto nel profilo; `ARGOS_PACKAGES_DIR` punta alla cartella scelta in Impostazioni. La procedura usa `model.install()` con fallback a `package.install_from_path`.
- **Processi orfani**: prima dell'avvio del servizio locale vengono chiusi i processi LibreTranslate rimasti sulla porta configurata.
- **Monitor e finestre**: conteggio reale dei monitor e nomi numerati; identificazione della finestra per handle e PID.
- **Icona e menu**: icona dell'applicazione e del menu di sistema; eliminazione delle selezioni con tasto destro nel selettore.
- **Selezioni**: clic su un riquadro non selezionato lo seleziona prima dello spostamento; il pulsante `Elimina selezione` rimuove anche l'ultimo riquadro, con conferma e aggiornamento immediato.

Il cinese tradizionale usa lo stesso pacchetto Argos del cinese semplificato: il testo prodotto dal motore locale è in caratteri semplificati. Per il carattere tradizionale è disponibile il fallback online esplicito.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.1.exe`: installer EXE, cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.1.zip`: portable con runtime locale; usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.1.zip` e `GameTranslatorIT-1.1.1-(installer|portable)-manifest.json`: aggiornamento solo dei file cambiati, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.1.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.1` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- `/languages` del servizio locale: 48 codici, `zh-Hans` e `pt` presenti; catalogo 50/50 lingue locali installate, 0 mancanti.
- Traduzioni locali verificate: `en → zh-Hans`, `en → zh-Hant`, `en → pt-BR`, `zh-Hans → en`.
- Test su un secondo PC fisico pulito, monitor/audio reali e aggiornamento delta applicato sull'app installata non eseguiti: la procedura è documentata nel README.
