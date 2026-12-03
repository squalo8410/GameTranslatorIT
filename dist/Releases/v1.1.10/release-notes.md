# GameTranslator IT 1.1.10

Release correttiva per la scelta della sorgente di cattura. Impostazioni, lingue installate, modelli e riquadri restano invariati. Le release precedenti restano disponibili e invariate.

## Novità rispetto a 1.1.9

- **Tre sorgenti mutuamente esclusive**: nella finestra principale, nelle Impostazioni e nel Pannello di controllo ora si sceglie una sola modalità per volta tra “Schermo intero / monitor selezionato”, “Finestra di gioco” e “Solo riquadri selezionati”. Non è più possibile avere contemporaneamente schermo/finestra e selezione.
- **Selezione riquadri esplicita**: “Solo riquadri selezionati” attiva la lettura esclusivamente delle aree disegnate, mentre scegliendo schermo o finestra la lettura torna all'area sottotitoli automatica.
- **Scelta coerente in tutta l'app**: la finestra principale e il pannello di controllo usano lo stesso stato notificante, quindi i pulsanti della modalità restano sincronizzati.
- **Salvataggio immediato**: la modalità scelta viene salvata subito; se la traduzione è attiva, la pipeline riparte sulla nuova sorgente.
- **Impostazioni**: selezionando un riquadro dall'editor, la modalità passa automaticamente a “Solo riquadri selezionati” per evitare configurazioni contraddittorie.
- Restano incluse tutte le correzioni di 1.1.9: selezione del monitor stabile durante i refresh, overlay sempre visibile con la finestra di gioco, anteprima della selezione, voce più fluida, log persistenti e riparazione automatica/manuale del motore locale.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.10.exe`: installer EXE con runtime locale incluso; cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.10.zip`: portable con runtime locale (Python incluso); usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.10.zip` e `GameTranslatorIT-1.1.10-(installer|portable)-manifest.json`: aggiornamento dei soli file dell'app, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.10.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.10` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- Test UI Automation sulla finestra principale: passaggio Schermo → Finestra di gioco → Solo riquadri con una sola opzione selezionata per volta e salvataggio corretto di `CaptureMode` e `UseCaptureRegions`.
- Test UI Automation sulla finestra Impostazioni: stato iniziale coerente, passaggio a Schermo e a Solo riquadri, salvataggio e persistenza verificati in entrambe le direzioni.
- Test con più monitor fisici non eseguibile in questa sessione (PC di sviluppo con un solo schermo); la logica è stata verificata sul codice e sulla build.
