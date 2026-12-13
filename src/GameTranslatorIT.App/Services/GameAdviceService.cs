using System.Text.RegularExpressions;

namespace GameTranslatorIT.App.Services;

/// <summary>Consiglio breve ricavato dal sottotitolo e dal gioco in primo piano.</summary>
public sealed record GameAdvice(string Text, string Signature, string? GameName, bool Confident);

/// <summary>
/// Analisi locale dei sottotitoli, senza servizi esterni e senza bloccare la
/// traduzione. Il consiglio usa solo ciò che il testo dice davvero: quando
/// l'obiettivo non è chiaro lo dichiara, invece di inventare una missione.
/// </summary>
public sealed class GameAdviceService
{
    private sealed record ActionRule(Regex Pattern, string Infinitive, string Imperative, bool MoveTo = false);

    private sealed record WordEntry(string Italian, string Pronunciation, bool Place = false, bool Verb = false);

    private static readonly Regex SentenceSplit = new(@"(?<=[.!?])\s+|\r?\n+", RegexOptions.Compiled);
    private static readonly Regex WordRegex = new(@"[A-Za-z][A-Za-z'\-]{2,}", RegexOptions.Compiled);
    private static readonly Regex PlaceRegex = new(
        @"\b(?:at|in|into|inside|near|through|across|behind|under|above|on|by)\s+(?:the\s+|a\s+|an\s+|your\s+|my\s+)?(?<place>[A-Za-z0-9][A-Za-z0-9' \-]{1,40})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex[] IgnoredPatterns =
    {
        new(@"^\s*(?:press\s+any\s+key\b.*|loading\b.*|please\s+wait\b.*|saving\b.*|autosaving\b.*|continue\s*[.…]*)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"^\s*(?:yes|no|ok|okay|cancel|back|resume|quit|exit)\s*[.…]*\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled)
    };

    private static readonly Regex DangerRegex = new(
        @"\b(?:enemies|enemy|guards?|hostiles?|soldiers?|snipers?|boss|trap|alarm)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> Fillers = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "your", "my", "his", "her", "our", "their", "this", "that", "these", "those",
        "please", "now", "again", "some", "any", "all", "of", "from", "with", "and", "or", "but",
        "to", "at", "in", "on", "for", "near", "inside", "into", "around", "there", "here", "it",
        "them", "him", "us", "me", "you", "we", "they", "i", "he", "she", "is", "are", "was", "were",
        "be", "been", "will", "would", "can", "could", "should", "must", "have", "has", "had", "do",
        "does", "did", "not", "no", "very", "just", "then", "than", "so", "if", "when", "while"
    };

    private static readonly ActionRule[] ActionRules =
    {
        new(new Regex(@"\b(?:find|locate|search\s+for|look\s+for)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "trovare", "Cerca"),
        new(new Regex(@"\b(?:go|get|head|move|travel|run|walk)\s+(?:to|towards?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "raggiungere", "Vai verso", true),
        new(new Regex(@"\b(?:reach|arrive\s+at|return\s+to|get\s+back\s+to)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "raggiungere", "Raggiungi", true),
        new(new Regex(@"\b(?:open|unlock)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "aprire", "Apri"),
        new(new Regex(@"\b(?:use|activate|press|push|pull|turn\s+on|switch\s+on)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "usare", "Usa"),
        new(new Regex(@"\b(?:take|grab|pick\s+up|collect|gather|retrieve)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "prendere", "Prendi"),
        new(new Regex(@"\b(?:bring|deliver|carry|return)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "portare", "Porta"),
        new(new Regex(@"\b(?:talk\s+to|speak\s+to|ask|meet|contact)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "parlare con", "Parla con"),
        new(new Regex(@"\b(?:kill|take\s+out|eliminate|defeat)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "eliminare", "Elimina"),
        new(new Regex(@"\b(?:destroy|blow\s+up|disable)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "distruggere", "Distruggi"),
        new(new Regex(@"\b(?:escape|get\s+out|flee|leave)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "fuggire", "Fuggi", true),
        new(new Regex(@"\b(?:rescue|save|protect|defend)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "salvare", "Salva"),
        new(new Regex(@"\b(?:repair|fix|restore)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "riparare", "Ripara"),
        new(new Regex(@"\b(?:hack|access|download|upload|copy)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "accedere a", "Accedi a"),
        new(new Regex(@"\b(?:follow|track|chase)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "seguire", "Segui", true),
        new(new Regex(@"\b(?:wait|stay|hold)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "aspettare", "Aspetta"),
        new(new Regex(@"\b(?:hide|sneak|avoid)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "nasconderti", "Nasconditi"),
        new(new Regex(@"\b(?:drive|fly|sail|ride)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "guidare", "Guida", true)
    };

    /// <summary>Oggetti, luoghi e persone concrete che compaiono nei giochi.</summary>
    private static readonly Dictionary<string, WordEntry> Nouns = new(StringComparer.OrdinalIgnoreCase)
    {
        ["key"] = new("la chiave", "chì"),
        ["keycard"] = new("la chiave magnetica", "chì-card"),
        ["card"] = new("la tessera", "card"),
        ["pass"] = new("il permesso", "pàss"),
        ["badge"] = new("il distintivo", "bàdg"),
        ["door"] = new("la porta", "dòr"),
        ["gate"] = new("il cancello", "ghèit"),
        ["lever"] = new("la leva", "lì-ver"),
        ["switch"] = new("l'interruttore", "suìc"),
        ["button"] = new("il pulsante", "bà-ton"),
        ["panel"] = new("il pannello", "pà-nel"),
        ["valve"] = new("la valvola", "vàlv"),
        ["fuse"] = new("il fusibile", "fiùs"),
        ["wire"] = new("il filo", "uài-er"),
        ["cable"] = new("il cavo", "kèi-bel"),
        ["weapon"] = new("l'arma", "uè-pon"),
        ["gun"] = new("la pistola", "gan"),
        ["pistol"] = new("la pistola", "pì-stol"),
        ["rifle"] = new("il fucile", "rài-fol"),
        ["shotgun"] = new("il fucile a pompa", "sciòt-gan"),
        ["ammo"] = new("le munizioni", "à-mo"),
        ["ammunition"] = new("le munizioni", "a-miu-nì-scion"),
        ["armor"] = new("l'armatura", "àr-mor"),
        ["shield"] = new("lo scudo", "scìld"),
        ["grenade"] = new("la granata", "gre-nèid"),
        ["bomb"] = new("la bomba", "bom"),
        ["explosive"] = new("l'esplosivo", "ex-plòu-siv"),
        ["medkit"] = new("la cassetta di pronto soccorso", "mèd-kit"),
        ["medicine"] = new("la medicina", "mè-di-sin"),
        ["antidote"] = new("l'antidoto", "àn-ti-dòut"),
        ["cure"] = new("la cura", "kiùr"),
        ["battery"] = new("la batteria", "bà-te-ri"),
        ["fuel"] = new("il carburante", "fiùl"),
        ["code"] = new("il codice", "còud"),
        ["password"] = new("la password", "pàs-uord"),
        ["computer"] = new("il computer", "com-più-ter"),
        ["terminal"] = new("il terminale", "tèr-mi-nal"),
        ["generator"] = new("il generatore", "gè-ne-rèi-tor"),
        ["radio"] = new("la radio", "rèi-dio"),
        ["phone"] = new("il telefono", "fòun"),
        ["map"] = new("la mappa", "mèp"),
        ["torch"] = new("la torcia", "tòrc"),
        ["lantern"] = new("la lanterna", "làn-tern"),
        ["crowbar"] = new("il piede di porco", "cròu-bar"),
        ["screwdriver"] = new("il cacciavite", "scrù-drai-ver"),
        ["rope"] = new("la corda", "ròup"),
        ["vehicle"] = new("il veicolo", "vì-i-col"),
        ["car"] = new("l'auto", "car"),
        ["truck"] = new("il camion", "tràc"),
        ["boat"] = new("la barca", "bòut"),
        ["helicopter"] = new("l'elicottero", "hè-li-còp-ter"),
        ["train"] = new("il treno", "trèin"),
        ["plane"] = new("l'aereo", "plèin"),
        ["ship"] = new("la nave", "scìp"),
        ["safe"] = new("la cassaforte", "sèif"),
        ["crate"] = new("la cassa", "krèit"),
        ["chest"] = new("il baule", "cest"),
        ["backpack"] = new("lo zaino", "bàc-pac"),
        ["bag"] = new("la borsa", "bàg"),
        ["artifact"] = new("il manufatto", "àr-ti-fact"),
        ["relic"] = new("la reliquia", "rè-lic"),
        ["letter"] = new("la lettera", "lè-ter"),
        ["note"] = new("il biglietto", "nòut"),
        ["book"] = new("il libro", "bùc"),
        ["document"] = new("il documento", "dò-kiu-ment"),
        ["package"] = new("il pacco", "pà-kegh"),
        ["clue"] = new("l'indizio", "clù"),
        ["evidence"] = new("la prova", "è-vi-dens"),
        ["camera"] = new("la telecamera", "kà-me-ra"),
        ["tape"] = new("la cassetta", "tèip"),
        ["disk"] = new("il disco", "disc"),
        ["drive"] = new("il disco", "dràiv"),
        ["file"] = new("il file", "fàil"),
        ["data"] = new("i dati", "dèi-ta"),
        ["chip"] = new("il chip", "cìp"),
        ["module"] = new("il modulo", "mò-diul"),
        ["coal"] = new("il carbone", "còul"),
        ["wood"] = new("la legna", "uùd"),
        ["metal"] = new("il metallo", "mè-tal"),
        ["scrap"] = new("il rottame", "scrèp"),
        ["gold"] = new("l'oro", "gòuld"),
        ["money"] = new("i soldi", "mà-ni"),
        ["diamond"] = new("il diamante", "dài-mond"),
        ["crystal"] = new("il cristallo", "krì-stal"),
        ["food"] = new("il cibo", "fùd"),
        ["water"] = new("l'acqua", "uò-ter"),
        ["hostage"] = new("l'ostaggio", "hò-stig"),
        ["hostages"] = new("gli ostaggi", "hò-stig"),
        ["survivor"] = new("il sopravvissuto", "sor-vài-vor"),
        ["survivors"] = new("i sopravvissuti", "sor-vài-vor"),
        ["prisoner"] = new("il prigioniero", "prì-so-ner"),
        ["prisoners"] = new("i prigionieri", "prì-so-ner"),
        ["scientist"] = new("lo scienziato", "sài-en-tist"),
        ["doctor"] = new("il medico", "dòc-tor"),
        ["guard"] = new("la guardia", "ghàrd"),
        ["guards"] = new("le guardie", "ghàrd"),
        ["soldier"] = new("il soldato", "sòl-giar"),
        ["soldiers"] = new("i soldati", "sòl-giar"),
        ["enemy"] = new("il nemico", "è-ne-mi"),
        ["enemies"] = new("i nemici", "è-ne-mi"),
        ["keys"] = new("le chiavi", "chì"),
        ["documents"] = new("i documenti", "dò-kiu-ment"),
        ["letters"] = new("le lettere", "lè-ter"),
        ["notes"] = new("i biglietti", "nòut"),
        ["files"] = new("i file", "fàil"),
        ["crates"] = new("le casse", "krèit"),
        ["weapons"] = new("le armi", "uè-pon"),
        ["supplies"] = new("le provviste", "sa-plài"),
        ["boss"] = new("il capo", "boss"),
        ["merchant"] = new("il mercante", "mèr-cant"),
        ["sniper"] = new("il cecchino", "snài-per"),
        ["trap"] = new("la trappola", "trèp"),
        ["alarm"] = new("l'allarme", "a-làrm"),
        ["timer"] = new("il timer", "tài-mer"),
        ["bridge"] = new("il ponte", "brìg", true),
        ["tunnel"] = new("il tunnel", "tà-nel", true),
        ["cave"] = new("la grotta", "kèiv", true),
        ["forest"] = new("la foresta", "fò-rest", true),
        ["village"] = new("il villaggio", "vì-legh", true),
        ["city"] = new("la città", "sì-ti", true),
        ["town"] = new("la città", "tàun", true),
        ["building"] = new("l'edificio", "bìl-ding", true),
        ["warehouse"] = new("il magazzino", "uèr-haus", true),
        ["factory"] = new("la fabbrica", "fàc-to-ri", true),
        ["lab"] = new("il laboratorio", "làb", true),
        ["laboratory"] = new("il laboratorio", "la-bò-ra-to-ri", true),
        ["office"] = new("l'ufficio", "ò-fis", true),
        ["room"] = new("la stanza", "rùm", true),
        ["floor"] = new("il piano", "flòr", true),
        ["stairs"] = new("le scale", "stèrs", true),
        ["roof"] = new("il tetto", "rùf", true),
        ["rooftop"] = new("il tetto", "rùf-top", true),
        ["basement"] = new("il seminterrato", "bèis-ment", true),
        ["garage"] = new("il garage", "ga-ràge", true),
        ["camp"] = new("l'accampamento", "kèmp", true),
        ["base"] = new("la base", "bèis", true),
        ["tower"] = new("la torre", "tàu-er", true),
        ["lighthouse"] = new("il faro", "làit-haus", true),
        ["harbor"] = new("il porto", "hàr-bor", true),
        ["port"] = new("il porto", "port", true),
        ["island"] = new("l'isola", "ài-land", true),
        ["mountain"] = new("la montagna", "màun-ten", true),
        ["river"] = new("il fiume", "rì-ver", true),
        ["road"] = new("la strada", "ròud", true),
        ["street"] = new("la strada", "strìt", true),
        ["market"] = new("il mercato", "màr-ket", true),
        ["church"] = new("la chiesa", "ciòrc", true),
        ["hospital"] = new("l'ospedale", "hòs-pi-tal", true),
        ["school"] = new("la scuola", "skùl", true),
        ["prison"] = new("la prigione", "prì-son", true),
        ["castle"] = new("il castello", "kà-sel", true),
        ["temple"] = new("il tempio", "tèm-pel", true),
        ["ruins"] = new("le rovine", "rù-ins", true),
        ["amulet"] = new("l'amuleto", "àm-iu-let"),
        ["medallion"] = new("il medaglione", "me-dà-lion"),
        ["ring"] = new("l'anello", "ring"),
        ["necklace"] = new("la collana", "nèc-les"),
        ["sword"] = new("la spada", "sòrd"),
        ["knife"] = new("il coltello", "nàif"),
        ["axe"] = new("l'ascia", "èks"),
        ["bow"] = new("l'arco", "bòu"),
        ["arrow"] = new("la freccia", "à-rou"),
        ["potion"] = new("la pozione", "pòu-scion"),
        ["elixir"] = new("l'elisir", "e-lìxir"),
        ["scroll"] = new("la pergamena", "scròul"),
        ["spell"] = new("l'incantesimo", "spèl"),
        ["shrine"] = new("il santuario", "scràin"),
        ["portal"] = new("il portale", "pòr-tal"),
        ["altar"] = new("l'altare", "àl-tar"),
        ["tomb"] = new("la tomba", "tùm"),
        ["grave"] = new("la tomba", "grèiv"),
        ["dungeon"] = new("il sotterraneo", "dàn-gion", true),
        ["ladder"] = new("la scala", "là-der"),
        ["elevator"] = new("l'ascensore", "è-li-vèi-tor"),
        ["console"] = new("la console", "kòn-sol"),
        ["scanner"] = new("lo scanner", "skà-ner"),
        ["keypad"] = new("il tastierino", "kì-pad"),
        ["lock"] = new("la serratura", "loc"),
        ["mirror"] = new("lo specchio", "mì-ror"),
        ["statue"] = new("la statua", "stà-tiu"),
        ["barrel"] = new("il barile", "bà-rel"),
        ["bucket"] = new("il secchio", "bà-ket")
    };

    /// <summary>Espressioni composte frequenti, tradotte come un unico oggetto.</summary>
    private static readonly Dictionary<string, string> Compounds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["control panel"] = "il pannello di controllo",
        ["control room"] = "la sala di controllo",
        ["security pass"] = "il permesso di sicurezza",
        ["security card"] = "la tessera di sicurezza",
        ["power generator"] = "il generatore di corrente",
        ["med kit"] = "la cassetta di pronto soccorso",
        ["safe code"] = "il codice della cassaforte",
        ["main gate"] = "il cancello principale",
        ["front door"] = "la porta principale",
        ["back door"] = "la porta sul retro",
        ["radio tower"] = "la torre radio",
        ["engine room"] = "la sala macchine",
        ["escape route"] = "la via di fuga",
        ["supply drop"] = "il rifornimento"
    };

    /// <summary>Parole astratte e verbi utili per la spiegazione di una parola.</summary>
    private static readonly Dictionary<string, WordEntry> ExtraWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mission"] = new("missione", "mì-scion", Verb: true),
        ["objective"] = new("obiettivo", "ob-gèc-tiv", Verb: true),
        ["target"] = new("bersaglio", "tàr-ghit", Verb: true),
        ["quest"] = new("missione", "kuèst", Verb: true),
        ["danger"] = new("pericolo", "dèin-giar", Verb: true),
        ["hostile"] = new("ostile", "hò-stail", Verb: true),
        ["locked"] = new("bloccato", "lòct", Verb: true),
        ["open"] = new("aprire", "òupen", Verb: true),
        ["follow"] = new("seguire", "fò-lou", Verb: true),
        ["escape"] = new("fuga", "e-scèip", Verb: true),
        ["rescue"] = new("salvataggio", "rè-skiu", Verb: true),
        ["save"] = new("salvare", "sèiv", Verb: true),
        ["load"] = new("caricare", "lòud", Verb: true),
        ["inventory"] = new("inventario", "in-vèn-to-ri", Verb: true),
        ["power"] = new("corrente", "pàu-er", Verb: true),
        ["supply"] = new("provviste", "sa-plài", Verb: true),
        ["signal"] = new("segnale", "sìg-nal", Verb: true),
        ["warning"] = new("avvertimento", "uòr-ning", Verb: true),
        ["treasure"] = new("tesoro", "trè-scion", Verb: true)
    };

    private readonly object _gate = new();
    private readonly Dictionary<string, string> _lastSignature = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastAdviceAt = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Restituisce un consiglio oppure null quando il testo non basta o il
    /// consiglio sarebbe identico a quello appena mostrato.
    /// </summary>
    public GameAdvice? Analyze(string source, string translated, string? gameName, string regionId)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(translated)) return null;

        var text = Normalize(source);
        if (WordRegex.Matches(text).Count < 2) return null;
        if (IgnoredPatterns.Any(pattern => pattern.IsMatch(text))) return null;

        var sentences = SentenceSplit.Split(text)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToArray();
        if (sentences.Length == 0) return null;

        ActionRule? rule = null;
        Match? actionMatch = null;
        var actionSentence = sentences[0];
        foreach (var sentence in sentences)
        {
            foreach (var candidate in ActionRules)
            {
                var match = candidate.Pattern.Match(sentence);
                if (!match.Success) continue;

                // La prima azione trovata fa da riserva; si preferisce però quella
                // che indica davvero un oggetto o un luogo, così «Press E to pick
                // up the amulet» parla dell'amuleto e non del solo tasto premuto.
                if (rule is null)
                {
                    rule = candidate;
                    actionMatch = match;
                    actionSentence = sentence;
                }

                if (!HasUsefulTarget(sentence, match)) continue;
                rule = candidate;
                actionMatch = match;
                actionSentence = sentence;
                break;
            }
            if (rule is not null && actionMatch is not null && HasUsefulTarget(actionSentence, actionMatch)) break;
        }

        var extracted = actionMatch is null ? null : ExtractAfter(actionSentence, actionMatch);
        var objectWord = FindItem(actionSentence, place: false);
        var placeWord = FindItem(actionSentence, place: true);
        var placeMatch = PlaceRegex.Match(actionSentence);
        var regexPlace = placeMatch.Success ? TrimClause(placeMatch.Groups["place"].Value) : null;

        string? objectText;
        string? placeText;
        if (rule?.MoveTo == true)
        {
            objectText = objectWord?.Word;
            placeText = extracted ?? regexPlace ?? placeWord?.Word;
        }
        else
        {
            objectText = extracted ?? objectWord?.Word;
            placeText = regexPlace ?? placeWord?.Word;
        }

        var objectIt = objectText is null ? null : TranslatePhrase(objectText);
        var placeIt = placeText is null ? null : TranslatePhrase(placeText);
        var wordHit = (objectText is null ? null : FindItem(objectText, place: false))
                      ?? objectWord
                      ?? FindBestWord(actionSentence);

        var game = CleanGameName(gameName);
        var confident = rule is not null && (objectText is not null || placeText is not null);
        var danger = DangerRegex.IsMatch(text);
        var parts = new List<string>();

        if (rule is not null)
        {
            var target = rule.MoveTo ? (placeIt ?? objectIt) : (objectIt ?? placeIt);
            parts.Add(target is null
                ? Start(game, $"l'obiettivo probabile è {rule.Infinitive}.")
                : Start(game, $"l'obiettivo probabile è {rule.Infinitive} {target}."));
        }
        else if (objectIt is not null)
        {
            parts.Add(Start(game, $"non sono sicuro dell'obiettivo, ma il sottotitolo parla {Di(objectIt)}."));
        }
        else if (placeIt is not null)
        {
            parts.Add(Start(game, $"non sono sicuro dell'obiettivo, ma il sottotitolo indica {placeIt}."));
        }
        else
        {
            confident = false;
            parts.Add(Start(game, "non riesco a capire con certezza l'obiettivo da questo sottotitolo."));
        }

        if (rule is not null)
        {
            if (rule.MoveTo)
            {
                if (placeIt is not null) parts.Add($"Vai verso {placeIt} e controlla bene la zona.");
                else if (objectIt is not null) parts.Add($"{rule.Imperative} {objectIt}.");
            }
            else if (objectIt is not null && placeIt is not null) parts.Add($"{rule.Imperative} {objectIt} vicino {A(placeIt)}.");
            else if (objectIt is not null) parts.Add($"{rule.Imperative} {objectIt}.");
            else if (placeIt is not null) parts.Add($"Vai verso {placeIt}.");
            else parts.Add($"Il prossimo passo è {rule.Infinitive}.");
        }
        else if (danger)
        {
            parts.Add(placeIt is not null
                ? $"Attenzione: la zona è sorvegliata, avanza con cautela verso {placeIt}."
                : "Attenzione: ci sono nemici o pericoli, resta al riparo e non farti vedere.");
        }
        else if (objectIt is not null && placeIt is not null)
        {
            parts.Add($"Nel frattempo controlla {placeIt} e cerca {objectIt}.");
        }
        else if (objectIt is not null)
        {
            parts.Add($"Nel frattempo cerca {objectIt} e guardati intorno.");
        }
        else if (placeIt is not null)
        {
            parts.Add($"Nel frattempo controlla {placeIt}.");
        }

        if (parts.Count < 3 && wordHit is not null)
        {
            var word = wordHit.Value.Word.ToLowerInvariant();
            var meaning = StripArticle(wordHit.Value.Entry.Italian);
            parts.Add($"La parola «{word}» significa «{meaning}» e si pronuncia circa «{wordHit.Value.Entry.Pronunciation}».");
        }

        var signature = string.Join("|",
            (game ?? "-").ToLowerInvariant(),
            rule?.Infinitive ?? "-",
            Key(objectText),
            Key(placeText));
        var regionKey = regionId ?? string.Empty;

        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (_lastAdviceAt.TryGetValue(regionKey, out var previousAt))
            {
                var elapsed = (now - previousAt).TotalMilliseconds;
                if (elapsed < 1200) return null;

                // Lo stesso consiglio non viene ripetuto subito; dopo 20 secondi
                // può tornare utile, ad esempio per un obiettivo fisso a schermo.
                if (elapsed < 20000 &&
                    _lastSignature.TryGetValue(regionKey, out var previousSignature) &&
                    string.Equals(previousSignature, signature, StringComparison.Ordinal))
                {
                    return null;
                }
            }

            _lastSignature[regionKey] = signature;
            _lastAdviceAt[regionKey] = now;
        }

        return new GameAdvice(string.Join(" ", parts), signature, game, confident);
    }

    /// <summary>
    /// Indica se l'azione individuata è seguita da un oggetto o un luogo: serve
    /// a preferire «pick up the amulet» a un «press» che non spiega nulla.
    /// </summary>
    private static bool HasUsefulTarget(string sentence, Match action)
    {
        var extracted = ExtractAfter(sentence, action);
        return extracted is not null && WordRegex.IsMatch(extracted);
    }

    private static string? ExtractAfter(string sentence, Match action)
    {
        var start = action.Index + action.Length;
        if (start >= sentence.Length) return null;
        var rest = sentence[start..].TrimStart(' ', ',', ';', ':', '-');
        var cut = Regex.Match(rest,
            @"\b(?:to|at|in|into|inside|near|from|with|for|before|after|when|if|and|or|but|then|because)\b",
            RegexOptions.IgnoreCase);
        if (cut.Success) rest = rest[..cut.Index];
        rest = rest.Trim(' ', '.', '!', '?', ',', ';', ':', '"', '\'', '…');
        if (rest.Length == 0) return null;
        if (rest.Length > 48) rest = rest[..48].TrimEnd();
        return rest;
    }

    private static string? TrimClause(string value)
    {
        var text = value.Trim();
        var cut = Regex.Match(text,
            @"\b(?:and|or|but|when|if|because|then|to|at|in|on|for|with)\b",
            RegexOptions.IgnoreCase);
        if (cut.Success) text = text[..cut.Index];
        text = text.Trim(' ', '.', '!', '?', ',', ';', ':', '"', '\'', '…');
        if (text.Length == 0) return null;
        if (text.Length > 40) text = text[..40].TrimEnd();
        return text;
    }

    private static string? TranslatePhrase(string phrase)
    {
        var lower = " " + Normalize(phrase).ToLowerInvariant() + " ";
        foreach (var compound in Compounds)
        {
            if (lower.Contains(" " + compound.Key + " ", StringComparison.Ordinal))
                return compound.Value;
        }

        var words = WordRegex.Matches(phrase)
            .Select(m => m.Value)
            .Where(w => !Fillers.Contains(w))
            .ToList();
        if (words.Count == 0) return null;

        if (words.Count == 1 && Nouns.TryGetValue(words[0], out var noun))
            return noun.Italian;

        return $"«{phrase.Trim()}»";
    }

    private static (string Word, WordEntry Entry)? FindItem(string sentence, bool place)
    {
        (string Word, WordEntry Entry)? best = null;
        foreach (Match match in WordRegex.Matches(sentence))
        {
            if (!Nouns.TryGetValue(match.Value, out var entry)) continue;
            if (entry.Place != place || entry.Verb) continue;
            if (best is null || match.Value.Length > best.Value.Word.Length)
                best = (match.Value, entry);
        }
        return best;
    }

    private static (string Word, WordEntry Entry)? FindBestWord(string sentence)
    {
        (string Word, WordEntry Entry)? best = null;
        var bestRank = -1;
        foreach (Match match in WordRegex.Matches(sentence))
        {
            if (!TryGetWord(match.Value, out var entry)) continue;
            var rank = Nouns.ContainsKey(match.Value) ? 1 : 0;
            if (best is null || rank > bestRank ||
                (rank == bestRank && match.Value.Length > best.Value.Word.Length))
            {
                best = (match.Value, entry);
                bestRank = rank;
            }
        }
        return best;
    }

    private static bool TryGetWord(string word, out WordEntry entry)
    {
        if (Nouns.TryGetValue(word, out entry!)) return true;
        if (ExtraWords.TryGetValue(word, out entry!)) return true;
        entry = null!;
        return false;
    }

    private static string Di(string noun)
        => Contract(noun, "di", "del", "della", "dello", "dell'", "dei", "degli", "delle");

    private static string A(string noun)
        => Contract(noun, "a", "al", "alla", "allo", "all'", "ai", "agli", "alle");

    private static string Contract(
        string noun,
        string plain,
        string masculine,
        string feminine,
        string lo,
        string elision,
        string pluralMasculine,
        string pluralGli,
        string pluralFeminine)
    {
        var text = noun.Trim();
        if (text.StartsWith("l'", StringComparison.OrdinalIgnoreCase))
            return elision + text[2..];
        if (text.StartsWith("il ", StringComparison.OrdinalIgnoreCase))
            return masculine + " " + text[3..];
        if (text.StartsWith("la ", StringComparison.OrdinalIgnoreCase))
            return feminine + " " + text[3..];
        if (text.StartsWith("lo ", StringComparison.OrdinalIgnoreCase))
            return lo + " " + text[3..];
        if (text.StartsWith("i ", StringComparison.OrdinalIgnoreCase))
            return pluralMasculine + " " + text[2..];
        if (text.StartsWith("gli ", StringComparison.OrdinalIgnoreCase))
            return pluralGli + " " + text[4..];
        if (text.StartsWith("le ", StringComparison.OrdinalIgnoreCase))
            return pluralFeminine + " " + text[3..];
        return plain + " " + text;
    }

    private static string StripArticle(string value)
    {
        var text = value.Trim();
        foreach (var article in new[] { "l'", "il ", "lo ", "la ", "i ", "gli ", "le " })
        {
            if (text.StartsWith(article, StringComparison.OrdinalIgnoreCase))
                return text[article.Length..].Trim();
        }
        return text;
    }

    private static string Key(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "-";
        var chars = value.Where(char.IsLetterOrDigit).ToArray();
        return new string(chars).ToLowerInvariant();
    }

    private static string Start(string? game, string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (game is not null) return $"In {game}, {text}";
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string? CleanGameName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var name = raw.Trim();
        name = Regex.Replace(name, @"\s*[-–—]\s*(?:GameTranslatorIT|GameTranslator IT).*$", string.Empty,
            RegexOptions.IgnoreCase);
        name = name.Replace("™", string.Empty).Replace("®", string.Empty).Replace("©", string.Empty).Trim();
        if (name.Length > 42) name = name[..42].TrimEnd(' ', '-', ':', '.');
        return name.Length >= 2 ? name : null;
    }

    private static string Normalize(string text)
        => Regex.Replace(text.Replace('\u00A0', ' ').Replace('\u2019', '\''), @"\s+", " ").Trim();
}
