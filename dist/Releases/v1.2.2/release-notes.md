# GameTranslator IT 1.2.2

Aggiornamento dei consigli di gioco: ora scelgono l'azione che indica davvero un oggetto o un luogo e gestiscono correttamente le situazioni di pericolo. Tutte le 58 lingue restano selezionabili, con rilevamento automatico della sorgente, cambio lingua senza riavvio e fallback online esplicito per le 8 lingue senza modello Argos.

## Novità rispetto a 1.2.1
- Consigli più precisi: con «Press E to pick up the amulet» il consiglio parla dell'amuleto da prendere, non del solo tasto premuto.
- Nuove parole comuni riconosciute (amuleto, spada, pozione, pergamena, portale, dungeon, ascensore e altre) con significato e pronuncia approssimativa.
- Frasi con nemici o pericoli: il consiglio invita a restare al riparo invece di suggerire di cercarli.
- Restano validi i consigli in 2-3 frasi, senza ripetizioni, con lettura ad alta voce opzionale e senza rallentare la traduzione.

## Asset pubblicati
- GameTranslatorIT-Setup-1.2.2.exe (installer EXE con runtime LibreTranslate incluso; scarica i modelli al primo avvio)
- GameTranslatorIT-Portable-1.2.2.zip (portable con runtime locale; usa i modelli già installati nel profilo o gli archivi della release v1.0.9)
- GameTranslatorIT-Delta-1.2.2.zip + GameTranslatorIT-1.2.2-(installer|portable)-manifest.json (aggiornamento solo dei file cambiati, con hash e verifica)
- File .sha256 corrispondenti per la verifica integrità

I 100 modelli Argos (~10 GB) restano negli archivi `GameTranslatorIT-Models-1.0.9.part*.zip` della release v1.0.9: vengono ricomposti automaticamente dall'app e non sono ricaricati a ogni versione. Il pacchetto MSIX firmato viene pubblicato solo quando il certificato è configurato. La copia completa con tutti i modelli viene creata solo in locale, perché supera il limite GitHub di 2 GB per asset.

Aggiornamento differenziale: il manifest elenca gli hash di tutti i file dell'app; il client scarica solo l'archivio dei file nuovi/modificati, verifica ogni hash, conserva un backup in TEMP e ripristina in caso di errore. La fonte del manifest è configurabile in Impostazioni > AGGIORNAMENTI oppure con GITUPDATER_MANIFEST_URL. Senza manifest viene usato il pacchetto completo già pubblicato.

Le impostazioni utente in %APPDATA%\GameTranslatorIT, le lingue installate e le selezioni vengono conservate: non fanno parte del manifest e non vengono mai sostituite.
