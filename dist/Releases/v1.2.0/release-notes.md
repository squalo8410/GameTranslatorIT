# GameTranslator IT 1.2.0

Tutte le 58 lingue restano selezionabili, con rilevamento automatico della sorgente, cambio lingua senza riavvio e fallback online esplicito per le 8 lingue senza modello Argos.

## Asset pubblicati
- GameTranslatorIT-Setup-1.2.0.exe (installer EXE, scarica i modelli al primo avvio)
- GameTranslatorIT-Portable-1.2.0.zip (portable con runtime locale; usa gli archivi modello qui sotto oppure i modelli giÃ  installati nel profilo)
- GameTranslatorIT-Portable-Essenziali-1.2.0.zip (portable offline con le coppie it/es/fr/pt/zh â†” inglese)
- GameTranslatorIT-Models-1.2.0.part*.zip + relativi .sha256 (100 modelli Argos, ricomposti automaticamente dall'app)
- GameTranslatorIT-1.2.0.msix (pacchetto MSIX firmato, quando disponibile)
- GameTranslatorIT-Delta-1.2.0.zip + GameTranslatorIT-1.2.0-(installer|portable)-manifest.json (aggiornamento solo dei file cambiati, con hash e verifica)
- File .sha256 corrispondenti per la verifica integritÃ 

La copia completa con tutti i modelli (~10 GB) viene creata solo in locale, perchÃ© supera il limite GitHub di 2 GB per asset.

Aggiornamento differenziale: il manifest elenca gli hash di tutti i file dell'app; il client scarica solo l'archivio dei file nuovi/modificati, verifica ogni hash, conserva un backup in TEMP e ripristina in caso di errore. La fonte del manifest Ã¨ configurabile in Impostazioni > AGGIORNAMENTI oppure con GITUPDATER_MANIFEST_URL. Senza manifest viene usato il pacchetto completo giÃ  pubblicato.

Le impostazioni utente in %APPDATA%\GameTranslatorIT, le lingue installate e le selezioni vengono conservate: non fanno parte del manifest e non vengono mai sostituite.