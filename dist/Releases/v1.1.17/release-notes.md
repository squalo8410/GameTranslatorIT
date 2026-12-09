# GameTranslator IT 1.1.17

Release con impostazioni voce avanzate e gestione TTS più stabile durante i sottotitoli rapidi.

## Novità rispetto a 1.1.16

- **Impostazioni voce complete**: nuova sezione "Impostazioni voce" con rilevamento automatico delle voci installate in Windows (nome, lingua, genere), filtro per voci disponibili (femminile/maschile/naturale quando rilevabile dai metadati, oppure per lingua) e nessuna voce hardcoded.
- **Controllo voce**: preset velocità (molto lenta/lenta/normale/veloce/molto veloce) + slider fine, controllo tono (pitch) quando supportato dal motore, e selezione stile solo se supportata dal motore/voce.
- **Prova voce**: pulsante "Prova voce" con "Ferma"; l'anteprima usa le impostazioni selezionate e non interferisce con la lettura dei sottotitoli in gioco.
- **Coda/lettura TTS più robusta**: la lettura vocale viene gestita in modo asincrono separato dal flusso di acquisizione/traduzione per ridurre i blocchi quando arrivano sottotitoli nuovi in rapida successione.
- Nessun cambiamento distruttivo alle funzioni esistenti (OCR, traduzione, overlay, audio, aggiornamenti).

## Nota importante

Questa release include una prima integrazione della nuova coda TTS richiesta: in caso di backlog elevato l'app privilegia le frasi più recenti per evitare ritardi accumulati. Se serve una semantica diversa (es. leggere sempre ogni frase senza mai scartare), va confermata la specifica completa della coda.

## Asset pubblicati

- `GameTranslatorIT-Setup-1.1.17.exe`
- `GameTranslatorIT-Portable-1.1.17.zip`
- `GameTranslatorIT-Delta-1.1.17.zip` e manifest installer/portable
- File `.sha256` corrispondenti
- `GameTranslatorIT-1.1.17.msix` solo se il certificato di firma è configurato

## Verifiche

- Compilazione Release: 0 avvisi, 0 errori.
