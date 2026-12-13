using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameTranslatorIT.Core.Models;

/// <summary>
/// Impostazioni persistenti dell'applicazione. Serializzate in JSON nella cartella AppData.
/// </summary>
public sealed class AppSettings
{
    public AppSettings()
    {
        EnsureCaptureRegions();
    }

    public string SourceLanguage { get; set; } = "en-US";
    public string TargetLanguage { get; set; } = "it-IT";

    /// <summary>
    /// Lingua del riconoscitore OCR di Windows. Vuota = usa SourceLanguage, per
    /// compatibilitÃ  con le impostazioni salvate prima del rilevamento automatico.
    /// </summary>
    public string OcrLanguage { get; set; } = string.Empty;

    /// <summary>
    /// Consente il fallback online solo per le lingue senza modello Argos locale.
    /// Disattivato di default: la traduzione resta completamente locale.
    /// </summary>
    public bool AllowOnlineFallbackForMissingLanguages { get; set; }

    /// <summary>Rileva la lingua dal testo letto invece di imporla (source=auto).</summary>
    [JsonIgnore]
    public bool AutoDetectSourceLanguage
    {
        get => string.Equals(SourceLanguage, "auto", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value) SourceLanguage = "auto";
            else if (string.Equals(SourceLanguage, "auto", StringComparison.OrdinalIgnoreCase))
                SourceLanguage = string.IsNullOrWhiteSpace(OcrLanguage) ? "en-US" : OcrLanguage;
        }
    }

    public CaptureMode CaptureMode { get; set; } = CaptureMode.FullScreen;

    /// <summary>
    /// Sorgente scelta nella UI: schermo, finestra di gioco o riquadri.
    /// Ãˆ calcolata da CaptureMode + UseCaptureRegions e non viene serializzata.
    /// </summary>
    [JsonIgnore]
    public CaptureSourceKind SelectedCaptureSource
    {
        get => UseCaptureRegions
            ? CaptureSourceKind.Selection
            : CaptureMode == CaptureMode.GameWindow
                ? CaptureSourceKind.GameWindow
                : CaptureSourceKind.Screen;
        set
        {
            switch (value)
            {
                case CaptureSourceKind.Screen:
                    UseCaptureRegions = false;
                    CaptureMode = CaptureMode.FullScreen;
                    break;
                case CaptureSourceKind.GameWindow:
                    UseCaptureRegions = false;
                    CaptureMode = CaptureMode.GameWindow;
                    break;
                case CaptureSourceKind.Selection:
                    UseCaptureRegions = true;
                    if (CaptureMode != CaptureMode.GameWindow)
                        CaptureMode = CaptureMode.FullScreen;
                    break;
            }
        }
    }

    public int SelectedMonitorIndex { get; set; }

    /// <summary>Identificativi stabili della finestra di gioco. Il titolo resta solo come etichetta.</summary>
    public long SelectedWindowHandle { get; set; }
    public int SelectedWindowPid { get; set; }
    public string? SelectedWindowTitle { get; set; }

    /// <summary>Rileva automaticamente la finestra in primo piano quando non c'Ã¨ una scelta salvata.</summary>
    public bool AutoDetectGameWindow { get; set; } = true;

    public int SubtitleFontSize { get; set; } = 28;
    public string TextColor { get; set; } = "#FFFFFFFF";
    public string BackgroundColor { get; set; } = "#CC000000";
    public double BackgroundOpacity { get; set; } = 0.75;
    public OverlayPosition OverlayPosition { get; set; } = OverlayPosition.SopraSottotitolo;
    public bool ShowOriginalAndTranslation { get; set; }

    /// <summary>Geometria salvata quando l'overlay Ã¨ in posizione personalizzata.</summary>
    public double OverlayLeft { get; set; } = 996;
    public double OverlayTop { get; set; } = 24;
    public double OverlayWidth { get; set; } = 900;
    public double OverlayHeight { get; set; } = 180;

    public int UpdateIntervalMs { get; set; } = 250;
    public int OcrSensitivity { get; set; } = 70;
    public int OcrUpscalePercent { get; set; } = 200;

    /// <summary>
    /// Se true usa l'area sottotitoli definita manualmente invece di quella automatica.
    /// </summary>
    public bool UseManualSubtitleRegion { get; set; }
    public double ManualRegionLeft { get; set; }
    public double ManualRegionTop { get; set; } = 0.68;
    public double ManualRegionWidth { get; set; } = 1;
    public double ManualRegionHeight { get; set; } = 0.30;

    /// <summary>Usa i riquadri selezionati invece dell'unica area sottotitoli.</summary>
    public bool UseCaptureRegions { get; set; } = true;

    /// <summary>Numero di riquadri selezionabili (4 predefiniti, 6, o numero personalizzato).</summary>
    public int RegionCount { get; set; } = 4;

    /// <summary>Abilita i tasti rapidi globali per selezione e muto dei riquadri.</summary>
    public bool HotkeysEnabled { get; set; } = true;

    /// <summary>Mostra il pannello di controllo rapido all'avvio dell'app.</summary>
    public bool QuickControlAlwaysVisible { get; set; }

    /// <summary>Riquadri di lettura. Vengono creati automaticamente se mancanti.</summary>
    public ObservableCollection<CaptureRegionConfig> CaptureRegions { get; set; } = new();

    /// <summary>Lettura a voce alta dei sottotitoli tradotti.</summary>
    public bool VoiceEnabled { get; set; } = true;

    /// <summary>Volume della voce tradotta (0-100).</summary>
    public int VoiceVolume { get; set; } = 80;

    /// <summary>VelocitÃ  della voce tradotta (50-200%).</summary>
    public int VoiceRate { get; set; } = 100;

    /// <summary>Preset velocita voce (VerySlow/Slow/Normal/Fast/VeryFast/Custom).</summary>
    public string VoiceSpeedPreset { get; set; } = "Normal";

    /// <summary>Tono voce (-50..+50, 0 = normale) se supportato dal motore.</summary>
    public int VoicePitch { get; set; } = 0;

    /// <summary>Stile voce richiesto (Natural/Calm/Energetic/Clear/Default) se supportato.</summary>
    public string VoiceStyle { get; set; } = "Default";

    /// <summary>
    /// Mostra un consiglio breve legato al gioco e alla situazione attuale,
    /// oltre alla traduzione. La generazione avviene dopo la traduzione.
    /// </summary>
    public bool GameAdviceEnabled { get; set; } = true;

    /// <summary>Legge ad alta voce anche il consiglio, dopo la traduzione.</summary>
    public bool SpeakGameAdvice { get; set; }

    /// <summary>Volume di sistema Windows mostrato e modificato dall'app (0-100).</summary>
    public int SystemVolume { get; set; } = 80;

    /// <summary>Volume del microfono/ingresso audio selezionato (0-100).</summary>
    public int MicrophoneVolume { get; set; } = 100;

    /// <summary>ID del dispositivo audio di uscita scelto (null = predefinito di Windows).</summary>
    public string? AudioOutputDeviceId { get; set; }

    /// <summary>ID del dispositivo di ingresso (microfono) scelto, se presente.</summary>
    public string? AudioInputDeviceId { get; set; }

    /// <summary>Riproduzione della voce su tutte le uscite audio attive.</summary>
    public bool PlayOnAllAudioDevices { get; set; }

    /// <summary>Nome della voce Windows usata per la sintesi (null = prima voce italiana).</summary>
    public string? TtsVoiceName { get; set; }

    /// <summary>Mostra solo le uscite audio attive nell'elenco, cosÃ¬ la scelta Ã¨ immediata.</summary>
    public bool ShowOnlyActiveAudioDevices { get; set; } = true;

    /// <summary>Uscita che l'utente ha chiesto di collegare: viene selezionata automaticamente quando diventa attiva.</summary>
    public string? PendingAudioDeviceName { get; set; }

    public TranslationProviderKind TranslationProvider { get; set; } = TranslationProviderKind.LocalLibreTranslate;
    public string LocalTranslateBaseUrl { get; set; } = "http://127.0.0.1:5000";
    public int TranslationTimeoutMs { get; set; } = 4000;

    /// <summary>
    /// Se true, l'app mostra un avviso quando rileva la modalitÃ  schermo intero esclusivo.
    /// </summary>
    public bool WarnOnExclusiveFullscreen { get; set; } = true;

    /// <summary>
    /// ModalitÃ  di fallback quando l'overlay non puÃ² essere mostrato sopra il gioco.
    /// </summary>
    public OverlayFallback OverlayFallback { get; set; } = OverlayFallback.MonitorSecondario;

    public string GlossaryPath { get; set; } = string.Empty;

    /// <summary>Controlla GitHub Releases all'avvio dell'app.</summary>
    public bool CheckForUpdatesOnStartup { get; set; } = true;

    /// <summary>Intervallo del controllo periodico degli aggiornamenti, in ore (1-168).</summary>
    public int UpdateCheckIntervalHours { get; set; } = 6;

    /// <summary>Ultimo controllo versione eseguito con successo.</summary>
    public DateTime? LastUpdateCheckUtc { get; set; }

    /// <summary>Versione che l'utente ha scelto di ignorare.</summary>
    public string? SkippedVersion { get; set; }

    /// <summary>
    /// Token GitHub personale inserito dall'utente per leggere release di repository privati.
    /// Resta solo nel profilo Windows dell'utente: non Ã¨ mai incluso negli asset pubblicati.
    /// La variabile di ambiente GITHUB_TOKEN, se impostata, ha la prioritÃ .
    /// </summary>
    public string GitHubToken { get; set; } = string.Empty;

    /// <summary>
    /// Ultimo nome utente inserito nel modulo di assistenza. Non Ã¨ un account e
    /// non autentica nulla: serve solo a precompilare il campo richiesto.
    /// </summary>
    public string SupportUserName { get; set; } = string.Empty;

    /// <summary>
    /// URL di un server assistenza condiviso (es. https://assistenza.example.it).
    /// Vuoto = la Chat Assistenza usa il servizio locale e i file .gtiticket.
    /// PuÃ² essere sovrascritto dalla variabile GTIT_SUPPORT_SERVER.
    /// </summary>
    public string SupportServerUrl { get; set; } = string.Empty;

    /// <summary>
    /// URL HTTPS di un manifest di aggiornamento alternativo. Vuoto = viene cercato
    /// tra gli asset della release GitHub, esattamente come i pacchetti giÃ  pubblicati.
    /// PuÃ² essere sovrascritto dalla variabile GITUPDATER_MANIFEST_URL.
    /// </summary>
    public string UpdateManifestUrl { get; set; } = string.Empty;

    /// <summary>
    /// Percorso facoltativo dell'interprete Python usato per installare i modelli
    /// Argos. Vuoto = runtime portable, poi venv di GameTranslator IT, poi PATH.
    /// </summary>
    public string LanguageInstallPythonPath { get; set; } = string.Empty;

    /// <summary>
    /// Cartella Argos personalizzata. Vuoto = cartella portable quando presente,
    /// altrimenti la cartella predefinita della libreria Argos Translate.
    /// </summary>
    public string ArgosPackagesDirectory { get; set; } = string.Empty;

    /// <summary>Non serializzato: avviso mostrato se settings.json non era leggibile.</summary>
    [JsonIgnore]
    public string? LoadWarning { get; set; }

    private static readonly JsonSerializerOptions CloneOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Copia completa usata dalla finestra impostazioni per rendere "Annulla" effettivo.</summary>
    public AppSettings Clone()
    {
        var json = JsonSerializer.Serialize(this, CloneOptions);
        return JsonSerializer.Deserialize<AppSettings>(json, CloneOptions)
            ?? throw new InvalidOperationException("Copia delle impostazioni non riuscita.");
    }

    /// <summary>
    /// Copia tutti i valori in questa istanza, preservando i riferimenti usati
    /// da pipeline, overlay e binding della UI.
    /// </summary>
    public void CopyFrom(AppSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);

        foreach (var property in typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0) continue;
            if (property.Name == nameof(CaptureRegions)) continue;
            if (property.Name == nameof(SelectedCaptureSource)) continue;
            property.SetValue(this, property.GetValue(source));
        }

        CaptureRegions ??= new ObservableCollection<CaptureRegionConfig>();
        CaptureRegions.Clear();
        foreach (var region in source.CaptureRegions)
            CaptureRegions.Add(region);
        EnsureCaptureRegions();
    }

    /// <summary>
    /// Allinea la lista dei riquadri al numero richiesto, preservando quelli esistenti.
    /// Da chiamare dopo il caricamento e ogni volta che il conteggio cambia.
    /// </summary>
    public void EnsureCaptureRegions()
    {
        RegionCount = Math.Clamp(RegionCount, 0, 12);
        CaptureRegions ??= new ObservableCollection<CaptureRegionConfig>();

        // ID duplicati o vuoti farebbero collidere pipeline, overlay e hotkey:
        // vengono corretti una volta, senza toccare coordinate o stato dell'utente.
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var region in CaptureRegions)
        {
            if (string.IsNullOrWhiteSpace(region.Id) || !ids.Add(region.Id))
                region.Id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(region.Name))
                region.Name = "Riquadro";
        }

        while (CaptureRegions.Count < RegionCount)
            CaptureRegions.Add(CaptureRegionConfig.CreateDefault(CaptureRegions.Count));

        while (CaptureRegions.Count > RegionCount)
            CaptureRegions.RemoveAt(CaptureRegions.Count - 1);
    }
}

public enum CaptureMode
{
    FullScreen,
    GameWindow
}

/// <summary>
/// Scelta mostrata nella UI: schermo, finestra di gioco o riquadri selezionati.
/// Ãˆ una vista su CaptureMode + UseCaptureRegions, non un valore persistito.
/// </summary>
public enum CaptureSourceKind
{
    Screen,
    GameWindow,
    Selection
}

public enum OverlayPosition
{
    SopraSottotitolo,
    InAltoASinistra,
    InAltoADestra,
    InBassoASinistra,
    InBassoADestra,
    Personalizzata
}

public enum OverlayFallback
{
    SoloAvviso,
    MonitorSecondario,

    // Valori storici conservati per compatibilitÃ  con impostazioni giÃ  salvate:
    //SecondaryMonitorAndVoice usa il monitor secondario e la voce; SoloVoce usa la voce.
    SecondaryMonitorAndVoice,
    SoloVoce
}

public enum TranslationProviderKind
{
    LocalLibreTranslate
}
