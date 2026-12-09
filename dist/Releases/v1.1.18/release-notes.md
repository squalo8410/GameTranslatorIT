# GameTranslator IT 1.1.18

Hotfix per il crash all'apertura delle Impostazioni introdotto in 1.1.17.

## Correzioni

- **Fix crash Impostazioni (XAML ParseException / Char non valido)**: corretto il carattere `PasswordChar` non valido nella finestra Impostazioni che impediva l'apertura della schermata.

## Include anche (da 1.1.17)

- Impostazioni voce complete (rilevamento voci di sistema, filtro, velocità/preset, pitch, stile quando supportato, prova voce/stop).
- Gestione TTS più robusta con coda asincrona per ridurre blocchi su sottotitoli rapidi.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.18.exe`
- `GameTranslatorIT-Portable-1.1.18.zip`
- `GameTranslatorIT-Delta-1.1.18.zip` e manifest installer/portable
- File `.sha256` corrispondenti
- `GameTranslatorIT-1.1.18.msix` solo se il certificato di firma è configurato

## Verifiche

- Compilazione Release: 0 avvisi, 0 errori.
