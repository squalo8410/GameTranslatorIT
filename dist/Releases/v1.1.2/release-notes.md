# GameTranslator IT 1.1.2

Release correttiva pubblicata dopo `v1.1.1`. L'aggiornamento automatico la rileva e può applicare il differenziale senza reinstallare l'app; la release `v1.1.1` resta disponibile e invariata. Impostazioni, lingue installate e selezioni vengono conservate.

## Novità rispetto a 1.1.1

- **Voce senza ripetizioni**: la stessa frase non viene più pronunciata due volte di fila. Il controllo è per riquadro, quindi due selezioni con la stessa traduzione vengono lette una volta ciascuna.
- **Pulsante `Riascolta ultima frase`**: disponibile nella finestra principale, nel pannello di controllo e nel controllo rapido. È abilitato dopo la prima lettura e mostra l'ultima frase pronunciata nel tooltip.
- Le correzioni delle ultime tre lingue (`zh-Hans`, `zh-Hant`, `pt-BR`) e tutte le funzionalità della versione `1.1.1` restano incluse.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.2.exe`: installer EXE, cartella di destinazione scelta dall'utente.
- `GameTranslatorIT-Portable-1.1.2.zip`: portable con runtime locale; usa i modelli già installati oppure gli archivi modello della release `v1.0.9`.
- `GameTranslatorIT-Delta-1.1.2.zip` e `GameTranslatorIT-1.1.2-(installer|portable)-manifest.json`: aggiornamento solo dei file cambiati, con hash SHA256, backup temporaneo e rollback.
- File `.sha256` corrispondenti per la verifica integrità.
- `GameTranslatorIT-1.1.2.msix`: pubblicato solo se il certificato di firma è configurato nel repository.

Gli archivi dei 100 modelli e le portable `Essenziali`/`Completo` non vengono ricaricati dalla build CI perché superano il limite GitHub di 2 GB: restano disponibili nella release `v1.0.9` o vengono generati localmente con `BuildRelease.ps1 -Version 1.1.2` senza `-SkipModelAssets`.

## Verifiche

- Compilazione Release con 0 avvisi e 0 errori.
- App installata aggiornata con il fix e riavviata; servizio di traduzione locale raggiungibile.
- Test su un secondo PC fisico pulito e aggiornamento delta applicato sull'app installata non eseguiti: la procedura è documentata nel README.
