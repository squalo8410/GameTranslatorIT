# GameTranslator IT 1.1.19

Correzione per l'avvio del motore di traduzione su PC dove la traduzione non partiva (es. Minecraft: "non è possibile avviare il motore di traduzione").

## Correzioni principali

- **Motore di traduzione locale incluso/autonomo**: l'installer usa il runtime LibreTranslate con Python incluso (`Runtime\LibreTranslate`) e l'app lo avvia con percorsi relativi (niente dipendenza da Python installato sul PC).
- **Nessun percorso assoluto della macchina di build**: l'avvio preferisce `python.exe` + `avvia-libretranslate.py` nella cartella runtime dell'app; i wrapper `.exe` vengono usati solo come fallback legacy.
- **Riparazione automatica**: se il runtime manca o è incompleto (tipico dopo aggiornamento differenziale/installazione danneggiata), l'app tenta il ripristino automatico dal pacchetto ufficiale; resta disponibile anche il pulsante "Ripara motore locale".
- **Errori più chiari in italiano**: messaggi espliciti quando il motore non parte o non è pronto, con indicazione della cartella controllata e della soluzione.
- **Nessuna chiave personale inclusa**: nessun token/chiave hardcoded; il token GitHub resta opzionale e locale.

## Funzionalità mantenute

- Lettura sottotitoli (OCR)
- Traduzione
- Lettura a voce / TTS
- Controllo velocità voce

## Nota

Per la traduzione locale i modelli lingua possono essere scaricati/installati al primo uso (in base ai modelli presenti). L'installer include il motore/runtime, non richiede Python sul PC dell'utente.

## Asset

- `GameTranslatorIT-Setup-1.1.19.exe`
- `GameTranslatorIT-Portable-1.1.19.zip`
- File `.sha256` corrispondenti

## Verifiche

- Compilazione Release: 0 avvisi, 0 errori.
- Installer EXE generato localmente.
