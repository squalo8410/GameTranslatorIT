using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using GameTranslatorIT.App.Commands;
using GameTranslatorIT.App.Services;
using Windows.Devices.Enumeration;
using GameTranslatorIT.App.Views;
using GameTranslatorIT.Capture;
using GameTranslatorIT.Core.Models;
using GameTranslatorIT.Core.Services;
using GameTranslatorIT.Overlay;
using GameTranslatorIT.Translation;
using GameTranslatorIT.Tts;

namespace GameTranslatorIT.App.ViewModels;

internal sealed record SpeechQueueItem(string Text, string? RegionId, bool AllowRepeat);

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly ItalianSpeechService _speech = new();
    private readonly SystemVolumeController _systemVolumeController = new();
    private DeviceInformation? _speechOutputDevice;
    private readonly OverlayWindow _overlay;

    private TranslationPipeline? _pipeline;
    private ITranslationProvider _provider;
    private AvailableLanguages? _lastAvailableLanguages;
    private string _languageHint = "Lingue in caricamento…";
    private DispatcherTimer? _languageRefreshTimer;
    private bool _languageRefreshRunning;
    private bool _autoStartAttempted;
    private bool _staleTranslationProcessesCleaned;
    private string? _lastProbeBaseUrl;
    private string? _lastLanguageSignature;
    private bool _isRefreshingLanguageOptions;
    private bool _suppressCaptureModeAutoSwitch;
    private bool _refreshingDevices;
    private bool _isRunning;
    private bool _forceVoice;
    private bool _disposed;
    private int _systemVolume;
    private int _microphoneVolume;
    private AudioOutputDevice? _selectedAudioOutputDevice;
    private AudioOutputDevice? _chosenAudioOutputDevice;
    private WindowInfo? _selectedGameWindow;
    private bool _suppressGameWindowApply;
    private IReadOnlyList<AudioInputDevice> _audioInputDevices = Array.Empty<AudioInputDevice>();
    private Process? _translationProcess;
    private DispatcherTimer? _deviceRefreshTimer;
    private bool _suppressAudioDeviceApply;
    private bool _suppressChosenApply;
    private readonly Dictionary<string, Queue<string>> _pendingSpeech = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _lastSpokenByRegion = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _speechHistoryGate = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<SpeechQueueItem> _speechQueue = new();
    private readonly SemaphoreSlim _speechSignal = new(0);
    private CancellationTokenSource? _speechCts;
    private Task? _speechWorker;
    private readonly ItalianSpeechService _previewSpeech = new();
    private CancellationTokenSource? _previewCts;
    private bool _isPreviewSpeaking;
    private string? _speakingRegionId;
    private string? _lastSpokenRegionId;
    private string? _lastSpokenText;
    private readonly GameAdviceService _adviceService = new();
    private readonly object _adviceGate = new();
    private (string Source, string Translated, string RegionId, string RegionName, bool Muted, string? GameName)? _pendingAdvice;
    private bool _adviceWorkerRunning;
    private GlobalHotkeyService? _hotkeys;
    private IntPtr _hotkeyHwnd;
    private ControlPanelWindow? _controlPanel;
    private QuickControlWindow? _quickControl;
    private bool _systemMuted;
    private DispatcherTimer? _pendingDeviceTimer;
    private DispatcherTimer? _overlayPreviewTimer;
    private int _subtitleCount;
    private int _translationCount;
    private string _statusText = "Pronto";
    private string _lastSourceText = "—";
    private string _lastTranslatedText = "—";
    private string _lastAdviceText = "Nessun consiglio ancora.";
    private ComponentStatus _captureStatus = new(ComponentState.NonInizializzato, "Non avviato");
    private ComponentStatus _ocrStatus = new(ComponentState.NonInizializzato, "Non avviato");
    private ComponentStatus _translationStatus = new(ComponentState.NonInizializzato, "Non avviato");
    private ComponentStatus _voiceStatus = new(ComponentState.NonInizializzato, "Non inizializzato");
    private ComponentStatus _updateStatus = new(ComponentState.NonInizializzato, "Non verificato");
    private string _updateStatusText = $"Versione {UpdateService.CurrentVersion} — aggiornamenti non verificati";
    private readonly UpdateService _updateService = new();
    private System.Threading.Timer? _updateTimer;
    private UpdateWindow? _updateWindow;
    private bool _updateCheckRunning;
    private bool _updateApplyRunning;
    private bool _languageInstallRunning;
    private bool _runtimeRepairRunning;
    private bool _runtimeRepairAttempted;
    private IReadOnlyList<string> _languageInstallFailures = Array.Empty<string>();
    private string _languageInstallStatus = "Modelli locali non ancora verificati";

    public AppSettings Settings { get; }

    public ObservableCollection<MonitorInfo> Monitors { get; } = new();

    /// <summary>
    /// Monitor selezionato per la cattura. È una proprietà notificante (non un
    /// binding diretto a Settings) così l'elenco può essere aggiornato ogni pochi
    /// secondi senza perdere la selezione e senza rendere la tendina inutilizzabile.
    /// </summary>
    public int SelectedMonitorIndex
    {
        get => Settings.SelectedMonitorIndex;
        set
        {
            if (_refreshingDevices) return;
            if (value < 0 || value >= Monitors.Count) return;
            if (Settings.SelectedMonitorIndex == value) return;

            Settings.SelectedMonitorIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MonitorSummary));
            ApplyMonitorSelection();
        }
    }

    /// <summary>
    /// Riepilogo mostrato accanto al selettore: numero di monitor rilevati e
    /// quale monitor è selezionato (nome, ruolo e risoluzione).
    /// </summary>
    public string MonitorSummary
    {
        get
        {
            var count = Monitors.Count;
            if (count == 0) return "Nessun monitor rilevato";

            var index = Settings.SelectedMonitorIndex;
            var label = count == 1 ? "monitor rilevato" : "monitor rilevati";
            if (index < 0 || index >= count) return $"{count} {label} · selezione non valida";

            var selected = Monitors[index];
            var role = selected.IsPrimary ? "principale" : "secondario";
            return $"{count} {label} · selezionato: {selected.Name} ({role}, {selected.Bounds.Width}x{selected.Bounds.Height})";
        }
    }

    public ObservableCollection<WindowInfo> Windows { get; } = new();
    private ObservableCollection<LanguageOption> _sourceLanguageOptions = new();
    private ObservableCollection<LanguageOption> _targetLanguageOptions = new();

    /// <summary>
    /// La collection viene sostituita (non svuotata) quando si ricarica l'elenco:
    /// svuotarla farebbe scrivere null nel binding SelectedValue a due vie.
    /// </summary>
    public ObservableCollection<LanguageOption> SourceLanguageOptions
    {
        get => _sourceLanguageOptions;
        private set => SetField(ref _sourceLanguageOptions, value);
    }

    public ObservableCollection<LanguageOption> TargetLanguageOptions
    {
        get => _targetLanguageOptions;
        private set => SetField(ref _targetLanguageOptions, value);
    }
    public ObservableCollection<AudioOutputDevice> AudioOutputDevices { get; } = new();
    public ObservableCollection<AudioInputDevice> AudioInputDevices { get; } = new();
    public ObservableCollection<string> LogEntries { get; } = new();

    /// <summary>Voci installate in Windows selezionabili per la sintesi.</summary>
    public IReadOnlyList<SpeechVoice> SpeechVoices => ItalianSpeechService.GetInstalledVoices();

    public SpeechVoice? SelectedTtsVoice
    {
        get => SpeechVoices.FirstOrDefault(v =>
            string.Equals(v.Name, Settings.TtsVoiceName, StringComparison.OrdinalIgnoreCase));
        set
        {
            if (string.Equals(Settings.TtsVoiceName, value?.Name, StringComparison.OrdinalIgnoreCase)) return;
            Settings.TtsVoiceName = value?.Name;
            _speech.SetVoice(Settings.TtsVoiceName);
            _settingsService.Save(Settings);
            OnPropertyChanged();
            EvaluateVoiceStatus();
            AppendLog($"Voce TTS selezionata: {value?.DisplayName ?? "predefinita"}.");
        }
    }

    /// <summary>Riproduce la voce su tutte le uscite audio attive.</summary>
    public bool PlayOnAllAudioDevices
    {
        get => Settings.PlayOnAllAudioDevices;
        set
        {
            if (Settings.PlayOnAllAudioDevices == value) return;
            Settings.PlayOnAllAudioDevices = value;
            _speech.SetPlayOnAllDevices(value);
            _settingsService.Save(Settings);
            OnPropertyChanged();
            AppendLog(value
                ? "Voce riprodotta su tutte le uscite audio attive."
                : "Voce riprodotta solo sull'uscita selezionata.");
        }
    }

    /// <summary>Microfono selezionato, tra quelli realmente rilevati da Windows.</summary>
    public AudioInputDevice? SelectedAudioInputDevice
    {
        get => _audioInputDevices.FirstOrDefault(d =>
            string.Equals(d.Id, Settings.AudioInputDeviceId, StringComparison.OrdinalIgnoreCase));
        set
        {
            if (string.Equals(Settings.AudioInputDeviceId, value?.Id, StringComparison.OrdinalIgnoreCase)) return;
            Settings.AudioInputDeviceId = value?.Id;
            _settingsService.Save(Settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAudioInputDevice));
            OnPropertyChanged(nameof(MicrophoneVolumeTooltip));
            ReadMicrophoneVolume();
            AppendLog($"Dispositivo di ingresso selezionato: {value?.DisplayName ?? "predefinito di Windows"}.");
        }
    }

    /// <summary>Finestra di gioco selezionata in modo stabile (handle e PID).</summary>
    public WindowInfo? SelectedGameWindow
    {
        get => _selectedGameWindow;
        set
        {
            if (_suppressGameWindowApply || ReferenceEquals(_selectedGameWindow, value)) return;
            _selectedGameWindow = value;
            OnPropertyChanged();
            if (value is null)
            {
                Settings.SelectedWindowHandle = 0;
                Settings.SelectedWindowPid = 0;
                Settings.SelectedWindowTitle = null;
                _settingsService.Save(Settings);
                return;
            }

            Settings.SelectedWindowHandle = value.Handle.ToInt64();
            Settings.SelectedWindowPid = value.Pid;
            Settings.SelectedWindowTitle = value.Title;
            _settingsService.Save(Settings);
            SelectGameWindow();
            _pipeline?.UpdateTargets(Monitors.ToList(), Windows.ToList());
            AppendLog($"Finestra di gioco: {value.Title} ({value.ProcessName}, PID {value.Pid}).");
        }
    }

    /// <summary>Rileva automaticamente la finestra in primo piano come gioco.</summary>
    public bool AutoDetectGameWindow
    {
        get => Settings.AutoDetectGameWindow;
        set
        {
            if (Settings.AutoDetectGameWindow == value) return;
            Settings.AutoDetectGameWindow = value;
            OnPropertyChanged();
            _settingsService.Save(Settings);
            if (value) DetectGameWindow();
        }
    }

    /// <summary>Elenco mostrato, filtrato se l'utente vuole vedere solo le uscite attive.</summary>
    public IEnumerable<AudioOutputDevice> VisibleAudioOutputDevices => Settings.ShowOnlyActiveAudioDevices
        ? AudioOutputDevices.Where(device => device.IsActive)
        : AudioOutputDevices;

    /// <summary>Riquadri selezionati (la stessa collezione persistente delle impostazioni).</summary>
    public ObservableCollection<CaptureRegionConfig> Regions => Settings.CaptureRegions;

    public bool UseCaptureRegions
    {
        get => Settings.UseCaptureRegions;
        set
        {
            if (Settings.UseCaptureRegions == value) return;
            Settings.UseCaptureRegions = value;
            OnPropertyChanged(nameof(UseCaptureRegions));
            OnPropertyChanged(nameof(CaptureSource));
            OnPropertyChanged(nameof(RegionsSummary));
            SaveAndRestartIfRunning(value
                ? "Lettura a riquadri attivata."
                : "Lettura a riquadri disattivata: usata l'area sottotitoli unica.");
        }
    }

    /// <summary>
    /// Sorgente di cattura scelta nell'interfaccia: schermo, finestra di gioco
    /// oppure riquadri selezionati. Sono tre alternative mutuamente esclusive:
    /// schermo e finestra usano l'area sottotitoli automatica, la selezione usa
    /// i riquadri personalizzati sul monitor/finestra scelti come base.
    /// </summary>
    public CaptureSourceKind CaptureSource
    {
        get => Settings.UseCaptureRegions
            ? CaptureSourceKind.Selection
            : Settings.CaptureMode == CaptureMode.GameWindow
                ? CaptureSourceKind.GameWindow
                : CaptureSourceKind.Screen;
        set
        {
            if (CaptureSource == value) return;

            switch (value)
            {
                case CaptureSourceKind.Screen:
                    Settings.UseCaptureRegions = false;
                    Settings.CaptureMode = CaptureMode.FullScreen;
                    SaveAndRestartIfRunning("Cattura su schermo intero attivata.");
                    break;
                case CaptureSourceKind.GameWindow:
                    Settings.UseCaptureRegions = false;
                    Settings.CaptureMode = CaptureMode.GameWindow;
                    SaveAndRestartIfRunning("Cattura della finestra di gioco attivata.");
                    break;
                case CaptureSourceKind.Selection:
                    Settings.UseCaptureRegions = true;
                    if (Settings.CaptureMode != CaptureMode.GameWindow)
                        Settings.CaptureMode = CaptureMode.FullScreen;
                    SaveAndRestartIfRunning("Cattura con riquadri selezionati attivata.");
                    break;
            }

            OnPropertyChanged(nameof(CaptureSource));
            OnPropertyChanged(nameof(UseCaptureRegions));
            OnPropertyChanged(nameof(RegionsSummary));
            OnPropertyChanged(nameof(Settings));
        }
    }

    public int RegionCount
    {
        get => Settings.RegionCount;
        set
        {
            var clamped = Math.Clamp(value, 0, 12);
            if (Settings.RegionCount == clamped) return;
            Settings.RegionCount = clamped;
            Settings.EnsureCaptureRegions();
            OnPropertyChanged(nameof(RegionCount));
            OnPropertyChanged(nameof(Regions));
            SaveAndRestartIfRunning($"Numero di riquadri impostato: {clamped}.");
        }
    }

    public bool HotkeysEnabled
    {
        get => Settings.HotkeysEnabled;
        set
        {
            if (Settings.HotkeysEnabled == value) return;
            Settings.HotkeysEnabled = value;
            OnPropertyChanged(nameof(HotkeysEnabled));
            _settingsService.Save(Settings);
            RefreshHotkeys();
        }
    }

    public string RegionsSummary
    {
        get
        {
            var active = Settings.CaptureRegions.Count(r => r.Enabled);
            var muted = Settings.CaptureRegions.Count(r => r.Enabled && r.Muted);
            return $"{active} attivi · {muted} silenziati su {Settings.CaptureRegions.Count}";
        }
    }


    /// <summary>Avanzamento dell'installazione massiva dei modelli locali.</summary>
    public string LanguageInstallStatus => _languageInstallStatus;

    public string LanguageInstallCounts
    {
        get
        {
            var available = _lastAvailableLanguages;
            if (available is null)
                return "Conteggio lingue in caricamento…";
            var installed = LanguageCatalog.InstalledLocalDefinitions(available).Count;
            var missing = LanguageCatalog.MissingLocalDefinitions(available).Count;
            return $"{installed} installate · {missing} mancanti · 8 online";
        }
    }

    public string LanguageInstallFailuresText => _languageInstallFailures.Count == 0
        ? string.Empty
        : "Fallimenti: " + string.Join(", ", _languageInstallFailures);

    public bool CanInstallLanguages =>
        !_languageInstallRunning && !_updateApplyRunning && !_runtimeRepairRunning;

    /// <summary>Ultima frase letta a voce; alimenta il pulsante "Riascolta".</summary>
    public string? LastSpokenText
    {
        get => _lastSpokenText;
        private set
        {
            if (!SetField(ref _lastSpokenText, value)) return;
            OnPropertyChanged(nameof(CanReplayVoice));
            OnPropertyChanged(nameof(ReplayVoiceTooltip));
            ReplayVoiceCommand.RaiseCanExecuteChanged();
        }
    }

    public bool CanReplayVoice => !string.IsNullOrWhiteSpace(_lastSpokenText);

    public string ReplayVoiceTooltip => CanReplayVoice
        ? $"Riascolta: {_lastSpokenText}"
        : "Nessuna frase letta di recente";

    public RelayCommand StartCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand DetectGameWindowCommand { get; }
    public RelayCommand RefreshLanguagesCommand { get; }
    public RelayCommand RefreshAudioDevicesCommand { get; }
    public RelayCommand OpenSettingsCommand { get; }
    public RelayCommand OpenDiagnosticCommand { get; }
    public RelayCommand RepairRuntimeCommand { get; }
    public RelayCommand TestTranslationCommand { get; }
    public RelayCommand ToggleVoiceCommand { get; }
    public RelayCommand ToggleOverlayEditCommand { get; }
    public RelayCommand ToggleRegionsCommand { get; }
    public RelayCommand SelectRegionCommand { get; }
    public RelayCommand ToggleRegionMuteCommand { get; }
    public RelayCommand CycleRegionModeCommand { get; }
    public RelayCommand RemoveRegionCommand { get; }
    public RelayCommand DeleteRegionCommand { get; }
    public RelayCommand AddRegionCommand { get; }
    public RelayCommand OpenControlPanelCommand { get; }
    public RelayCommand OpenAudioDeviceWindowCommand { get; }
    public RelayCommand OpenOverlayGeometryWindowCommand { get; }
    public RelayCommand ToggleQuickControlCommand { get; }
    public RelayCommand ToggleSystemMuteCommand { get; }
    public RelayCommand TestVoiceCommand { get; }
    public RelayCommand StopVoicePreviewCommand { get; }
    public RelayCommand ReplayVoiceCommand { get; }
    public RelayCommand CheckForUpdatesCommand { get; }
    public RelayCommand InstallAllLanguagesCommand { get; }
    public RelayCommand RetryFailedLanguagesCommand { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel(ISettingsService settingsService)
    {
        _settingsService = settingsService;
        Settings = settingsService.Load();
        _provider = CreateProvider();
        _overlay = new OverlayWindow(Settings, () => _settingsService.Save(Settings));

        StartCommand = new RelayCommand(_ => Start(), _ => !IsRunning);
        StopCommand = new RelayCommand(_ => Stop(), _ => IsRunning);
        RefreshDevicesCommand = new RelayCommand(_ => RefreshDevices());
        DetectGameWindowCommand = new RelayCommand(_ => DetectGameWindow());
        RefreshLanguagesCommand = new RelayCommand(async _ => await RefreshLanguagesAsync());
        RefreshAudioDevicesCommand = new RelayCommand(async _ => await RefreshAudioDevicesAsync());
        OpenSettingsCommand = new RelayCommand(_ => OpenSettings());
        OpenDiagnosticCommand = new RelayCommand(_ => OpenDiagnostic());
        RepairRuntimeCommand = new RelayCommand(async _ => await RepairLocalRuntimeAsync());
        TestTranslationCommand = new RelayCommand(async _ => await TestTranslationAsync());
        ToggleVoiceCommand = new RelayCommand(_ => ToggleVoice());
        ToggleOverlayEditCommand = new RelayCommand(_ => ToggleOverlayEdit());
        ToggleRegionsCommand = new RelayCommand(_ => ToggleRegions());
        SelectRegionCommand = new RelayCommand(p => SelectRegion(ResolveRegion(p)));
        ToggleRegionMuteCommand = new RelayCommand(p => ToggleRegionMute(ResolveRegion(p)));
        CycleRegionModeCommand = new RelayCommand(p => CycleRegionMode(ResolveRegion(p)));
        RemoveRegionCommand = new RelayCommand(p => RemoveRegion(ResolveRegion(p)));
        DeleteRegionCommand = new RelayCommand(p => DeleteRegion(ResolveRegionForDeletion(p)), _ => CanInstallLanguages);
        AddRegionCommand = new RelayCommand(_ => AddRegion());
        OpenControlPanelCommand = new RelayCommand(_ => OpenControlPanel());
        OpenAudioDeviceWindowCommand = new RelayCommand(_ => OpenAudioDeviceWindow());
        OpenOverlayGeometryWindowCommand = new RelayCommand(_ => OpenOverlayGeometryWindow());
        ToggleQuickControlCommand = new RelayCommand(_ => ToggleQuickControl());
        ToggleSystemMuteCommand = new RelayCommand(_ => ToggleSystemMute());
        TestVoiceCommand = new RelayCommand(async _ => await TestVoiceAsync(), _ => !IsPreviewSpeaking);
        StopVoicePreviewCommand = new RelayCommand(_ => StopVoicePreview(), _ => IsPreviewSpeaking);
        ReplayVoiceCommand = new RelayCommand(async _ => await ReplayLastVoiceAsync(), _ => CanReplayVoice);
        _speechCts = new CancellationTokenSource();
        _speechWorker = Task.Run(() => SpeechWorkerAsync(_speechCts.Token));
        CheckForUpdatesCommand = new RelayCommand(async _ => await CheckForUpdatesAsync(true, false));
        InstallAllLanguagesCommand = new RelayCommand(async _ => await InstallMissingLanguagesAsync(false), _ => CanInstallLanguages);
        RetryFailedLanguagesCommand = new RelayCommand(async _ => await InstallMissingLanguagesAsync(true), _ => CanInstallLanguages);


        if (!string.IsNullOrWhiteSpace(Settings.LoadWarning))
            AppendLog(Settings.LoadWarning);

        RefreshDevices();
        StartDeviceRefreshTimer();
        StartLanguageRefreshTimer();
        _ = LoadLanguageOptionsAsync();

        try
        {
            _systemVolume = _systemVolumeController.GetVolume();
            Settings.SystemVolume = _systemVolume;
            AppendLog($"Volume Windows rilevato: {_systemVolume}%.");
        }
        catch (Exception ex)
        {
            _systemVolume = Math.Clamp(Settings.SystemVolume, 0, 100);
            AppendLog($"Volume Windows non disponibile: {ex.Message}");
        }

        try
        {
            _systemMuted = _systemVolumeController.GetMute();
        }
        catch (Exception ex)
        {
            AppendLog($"Stato muto Windows non disponibile: {ex.Message}");
        }

        ReadMicrophoneVolume();
        AppendLog($"Volume microfono rilevato: {_microphoneVolume}%.");

        _speech.Initialize();
        if (!string.IsNullOrWhiteSpace(Settings.TtsVoiceName) && !_speech.SetVoice(Settings.TtsVoiceName))
            AppendLog($"Voce TTS salvata '{Settings.TtsVoiceName}' non disponibile: uso quella predefinita.");
        _speech.SetPlayOnAllDevices(Settings.PlayOnAllAudioDevices);
        EvaluateVoiceStatus();
        _ = RefreshAudioDevicesAsync();

        if (!string.IsNullOrWhiteSpace(Settings.PendingAudioDeviceName))
            StartPendingDeviceWatch();

        if (Settings.WarnOnExclusiveFullscreen)
            AppendLog("Nota: in schermo intero esclusivo l'overlay in-game non è garantito. Usa 'finestra senza bordi' quando possibile.");

        AppendLog($"Versione installata: {CurrentVersion}.");
        if (Settings.CheckForUpdatesOnStartup)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
                await CheckForUpdatesAsync(true, true).ConfigureAwait(false);
            });
            StartUpdateTimer();
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!SetField(ref _isRunning, value)) return;
            StartCommand.RaiseCanExecuteChanged();
            StopCommand.RaiseCanExecuteChanged();
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    /// <summary>Riepilogo del motore effettivamente usato per la coppia di lingue scelta.</summary>
    public string LanguageHint
    {
        get => _languageHint;
        private set => SetField(ref _languageHint, value);
    }

    public string LastSourceText
    {
        get => _lastSourceText;
        private set => SetField(ref _lastSourceText, value);
    }

    public string LastTranslatedText
    {
        get => _lastTranslatedText;
        private set => SetField(ref _lastTranslatedText, value);
    }

    /// <summary>Ultimo consiglio di gioco mostrato nella finestra principale.</summary>
    public string LastAdviceText
    {
        get => _lastAdviceText;
        private set => SetField(ref _lastAdviceText, value);
    }

    public bool GameAdviceEnabled
    {
        get => Settings.GameAdviceEnabled;
        set
        {
            if (Settings.GameAdviceEnabled == value) return;
            Settings.GameAdviceEnabled = value;
            if (!value)
            {
                lock (_adviceGate) _pendingAdvice = null;
                _overlay.ClearAdvice();
                LastAdviceText = "Consigli di gioco disattivati.";
            }
            _settingsService.Save(Settings);
            OnPropertyChanged();
            AppendLog(value ? "Consigli di gioco attivati." : "Consigli di gioco disattivati.");
        }
    }

    public bool SpeakGameAdvice
    {
        get => Settings.SpeakGameAdvice;
        set
        {
            if (Settings.SpeakGameAdvice == value) return;
            Settings.SpeakGameAdvice = value;
            _settingsService.Save(Settings);
            OnPropertyChanged();
            AppendLog(value
                ? "Il consiglio verrà letto dopo la traduzione."
                : "Il consiglio non verrà letto ad alta voce.");
        }
    }

    public int SubtitleCount
    {
        get => _subtitleCount;
        private set => SetField(ref _subtitleCount, value);
    }

    public int TranslationCount
    {
        get => _translationCount;
        private set => SetField(ref _translationCount, value);
    }

    public ComponentStatus CaptureStatus
    {
        get => _captureStatus;
        private set => SetField(ref _captureStatus, value);
    }

    public ComponentStatus OcrStatus
    {
        get => _ocrStatus;
        private set => SetField(ref _ocrStatus, value);
    }

    public ComponentStatus TranslationStatus
    {
        get => _translationStatus;
        private set => SetField(ref _translationStatus, value);
    }

    public ComponentStatus VoiceStatus
    {
        get => _voiceStatus;
        private set => SetField(ref _voiceStatus, value);
    }

    public ComponentStatus UpdateStatus
    {
        get => _updateStatus;
        // Il controllo aggiornamenti gira su un thread di background: la notifica
        // di proprietà deve essere marshallata sul dispatcher dell'UI.
        private set => Dispatch(() => SetField(ref _updateStatus, value));
    }

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => Dispatch(() => SetField(ref _updateStatusText, value));
    }

    public string CurrentVersion => UpdateService.CurrentVersion;

    /// <summary>Dispositivo di uscita audio usato dalla voce e dal controllo volume.</summary>
    public AudioOutputDevice? SelectedAudioOutputDevice
    {
        get => _selectedAudioOutputDevice;
        set
        {
            if (value is { IsActive: false })
            {
                AppendLog($"Dispositivo non ancora attivo: {value.Name} ({value.Status}). Usa 'Collega / usa questo dispositivo' per richiederlo.");
                // La notifica con lo stesso valore non fa aggiornare la ComboBox:
                // passa per null e torna al dispositivo valido per forzare il ripristino visivo.
                var valid = _selectedAudioOutputDevice;
                if (valid is not null)
                {
                    _selectedAudioOutputDevice = null;
                    OnPropertyChanged(nameof(SelectedAudioOutputDevice));
                    _selectedAudioOutputDevice = valid;
                }
                OnPropertyChanged(nameof(SelectedAudioOutputDevice));
                return;
            }

            if (!SetField(ref _selectedAudioOutputDevice, value)) return;
            if (_suppressAudioDeviceApply) return;

            // Una scelta manuale diversa annulla l'uscita lasciata in attesa.
            if (value is not null && Settings.PendingAudioDeviceName is { Length: > 0 } pending &&
                !DeviceNameMatches(value.Name, pending))
            {
                SetPendingDevice(null);
                StopPendingDeviceWatch();
                AppendLog("Uscita in attesa annullata: hai scelto un altro dispositivo.");
            }

            ApplyAudioOutputDevice(value);
            SyncChosenDevice(value);
        }
    }

    /// <summary>
    /// Dispositivo scelto dall'utente nei menu: accetta anche le uscite non attive
    /// e avvia il tentativo di collegamento invece di respingerle.
    /// </summary>
    public AudioOutputDevice? ChosenAudioOutputDevice
    {
        get => _chosenAudioOutputDevice;
        set
        {
            if (_suppressChosenApply || ReferenceEquals(_chosenAudioOutputDevice, value)) return;
            _chosenAudioOutputDevice = value;
            OnPropertyChanged(nameof(ChosenAudioOutputDevice));
            if (value is not null) _ = ConnectAudioDeviceAsync(value);
        }
    }

    private void SyncChosenDevice(AudioOutputDevice? device)
    {
        if (ReferenceEquals(_chosenAudioOutputDevice, device)) return;
        _suppressChosenApply = true;
        _chosenAudioOutputDevice = device;
        OnPropertyChanged(nameof(ChosenAudioOutputDevice));
        _suppressChosenApply = false;
    }

    /// <summary>Etichetta coerente con il dispositivo di uscita selezionato.</summary>
    public string VolumeLabel => SelectedAudioOutputDevice is { VolumeAvailable: true, IsDefault: false }
        ? "Volume dispositivo selezionato"
        : "Volume Windows";

    /// <summary>Stato del dispositivo che l'utente ha chiesto di collegare.</summary>
    public string PendingDeviceMessage => string.IsNullOrWhiteSpace(Settings.PendingAudioDeviceName)
        ? "Nessuna uscita in attesa: scegli un dispositivo per usarlo come voce."
        : $"In attesa di '{Settings.PendingAudioDeviceName}': appena diventa attivo verrà selezionato automaticamente.";

    /// <summary>Attiva/disattiva la lettura vocale dei sottotitoli.</summary>
    public bool VoiceEnabled
    {
        get => Settings.VoiceEnabled;
        set
        {
            if (Settings.VoiceEnabled == value) return;
            Settings.VoiceEnabled = value;
            OnPropertyChanged(nameof(VoiceEnabled));
            OnPropertyChanged(nameof(VoiceToggleLabel));
            _settingsService.Save(Settings);
            if (!value) _speech.Stop();
            EvaluateVoiceStatus();
            AppendLog(value ? "Lettura vocale attivata." : "Lettura vocale disattivata.");
        }
    }

    /// <summary>Etichetta del pulsante di modalità voce/sottotitoli.</summary>
    public string VoiceToggleLabel => VoiceEnabled ? "VOCE ATTIVA" : "SOLO SOTTOTITOLI";

    /// <summary>Stato di muto dell'uscita audio selezionata.</summary>
    public bool SystemMuted
    {
        get => _systemMuted;
        private set => SetField(ref _systemMuted, value);
    }

    /// <summary>Vero quando il pannello di controllo rapido è visibile.</summary>
    public bool QuickControlVisible => _quickControl is { IsVisible: true };

    /// <summary>Mostra o nasconde le uscite non attive.</summary>
    public void ToggleActiveAudioDevices(bool onlyActive)
    {
        Settings.ShowOnlyActiveAudioDevices = onlyActive;
        OnPropertyChanged(nameof(VisibleAudioOutputDevices));
        _settingsService.Save(Settings);

        var selected = SelectedAudioOutputDevice;
        if (onlyActive && selected is { IsActive: false })
        {
            var fallback = AudioOutputDevices.FirstOrDefault(d => d.IsDefault)
                           ?? AudioOutputDevices.FirstOrDefault(d => d.IsActive);
            _suppressAudioDeviceApply = true;
            SelectedAudioOutputDevice = fallback;
            _suppressAudioDeviceApply = false;
            if (fallback is not null) ApplyAudioOutputDevice(fallback);
        }
    }

    /// <summary>Volume dell'uscita audio selezionata (0-100).</summary>
    public int SystemVolume
    {
        get => _systemVolume;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (!SetField(ref _systemVolume, clamped)) return;

            try
            {
                var selected = SelectedAudioOutputDevice;
                _systemVolumeController.SetVolume(clamped, selected is { VolumeAvailable: true } ? selected.Id : null);
                if (clamped > 0) SystemMuted = false;
                Settings.SystemVolume = clamped;
                _settingsService.Save(Settings);
                AppendLog($"{VolumeLabel} impostato: {clamped}%.");
            }
            catch (Exception ex)
            {
                AppendLog($"Impossibile impostare il volume audio: {ex.Message}");
            }
        }
    }

    /// <summary>Vero quando è presente almeno un microfono utilizzabile.</summary>
    public bool HasAudioInputDevice => SelectedAudioInputDevice is not null;

    /// <summary>Dettaglio del microfono a cui si applica il volume.</summary>
    public string MicrophoneVolumeTooltip => SelectedAudioInputDevice is null
        ? "Nessun microfono rilevato da Windows"
        : $"Volume di: {SelectedAudioInputDevice.DisplayName}";

    /// <summary>Volume del microfono selezionato (0-100).</summary>
    public int MicrophoneVolume
    {
        get => _microphoneVolume;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (!SetField(ref _microphoneVolume, clamped)) return;

            try
            {
                _systemVolumeController.SetCaptureVolume(clamped, SelectedAudioInputDevice?.Id);
                Settings.MicrophoneVolume = clamped;
                _settingsService.Save(Settings);
                AppendLog($"Volume microfono impostato: {clamped}%.");
            }
            catch (Exception ex)
            {
                AppendLog($"Impossibile impostare il volume del microfono: {ex.Message}");
            }
        }
    }

    /// <summary>Legge il volume reale del microfono selezionato o di quello predefinito.</summary>
    private void ReadMicrophoneVolume()
    {
        try
        {
            _microphoneVolume = _systemVolumeController.GetCaptureVolume(SelectedAudioInputDevice?.Id);
            Settings.MicrophoneVolume = _microphoneVolume;
        }
        catch (Exception ex)
        {
            _microphoneVolume = Math.Clamp(Settings.MicrophoneVolume, 0, 100);
            AppendLog($"Volume microfono non disponibile: {ex.Message}");
        }
        OnPropertyChanged(nameof(MicrophoneVolume));
    }

    private async Task RefreshAudioDevicesAsync()
    {
        IReadOnlyList<AudioOutputDevice> devices;
        try
        {
            devices = await AudioOutputDeviceService.GetDevicesAsync();
            _audioInputDevices = await AudioInputDeviceService.GetDevicesAsync();
        }
        catch (Exception ex)
        {
            AppendLog($"Dispositivi audio non disponibili: {ex.Message}");
            return;
        }

        Dispatch(() =>
        {
            AudioOutputDevices.Clear();
            foreach (var device in devices) AudioOutputDevices.Add(device);
            OnPropertyChanged(nameof(VisibleAudioOutputDevices));

            AudioInputDevices.Clear();
            foreach (var device in _audioInputDevices) AudioInputDevices.Add(device);
            OnPropertyChanged(nameof(SelectedAudioInputDevice));
            OnPropertyChanged(nameof(HasAudioInputDevice));
            OnPropertyChanged(nameof(MicrophoneVolumeTooltip));
            ReadMicrophoneVolume();

            var pendingName = Settings.PendingAudioDeviceName;
            var pendingDevice = string.IsNullOrWhiteSpace(pendingName)
                ? null
                : devices.FirstOrDefault(d => d.IsActive && DeviceNameMatches(d.Name, pendingName!));

            if (pendingDevice is not null)
            {
                SetPendingDevice(null);
                StopPendingDeviceWatch();
            }

            var saved = Settings.AudioOutputDeviceId;
            var savedDevice = saved is null ? null : devices.FirstOrDefault(d =>
                string.Equals(d.Id, saved, StringComparison.OrdinalIgnoreCase));
            // Preferenza: dispositivo appena collegato, poi quello salvato, poi il
            // predefinito di Windows. Nessuna preferenza hardcoded per prodotti specifici.
            var selected = pendingDevice
                           ?? (savedDevice is { IsActive: true } ? savedDevice : null)
                           ?? devices.FirstOrDefault(d => d.IsDefault && d.IsActive)
                           ?? devices.FirstOrDefault(d => d.IsActive)
                           ?? devices.FirstOrDefault();

            _suppressAudioDeviceApply = true;
            SelectedAudioOutputDevice = selected;
            _suppressAudioDeviceApply = false;

            if (selected is not null) ApplyAudioOutputDevice(selected);
            if (string.IsNullOrWhiteSpace(Settings.PendingAudioDeviceName))
                SyncChosenDevice(selected);
            if (pendingDevice is not null)
                AppendLog($"Dispositivo atteso '{pendingDevice.Name}' ora attivo: selezionato automaticamente.");
            AppendLog($"Uscite audio rilevate: {devices.Count} ({devices.Count(d => d.IsActive)} attive), ingressi: {_audioInputDevices.Count}.");
        });
    }

    /// <summary>
    /// Tenta di collegare/abilitare l'uscita scelta. Se Windows non può farlo subito,
    /// apre le impostazioni audio e seleziona automaticamente il dispositivo appena attivo.
    /// </summary>
    public async Task<bool> ConnectAudioDeviceAsync(AudioOutputDevice device)
    {
        if (device.IsActive)
        {
            ClearPendingDevice();
            SelectedAudioOutputDevice = device;
            SyncChosenDevice(device);
            return true;
        }

        AppendLog($"Tentativo di collegare l'uscita audio: {device.Name} ({device.Status}).");
        var result = await AudioDeviceActivationService.ActivateAsync(device);

        if (result.Activated)
        {
            await RefreshAudioDevicesAsync();
            var active = AudioOutputDevices.FirstOrDefault(d => d.IsActive &&
                (string.Equals(d.Id, device.Id, StringComparison.OrdinalIgnoreCase) ||
                 DeviceNameMatches(d.Name, device.Name)));
            if (active is not null)
            {
                SelectedAudioOutputDevice = active;
                SetPendingDevice(null);
                StopPendingDeviceWatch();
                SyncChosenDevice(active);
                AppendLog(result.Message);
                AppendLog($"Uscita '{active.Name}' pronta per la lettura vocale.");
                return true;
            }
        }

        SetPendingDevice(device.Name);
        Settings.AudioOutputDeviceId = device.Id;
        _settingsService.Save(Settings);
        StartPendingDeviceWatch();
        OpenWindowsAudioSettings();
        AppendLog($"{result.Message} Ho aperto 'Impostazioni audio' di Windows: quando l'uscita sarà attiva la selezionerò da sola.");
        return false;
    }

    /// <summary>Annulla l'uscita lasciata in attesa e ferma il controllo automatico.</summary>
    public void ClearPendingDevice()
    {
        SetPendingDevice(null);
        StopPendingDeviceWatch();
    }

    private void SetPendingDevice(string? name)
    {
        if (string.Equals(Settings.PendingAudioDeviceName, name, StringComparison.OrdinalIgnoreCase)) return;
        Settings.PendingAudioDeviceName = name;
        OnPropertyChanged(nameof(PendingDeviceMessage));
        _settingsService.Save(Settings);
    }

    private static bool DeviceNameMatches(string left, string right)
        => string.Equals(left, right, StringComparison.OrdinalIgnoreCase) ||
           (!string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) &&
            (left.Contains(right, StringComparison.OrdinalIgnoreCase) ||
             right.Contains(left, StringComparison.OrdinalIgnoreCase)));

    private void StartPendingDeviceWatch()
    {
        _pendingDeviceTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _pendingDeviceTimer.Tick -= PendingDeviceTimer_Tick;
        _pendingDeviceTimer.Tick += PendingDeviceTimer_Tick;
        if (!_pendingDeviceTimer.IsEnabled) _pendingDeviceTimer.Start();
    }

    private void StopPendingDeviceWatch() => _pendingDeviceTimer?.Stop();

    private async void PendingDeviceTimer_Tick(object? sender, EventArgs e)
    {
        try
        {
            await RefreshAudioDevicesAsync();
        }
        catch (Exception ex)
        {
            AppendLog($"Controllo del dispositivo in attesa non riuscito: {ex.Message}");
        }
    }

    private void OpenWindowsAudioSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
        }
        catch
        {
            try
            {
                Process.Start(new ProcessStartInfo("control.exe", "mmsys.cpl,,1") { UseShellExecute = true });
            }
            catch
            {
                AppendLog("Impossibile aprire le impostazioni audio di Windows: apri 'Impostazioni > Sistema > Audio' manualmente.");
            }
        }
    }

    private void ApplyAudioOutputDevice(AudioOutputDevice? device)
    {
        Settings.AudioOutputDeviceId = device?.Id;

        var voiceUsable = device is { IsActive: true, Device: not null };
        var volumeUsable = device is null || device.VolumeAvailable;
        _speech.SetPlayOnAllDevices(Settings.PlayOnAllAudioDevices);
        _speechOutputDevice = voiceUsable ? device!.Device : null;
        _speech.SetOutputDevice(_speechOutputDevice);

        try
        {
            _systemVolume = device is { VolumeAvailable: true }
                ? _systemVolumeController.GetVolume(device.Id)
                : _systemVolumeController.GetVolume();
            Settings.SystemVolume = _systemVolume;
            SystemMuted = _systemVolumeController.GetMute(device is { VolumeAvailable: true } ? device.Id : null);
            OnPropertyChanged(nameof(SystemVolume));
        }
        catch (Exception ex)
        {
            AppendLog($"Volume del dispositivo audio non disponibile: {ex.Message}");
        }

        OnPropertyChanged(nameof(VolumeLabel));
        _settingsService.Save(Settings);

        AppendLog(device is null
            ? "Dispositivo audio di uscita: predefinito di Windows."
            : $"Dispositivo audio di uscita: {device.Name} ({device.Status}).");

        if (device is { IsActive: false })
            AppendLog($"Dispositivo non selezionabile: {device.Name} ({device.Status}). {device.AvailabilityHint}");

        EvaluateVoiceStatus();
    }

    private static readonly HashSet<string> SystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "powershell", "pwsh", "cmd", "WindowsTerminal", "conhost", "dwm",
        "ApplicationFrameHost", "SystemSettings", "SearchHost", "StartMenuExperienceHost",
        "GameTranslatorIT.App", "msedge", "chrome", "firefox", "Code", "OpenCode", "devenv"
    };

    private void RefreshDevices()
    {
        // Ricaricare le collection può far scattare SelectionChanged: in quel caso
        // non deve cambiare la modalità di cattura scelta dall'utente.
        _refreshingDevices = true;
        _suppressCaptureModeAutoSwitch = true;
        _suppressGameWindowApply = true;
        var handle = Settings.SelectedWindowHandle;
        var pid = Settings.SelectedWindowPid;
        var title = Settings.SelectedWindowTitle;
        try
        {
            // I monitor vengono riconciliati in place: svuotare la collezione
            // azzererebbe la selezione della tendina ogni 4 secondi e renderebbe
            // impossibile scegliere un monitor durante l'aggiornamento periodico.
            ReconcileMonitors(Win32DisplayEnumerator.GetMonitors());
            Windows.Clear();
            foreach (var window in Win32DisplayEnumerator.GetWindows(Environment.ProcessId)) Windows.Add(window);

            if (Settings.SelectedMonitorIndex < 0 || Settings.SelectedMonitorIndex >= Monitors.Count)
                Settings.SelectedMonitorIndex = 0;
            OnPropertyChanged(nameof(SelectedMonitorIndex));
            OnPropertyChanged(nameof(MonitorSummary));

            var stillThere = Windows.FirstOrDefault(w =>
                (handle != 0 && w.Handle.ToInt64() == handle) ||
                (pid > 0 && w.Pid == pid) ||
                (!string.IsNullOrWhiteSpace(title) && string.Equals(w.Title, title, StringComparison.OrdinalIgnoreCase)));

            _selectedGameWindow = stillThere;

            if (stillThere is not null)
            {
                Settings.SelectedWindowHandle = stillThere.Handle.ToInt64();
                Settings.SelectedWindowPid = stillThere.Pid;
                Settings.SelectedWindowTitle = stillThere.Title;
            }
            else if (Settings.AutoDetectGameWindow && Settings.CaptureMode == CaptureMode.GameWindow)
            {
                DetectGameWindow(silent: true);
            }
        }
        finally
        {
            _refreshingDevices = false;
            _suppressCaptureModeAutoSwitch = false;
            _suppressGameWindowApply = false;
            OnPropertyChanged(nameof(SelectedGameWindow));
        }

        _pipeline?.UpdateTargets(Monitors.ToList(), Windows.ToList());
    }

    /// <summary>
    /// Aggiorna l'elenco dei monitor riutilizzando le voci invariate: la tendina
    /// mantiene così l'indice selezionato anche durante il refresh automatico.
    /// </summary>
    private void ReconcileMonitors(IReadOnlyList<MonitorInfo> monitors)
    {
        for (var i = 0; i < monitors.Count; i++)
        {
            if (i < Monitors.Count && SameMonitor(Monitors[i], monitors[i])) continue;
            if (i < Monitors.Count) Monitors[i] = monitors[i];
            else Monitors.Add(monitors[i]);
        }

        while (Monitors.Count > monitors.Count)
            Monitors.RemoveAt(Monitors.Count - 1);
    }

    private static bool SameMonitor(MonitorInfo left, MonitorInfo right) =>
        left.Index == right.Index &&
        left.Handle == right.Handle &&
        string.Equals(left.Name, right.Name, StringComparison.Ordinal) &&
        left.IsPrimary == right.IsPrimary &&
        left.Bounds == right.Bounds &&
        left.WorkArea == right.WorkArea;

    /// <summary>Aggiorna periodicamente monitor, finestre e area di cattura senza fermare la pipeline.</summary>
    private void StartDeviceRefreshTimer()
    {
        _deviceRefreshTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _deviceRefreshTimer.Tick -= DeviceRefreshTimer_Tick;
        _deviceRefreshTimer.Tick += DeviceRefreshTimer_Tick;
        if (!_deviceRefreshTimer.IsEnabled) _deviceRefreshTimer.Start();
    }

    private void DeviceRefreshTimer_Tick(object? sender, EventArgs e) => RefreshDevices();

    /// <summary>
    /// Trova il gioco: preferisce la finestra attiva, altrimenti la finestra
    /// non di sistema più grande. Le finestre dell'app sono sempre escluse.
    /// </summary>
    public void DetectGameWindow(bool silent = false)
    {
        var foreground = Win32DisplayEnumerator.GetForegroundWindowInfo(Environment.ProcessId);
        var foregroundIsGame = foreground is not null && !SystemProcesses.Contains(foreground.ProcessName);

        // Il rilevamento automatico non deve rubare il fuoco a un'altra app:
        // cambia bersaglio solo quando il gioco è davvero in primo piano.
        if (silent && !foregroundIsGame) return;

        var candidate = foregroundIsGame
            ? foreground
            : Windows
                .Where(w => !SystemProcesses.Contains(w.ProcessName))
                .OrderByDescending(w => (long)w.Bounds.Width * w.Bounds.Height)
                .FirstOrDefault();

        if (candidate is null)
        {
            if (!silent) AppendLog("Nessuna finestra di gioco rilevata: apri il gioco e riprova.");
            return;
        }

        var handle = candidate.Handle.ToInt64();
        if (Settings.SelectedWindowHandle == handle && Settings.CaptureMode == CaptureMode.GameWindow)
        {
            // Già selezionato: aggiorna solo le coordinate, senza riavviare la pipeline.
            _pipeline?.UpdateTargets(Monitors.ToList(), Windows.ToList());
            return;
        }

        if (!Windows.Any(w => w.Handle == candidate.Handle))
        {
            _suppressCaptureModeAutoSwitch = true;
            Windows.Add(candidate);
            _suppressCaptureModeAutoSwitch = false;
        }

        Settings.CaptureMode = CaptureMode.GameWindow;
        var suppressed = _suppressGameWindowApply;
        _suppressGameWindowApply = false;
        SelectedGameWindow = candidate;
        _suppressGameWindowApply = suppressed;
        OnPropertyChanged(nameof(SelectedGameWindow));
        OnPropertyChanged(nameof(CaptureSource));

        _pipeline?.UpdateTargets(Monitors.ToList(), Windows.ToList());
        if (IsRunning) SaveAndRestartIfRunning($"Gioco rilevato automaticamente: {candidate.Title}.");
        else _settingsService.Save(Settings);
        if (!silent)
            AppendLog($"Gioco rilevato: {candidate.Title} ({candidate.ProcessName}, PID {candidate.Pid}).");
    }


    /// <summary>
    /// Ricarica periodicamente l'elenco reale delle lingue. Il servizio locale può
    /// essere avviato in ritardo rispetto all'app: senza questo aggiornamento le
    /// destinazioni resterebbero segnate come "da installare" anche dopo l'avvio.
    /// </summary>
    private void StartLanguageRefreshTimer()
    {
        _languageRefreshTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _languageRefreshTimer.Tick -= LanguageRefreshTimer_Tick;
        _languageRefreshTimer.Tick += LanguageRefreshTimer_Tick;
        if (!_languageRefreshTimer.IsEnabled) _languageRefreshTimer.Start();
    }

    private void LanguageRefreshTimer_Tick(object? sender, EventArgs e)
        => _ = LoadLanguageOptionsAsync();

    private async Task RefreshLanguagesAsync()
    {
        _autoStartAttempted = false;
        await LoadLanguageOptionsAsync();
        AppendLog("Elenco lingue e modelli locali aggiornato.");
    }

    /// <summary>
    /// Installa solo le coppie Argos mancanti; gli successi non vengono ripetuti.
    /// La fonte è l'indice già usato dall'installer, non un URL inventato.
    /// </summary>
    private async Task InstallMissingLanguagesAsync(bool retryFailures)
    {
        if (_languageInstallRunning || _updateApplyRunning) return;
        _languageInstallRunning = true;
        OnPropertyChanged(nameof(CanInstallLanguages));

        try
        {
            await RepairLocalRuntimeAsync(automatic: true).ConfigureAwait(false);
            await EnsureLocalTranslationServiceAsync().ConfigureAwait(false);
            var available = await LanguageCatalog.QueryAsync(
                Settings.LocalTranslateBaseUrl, Settings.TranslationTimeoutMs).ConfigureAwait(false);
            _lastAvailableLanguages = available;

            var missing = LanguageCatalog.MissingLocalDefinitions(available);
            var installedCount = LanguageCatalog.InstalledLocalDefinitions(available).Count;
            var candidates = retryFailures
                ? missing.Where(m => _languageInstallFailures.Any(f =>
                    string.Equals(f, m.Name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(f, LanguageCatalog.NameForCode(m.Code), StringComparison.OrdinalIgnoreCase))).ToList()
                : missing.ToList();

            if (candidates.Count == 0)
            {
                _languageInstallFailures = Array.Empty<string>();
                _languageInstallStatus = retryFailures
                    ? "Nessun fallimento da riprovare."
                    : " tutte le lingue sono già installate ";
                AppendLog(_languageInstallStatus.Trim());
                return;
            }

            _languageInstallStatus = $"Installazione di {candidates.Count} lingue mancanti in corso…";
            OnPropertyChanged(nameof(LanguageInstallStatus));

            var progress = new Progress<LanguageInstallProgress>(update =>
            {
                _languageInstallStatus =
                    $"{update.CurrentLanguage} — {update.CompletedLanguages}/{update.TotalLanguages} · " +
                    $"{installedCount + update.SucceededLanguages} installate · " +
                    $"{missing.Count - update.SucceededLanguages} mancanti";
                OnPropertyChanged(nameof(LanguageInstallStatus));
            });

            var installer = new LanguageInstallService(
                Settings.LanguageInstallPythonPath, Settings.ArgosPackagesDirectory);
            var result = await installer.InstallAsync(candidates, progress, CancellationToken.None)
                .ConfigureAwait(false);

            _languageInstallFailures = result.FailedLanguages;

            // Argos carica i package all'avvio: riavviando il servizio le nuove
            // destinazioni compaiono subito nell'elenco senza riavviare l'app.
            StopTranslationProcess();
            await EnsureLocalTranslationServiceAsync().ConfigureAwait(false);
            await RefreshLanguagesAsync().ConfigureAwait(false);

            _languageInstallStatus = result.Message;
            AppendLog($"Installazione lingue: {result.SucceededLanguages}/{result.RequestedLanguages} riuscite. {result.Message}",
                result.FailedLanguages.Count > 0 ? "ERROR" : "INFO");
            foreach (var detail in result.FailedMessages.Take(10))
                AppendLog($"Dettaglio fallimento lingua: {detail}", "ERROR");
        }
        catch (Exception ex)
        {
            _languageInstallStatus = $"Installazione lingue non riuscita: {ex.Message}";
            AppendLog(_languageInstallStatus);
        }
        finally
        {
            _languageInstallRunning = false;
            OnPropertyChanged(nameof(CanInstallLanguages));
            OnPropertyChanged(nameof(LanguageInstallStatus));
            OnPropertyChanged(nameof(LanguageInstallCounts));
            OnPropertyChanged(nameof(LanguageInstallFailuresText));
        }
    }

    /// <summary>
    /// Rimuove i vecchi processi LibreTranslate rimasti orfani: occupano la porta
    /// e impediscono all'app di avviare il servizio con la cartella modelli corretta.
    /// Vengono toccati solo processi Python/LibreTranslate della cartella dell'app
    /// oppure quelli che ascoltano sulla porta configurata.
    /// </summary>
    private void CleanStaleTranslationProcesses(string host, int port)
    {
        if (_staleTranslationProcessesCleaned) return;
        _staleTranslationProcessesCleaned = true;

        var listeningPids = GetListeningPids(port);
        var localRuntime = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameTranslatorIT", "LibreTranslate");
        var portableRuntime = Path.Combine(AppContext.BaseDirectory, "Runtime", "LibreTranslate");
        var ownPid = _translationProcess?.Id;

        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId || process.Id == ownPid) continue;
                var name = process.ProcessName;
                if (!string.Equals(name, "python", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(name, "pythonw", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(name, "libretranslate", StringComparison.OrdinalIgnoreCase))
                    continue;

                var belongsToApp = false;
                try
                {
                    var file = process.MainModule?.FileName;
                    belongsToApp = file is not null &&
                        (file.StartsWith(localRuntime, StringComparison.OrdinalIgnoreCase) ||
                         file.StartsWith(portableRuntime, StringComparison.OrdinalIgnoreCase));
                }
                catch (Exception)
                {
                    // Processo di sistema o già terminato: viene valutata solo la porta.
                }

                if (!belongsToApp && !listeningPids.Contains(process.Id)) continue;

                try
                {
                    process.Kill(entireProcessTree: true);
                    AppendLog($"Rimosso servizio di traduzione obsoleto (PID {process.Id}) sulla porta {port}.");
                }
                catch (Exception ex)
                {
                    AppendLog($"Impossibile rimuovere il servizio obsoleto (PID {process.Id}): {ex.Message}");
                }
            }
        }
    }

    private static HashSet<int> GetListeningPids(int port)
    {
        var pids = new HashSet<int>();
        try
        {
            var start = new ProcessStartInfo("netstat.exe", "-ano -p tcp")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            using var process = Process.Start(start);
            if (process is null) return pids;
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);

            var suffix = ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (var line in output.Split('\n'))
            {
                var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5) continue;
                if (!string.Equals(parts[3], "LISTENING", StringComparison.OrdinalIgnoreCase)) continue;
                if (!parts[1].EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                if (int.TryParse(parts[4], out var pid)) pids.Add(pid);
            }
        }
        catch (Exception)
        {
            // netstat non disponibile: la pulizia si limita ai processi della cartella app.
        }

        return pids;
    }

    private void StopTranslationProcess()
    {
        var process = _translationProcess;
        _translationProcess = null;
        _autoStartAttempted = false;
        if (process is null) return;
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
        catch (Exception ex)
        {
            AppendLog($"Chiusura servizio locale prima del riavvio: {ex.Message}");
        }
        finally
        {
            process.Dispose();
        }
    }

    /// <summary>
    /// Allinea pyvenv.cfg al percorso reale della portable: senza questo,
    /// sys._base_executable punta al Python usato durante la build e i processi
    /// figli di LibreTranslate non partono su un altro computer.
    /// </summary>
    private static void EnsurePortablePythonConfig(string portableRuntime)
    {
        var configPath = Path.Combine(portableRuntime, "pyvenv.cfg");
        if (!File.Exists(configPath)) return;
        var pythonHome = Path.Combine(portableRuntime, "Python");
        var pythonExe = Path.Combine(pythonHome, "python.exe");
        try
        {
            var lines = File.ReadAllLines(configPath);
            var changed = false;
            for (var index = 0; index < lines.Length; index++)
            {
                string? value = null;
                if (lines[index].StartsWith("home =", StringComparison.OrdinalIgnoreCase))
                    value = pythonHome;
                else if (lines[index].StartsWith("executable =", StringComparison.OrdinalIgnoreCase))
                    value = pythonExe;
                else if (lines[index].StartsWith("command =", StringComparison.OrdinalIgnoreCase))
                    value = $"{pythonExe} -m venv portable";
                if (value is null) continue;

                var prefix = lines[index].Substring(0, lines[index].IndexOf('=') + 1).TrimEnd();
                var replacement = prefix + " " + value;
                if (string.Equals(lines[index], replacement, StringComparison.OrdinalIgnoreCase)) continue;
                lines[index] = replacement;
                changed = true;
            }
            if (changed) File.WriteAllLines(configPath, lines);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Configurazione Python portable non aggiornata: {ex.Message}");
        }
    }

    /// <summary>
    /// Vero se esiste un runtime LibreTranslate utilizzabile accanto all'app
    /// oppure nella cartella installata dall'EXE.
    /// </summary>
    private static bool HasLocalRuntime()
    {
        var portable = Path.Combine(AppContext.BaseDirectory, "Runtime", "LibreTranslate");
        if (LocalRuntimeRepairService.IsPortableRuntimeComplete(portable)) return true;

        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameTranslatorIT", "LibreTranslate");
        return LocalRuntimeRepairService.IsLegacyRuntimeComplete(installed) ||
               LocalRuntimeRepairService.IsPortableRuntimeComplete(installed);
    }

    /// <summary>
    /// Avvia LibreTranslate in background se è installato ma non risponde.
    /// L'utente non deve più lanciare a mano AvviaLibreTranslate.cmd.
    /// </summary>
    private async Task<bool> EnsureLocalTranslationServiceAsync()
    {
        var baseUrl = string.IsNullOrWhiteSpace(Settings.LocalTranslateBaseUrl)
            ? "http://127.0.0.1:5000"
            : Settings.LocalTranslateBaseUrl.TrimEnd('/');

        // Un cambio di URL/porta deve poter ritentare l'avvio anche dopo un errore.
        if (!string.Equals(_lastProbeBaseUrl, baseUrl, StringComparison.OrdinalIgnoreCase))
        {
            _lastProbeBaseUrl = baseUrl;
            _autoStartAttempted = false;
        }

        var (host, port) = ParseLocalEndpoint(baseUrl);
        CleanStaleTranslationProcesses(host, port);
        var probe = await LanguageCatalog.QueryAsync(baseUrl, 1500).ConfigureAwait(false);
        if (probe.TranslationServiceReachable)
        {
            _autoStartAttempted = false;
            return true;
        }

        if (_autoStartAttempted) return false;
        _autoStartAttempted = true;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appDirectory = AppContext.BaseDirectory;
        var portableRuntime = Path.Combine(appDirectory, "Runtime", "LibreTranslate");
        var portableExe = Path.Combine(portableRuntime, "Scripts", "libretranslate.exe");
        var portablePython = Path.Combine(portableRuntime, "Scripts", "python.exe");
        var portableLauncher = Path.Combine(portableRuntime, "avvia-libretranslate.py");
        var installedRuntime = Path.Combine(localAppData, "GameTranslatorIT", "LibreTranslate");
        var installedExe = Path.Combine(installedRuntime, "Scripts", "libretranslate.exe");
        var installedPython = Path.Combine(installedRuntime, "Scripts", "python.exe");
        var installedLauncher = Path.Combine(installedRuntime, "avvia-libretranslate.py");

        // Se il runtime ? incompleto o assente (tipico dopo aggiornamento differenziale o installazione danneggiata),
        // prova a ripararlo automaticamente usando la release ufficiale.
        var portableComplete = LocalRuntimeRepairService.IsPortableRuntimeComplete(portableRuntime);
        var legacyComplete = File.Exists(installedExe) && File.Exists(installedPython);
        if (!portableComplete && !legacyComplete)
        {
            AppendLog("Motore di traduzione locale mancante o incompleto: tentativo di ripristino automatico dal pacchetto ufficiale...");
            if (await RepairLocalRuntimeAsync(automatic: true).ConfigureAwait(false))
            {
                portableComplete = LocalRuntimeRepairService.IsPortableRuntimeComplete(portableRuntime);
                legacyComplete = File.Exists(installedExe) && File.Exists(installedPython);
                _autoStartAttempted = false; // permetti un nuovo tentativo dopo la riparazione
            }
        }

        // Preferisci sempre Python + launcher (percorso relativo, niente wrapper .exe con path assoluti della build).
        var usePortablePython = File.Exists(portablePython) && File.Exists(portableLauncher) &&
            Directory.Exists(Path.Combine(portableRuntime, "Python"));
        var useInstalledPython = !usePortablePython && File.Exists(installedPython) && File.Exists(installedLauncher) &&
            Directory.Exists(Path.Combine(installedRuntime, "Python"));
        var exe = usePortablePython ? portablePython
            : useInstalledPython ? installedPython
            : portableComplete && File.Exists(portableExe) ? portableExe
            : legacyComplete && File.Exists(installedExe) ? installedExe
            : string.Empty;
        var runtimeDir = usePortablePython || File.Exists(portableExe) || portableComplete ? portableRuntime : installedRuntime;
        var launcher = usePortablePython ? portableLauncher : installedLauncher;
        var isPortable = usePortablePython || portableComplete || File.Exists(portableExe);

        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            var detail = $"Cartella controllata: {portableRuntime}. python={File.Exists(portablePython)}, launcher={File.Exists(portableLauncher)}, pythonHome={Directory.Exists(Path.Combine(portableRuntime, "Python"))}, libretranslate.exe={File.Exists(portableExe)}.";
            AppendLog("Impossibile avviare il motore di traduzione locale: runtime non trovato o incompleto. " +
                      "Soluzione: apri Impostazioni e premi 'Ripara motore locale' (serve Internet), oppure reinstalla GameTranslator IT con l'installer pi? recente. " + detail, "ERROR");
            return false;
        }

        try
        {
            ProcessStartInfo start;
            var usePythonLauncher = usePortablePython || useInstalledPython;
            if (usePythonLauncher)
            {
                EnsurePortablePythonConfig(runtimeDir);
                start = new ProcessStartInfo(exe)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = runtimeDir
                };
                foreach (var argument in new[]
                         {
                             launcher, "--host", host, "--port", port.ToString(), "--disable-web-ui"
                         })
                {
                    start.ArgumentList.Add(argument);
                }
                start.EnvironmentVariables["PYTHONHOME"] = Path.Combine(runtimeDir, "Python");
            }
            else
            {
                // Fallback legacy: wrapper .exe (pu? contenere path assoluti della build).
                start = new ProcessStartInfo(exe, $"--host {host} --port {port} --disable-web-ui")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(exe) ?? localAppData
                };
            }
            start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

            // Argos Translate legge i modelli da ARGOS_PACKAGES_DIR. La cartella
            // predefinita del profilo può essere un junction rotto: usiamo sempre
            // una cartella controllata dall'app, anche nell'edizione installata.
            var configuredModels = string.IsNullOrWhiteSpace(Settings.ArgosPackagesDirectory)
                ? null
                : Environment.ExpandEnvironmentVariables(Settings.ArgosPackagesDirectory.Trim());
            var activeModels = LocalRuntimeLocator.ResolvePackagesDirectory(configuredModels, isPortable);
            LocalRuntimeLocator.EnsurePackagesDirectory(activeModels);
            start.EnvironmentVariables["ARGOS_PACKAGES_DIR"] = activeModels;
            AppendLog($"Cartella modelli Argos attiva: {activeModels}");

            _translationProcess = Process.Start(start);
            var process = _translationProcess;
            AppendLog(process is null
                ? "Avvio automatico del servizio di traduzione locale non riuscito."
                : isPortable
                    ? "Servizio locale portable avviato automaticamente in background."
                    : "Servizio di traduzione locale avviato automaticamente in background.");
        }
        catch (Exception ex)
        {
            AppendLog($"Impossibile avviare il motore di traduzione locale: {ex.Message}. " +
                      "Controlla che l'antivirus non blocchi Python/LibreTranslate e usa 'Ripara motore locale' in Impostazioni.", "ERROR");
            return false;
        }

        // Il primo avvio caricamento dei modelli può richiedere qualche secondo.
        for (var attempt = 0; attempt < 12; attempt++)
        {
            await Task.Delay(1000).ConfigureAwait(false);
            var check = await LanguageCatalog.QueryAsync(baseUrl, 1000).ConfigureAwait(false);
            if (check.TranslationServiceReachable) return true;
        }

        AppendLog("Il motore di traduzione locale si sta avviando ma non risponde ancora. " +
                  "Attendi qualche secondo; se il problema continua usa 'Ripara motore locale' nelle Impostazioni (Log e errori).", "WARN");
        return false;
    }

    /// <summary>Host e porta configurati: il probe e l'avvio del servizio devono coincidere.</summary>
    private static (string Host, int Port) ParseLocalEndpoint(string baseUrl)
    {
        if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
            return (uri.Host, uri.Port > 0 ? uri.Port : 5000);
        return ("127.0.0.1", 5000);
    }

    private async Task LoadLanguageOptionsAsync()
    {
        if (_languageRefreshRunning || _disposed) return;
        _languageRefreshRunning = true;
        try
        {
            if (!LocalRuntimeRepairService.HasUsableRuntime())
                await RepairLocalRuntimeAsync(automatic: true).ConfigureAwait(false);
            await PortableModelInstaller.EnsureReadyAsync(message => AppendLog(message)).ConfigureAwait(false);
            await EnsureLocalTranslationServiceAsync().ConfigureAwait(false);

            var ocrTags = LanguageCatalog.GetOcrLanguageTags();
            var available = await LanguageCatalog.QueryAsync(
                Settings.LocalTranslateBaseUrl, Settings.TranslationTimeoutMs).ConfigureAwait(false);

            var allowOnline = Settings.AllowOnlineFallbackForMissingLanguages;
            var signature = $"{allowOnline}|{string.Join(',', ocrTags)}|{Settings.LocalTranslateBaseUrl}";
            var previous = _lastAvailableLanguages;
            var changed = previous is null
                || previous.TranslationServiceReachable != available.TranslationServiceReachable
                || !previous.SourceCodes.SetEquals(available.SourceCodes)
                || !previous.TargetCodes.SetEquals(available.TargetCodes)
                || !string.Equals(_lastLanguageSignature, signature, StringComparison.Ordinal);

            _lastAvailableLanguages = available;
            OnPropertyChanged(nameof(LanguageInstallCounts));
            _lastLanguageSignature = signature;
            (_provider as CompositeTranslationProvider)?.UpdateLanguages(available.SourceCodes, available.TargetCodes);

            var currentSource = Settings.SourceLanguage;
            var currentTarget = Settings.TargetLanguage;

            var onlineNote = allowOnline
                ? "Le 8 lingue senza modello usano il fallback online (testo inviato online)."
                : "Le 8 lingue senza modello richiedono l'opzione online nelle impostazioni.";
            var hint = available.TranslationServiceReachable
                ? $"{LanguageCatalog.TotalCount} lingue selezionabili · {available.TargetCodes.Count} destinazioni locali pronte. {onlineNote}"
                : $"{LanguageCatalog.TotalCount} lingue selezionabili · servizio locale non raggiungibile, avvio automatico in corso. {onlineNote}";

            if (changed)
            {
                var sources = LanguageCatalog.BuildSourceOptions(ocrTags, available, currentSource, allowOnline);
                var targets = LanguageCatalog.BuildTargetOptions(ocrTags, available, currentTarget, allowOnline);
                IsRefreshingLanguageOptions = true;
                Dispatch(() =>
                {
                    SourceLanguageOptions = new ObservableCollection<LanguageOption>(sources);
                    TargetLanguageOptions = new ObservableCollection<LanguageOption>(targets);

                    // La sostituzione della collection non tocca il binding SelectedValue,
                    // ma reimpostiamo i valori per sicurezza (una selezione sopravvissuta
                    // a un Clear può essere stata riportata al primo elemento).
                    Settings.SourceLanguage = currentSource;
                    Settings.TargetLanguage = currentTarget;
                    LanguageHint = hint;
                    IsRefreshingLanguageOptions = false;
                });
                AppendLog(available.TranslationServiceReachable
                    ? $"Modelli locali aggiornati: {available.TargetCodes.Count} destinazioni pronte."
                    : "Servizio locale non raggiungibile: le lingue restano selezionabili con avvisi sui modelli.");
            }
            else
            {
                Dispatch(() => LanguageHint = hint);
            }
        }
        finally
        {
            _languageRefreshRunning = false;
        }
    }

    /// <summary>True mentre ricarichiamo le combo: evita di risalvare la selezione vecchia.</summary>
    public bool IsRefreshingLanguageOptions
    {
        get => _isRefreshingLanguageOptions;
        private set
        {
            if (_isRefreshingLanguageOptions == value) return;
            _isRefreshingLanguageOptions = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Salva le lingue scelte nella colonna sinistra e le applica senza riavviare
    /// l'applicazione né interrompere la cattura dei sottotitoli.
    /// </summary>
    public void SaveLanguageSettings()
    {
        if (IsRefreshingLanguageOptions) return;
        _settingsService.Save(Settings);
        _pipeline?.ApplyLanguageSettings();
        // Le opzioni non dipendono dalla lingua selezionata: non ricaricarle qui,
        // altrimenti il ripristino della SelectedValue può risembrare SelectionChanged.
        AppendLog("Lingue aggiornate in tempo reale (nessun riavvio dell'app).");
    }

    /// <summary>
    /// Applica subito il monitor scelto: se la cattura non è ancora a schermo
    /// intero la attiva; altrimenti salva e, se necessario, riavvia la pipeline
    /// affinché la nuova area di cattura venga usata.
    /// </summary>
    private void ApplyMonitorSelection()
    {
        if (_suppressCaptureModeAutoSwitch || _refreshingDevices) return;
        if (Settings.SelectedMonitorIndex < 0 || Settings.SelectedMonitorIndex >= Monitors.Count) return;

        var monitor = Monitors[Settings.SelectedMonitorIndex];
        if (Settings.CaptureMode != CaptureMode.FullScreen)
        {
            Settings.CaptureMode = CaptureMode.FullScreen;
            OnPropertyChanged(nameof(CaptureSource));
            OnPropertyChanged(nameof(Settings));
            SaveAndRestartIfRunning("Cattura su schermo intero attivata dalla scelta del monitor.");
            return;
        }

        _settingsService.Save(Settings);
        if (IsRunning)
            SaveAndRestartIfRunning($"Monitor di cattura impostato su {monitor.Name}.");
        else
            AppendLog($"Monitor selezionato: {monitor.Name}.");
    }

    /// <summary>Scegliere una finestra attiva subito la cattura della finestra di gioco.</summary>
    public void SelectGameWindow()
    {
        if (_suppressCaptureModeAutoSwitch || Settings.CaptureMode == CaptureMode.GameWindow) return;
        Settings.CaptureMode = CaptureMode.GameWindow;
        OnPropertyChanged(nameof(CaptureSource));
        OnPropertyChanged(nameof(Settings));
        SaveAndRestartIfRunning("Cattura della finestra di gioco attivata dalla scelta della finestra.");
    }

    /// <summary>Salva volume e velocità della voce senza interrompere la frase in corso.</summary>
    public void SaveVoiceSettings()
    {
        Settings.VoiceVolume = Math.Clamp(Settings.VoiceVolume, 0, 100);
        Settings.VoiceRate = Math.Clamp(Settings.VoiceRate, 50, 200);
        _settingsService.Save(Settings);
    }

    /// <summary>Salva le impostazioni modificate dal pannello di controllo.</summary>
    public void SaveSettings() => _settingsService.Save(Settings);

    /// <summary>Applica le impostazioni di cattura/OCR modificate dal pannello.</summary>
    public void ApplyCaptureSettings()
    {
        SaveAndRestartIfRunning("Impostazioni di cattura e OCR aggiornate.");
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Applica le impostazioni del servizio di traduzione modificate dal pannello.</summary>
    public void ApplyTranslationSettings()
    {
        _settingsService.Save(Settings);
        _provider = CreateProvider();
        if (IsRunning)
        {
            Stop();
            Start();
        }
        AppendLog("Impostazioni di traduzione aggiornate.");
    }

    private void SaveAndRestartIfRunning(string message)
    {
        AppendLog(message);
        _settingsService.Save(Settings);
        if (!IsRunning) return;
        Stop();
        Start();
    }

    /// <summary>
    /// Quando la traduzione è già attiva, una nuova selezione deve essere visibile subito
    /// nell'overlay, senza aspettare che OCR trovi testo in quella zona.
    /// </summary>
    private void ShowSelectedRegionPreview(CaptureRegionConfig region)
    {
        var area = ResolveArea();
        if (area.Width <= 0 || area.Height <= 0) return;

        _overlayPreviewTimer?.Stop();
        _overlay.SetTargetArea(area);
        _overlay.ApplySettings();
        if (!_overlay.IsVisible)
        {
            _overlay.Show();
            WindowCaptureExclusion.Exclude(_overlay);
        }

        _overlay.ShowTranslation(
            "Area selezionata. Quando appare testo, qui vedrai la traduzione in italiano.",
            IsRunning
                ? $"{region.Name}: in attesa di testo…"
                : $"{region.Name}: premi AVVIA TRADUZIONE per iniziare.",
            Settings.ShowOriginalAndTranslation,
            region.Id,
            region.Name,
            region.Muted,
            ModeLabel(region.MuteMode));

        if (IsRunning) return;

        // Se la traduzione non è attiva mostriamo comunque il riquadro per qualche
        // secondo: serve a confermare subito che la selezione è stata salvata.
        _overlayPreviewTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _overlayPreviewTimer.Tick -= HideIdleOverlayPreview;
        _overlayPreviewTimer.Tick += HideIdleOverlayPreview;
        _overlayPreviewTimer.Start();
    }

    private void HideIdleOverlayPreview(object? sender, EventArgs e)
    {
        _overlayPreviewTimer?.Stop();
        if (IsRunning) return;
        _overlay.ClearTranslations();
        _overlay.Hide();
    }

    private CaptureRegionConfig? ResolveRegion(object? parameter) => parameter switch
    {
        CaptureRegionConfig config => config,
        int index => GetRegion(index),
        string id => Settings.CaptureRegions.FirstOrDefault(r =>
            string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(r.Name, id, StringComparison.OrdinalIgnoreCase)),
        _ => null
    };

    /// <summary>
    /// Per l'eliminazione non usiamo il nome: due riquadri con lo stesso nome
    /// porterebbero a togliere quello sbagliato. Valgono solo riferimento e ID.
    /// </summary>
    private CaptureRegionConfig? ResolveRegionForDeletion(object? parameter) => parameter switch
    {
        CaptureRegionConfig config when Settings.CaptureRegions.Contains(config) => config,
        string id => Settings.CaptureRegions.FirstOrDefault(r =>
            string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase)),
        _ => null
    };

    private CaptureRegionConfig? GetRegion(int index)
        => index >= 0 && index < Settings.CaptureRegions.Count ? Settings.CaptureRegions[index] : null;

    private static string ModeLabel(RegionMuteMode mode) => mode switch
    {
        RegionMuteMode.SoloVoce => "solo voce",
        RegionMuteMode.Blocca => "blocca",
        RegionMuteMode.Accoda => "accoda",
        _ => "solo voce"
    };

    /// <summary>Inizializza i tasti rapidi quando la finestra principale ha un handle.</summary>
    public void InitializeHotkeys(IntPtr hwnd)
    {
        _hotkeyHwnd = hwnd;
        RefreshHotkeys();
        if (Settings.QuickControlAlwaysVisible) Dispatch(ShowQuickControl);
    }

    private void RefreshHotkeys()
    {
        _hotkeys?.Dispose();
        _hotkeys = null;

        if (!Settings.HotkeysEnabled || _hotkeyHwnd == IntPtr.Zero) return;

        _hotkeys = new GlobalHotkeyService();
        var attached = _hotkeys.Attach(
            _hotkeyHwnd,
            index => ToggleRegionMute(GetRegion(index)),
            index => SelectRegion(GetRegion(index)),
            index => CycleRegionMode(GetRegion(index)),
            index => RemoveRegion(GetRegion(index)),
            ToggleQuickControl,
            OpenControlPanel);

        AppendLog(attached
            ? $"Tasti rapidi attivi: {_hotkeys.RegisteredCount} combinazioni (F1–F8, Ctrl+Shift+P/D)."
            : "Tasti rapidi non registrati: le combinazioni sono occupate da altre applicazioni.");
    }

    /// <summary>Apre (o porta in primo piano) il pannello di controllo completo.</summary>
    public void OpenControlPanel()
    {
        Dispatch(() =>
        {
            if (_controlPanel is null)
            {
                var window = new ControlPanelWindow(this);
                window.SourceInitialized += (_, _) => WindowCaptureExclusion.Exclude(window);
                window.Closed += (_, _) =>
                {
                    WindowCaptureExclusion.Restore(window);
                    _controlPanel = null;
                };
                _controlPanel = window;
            }

            _controlPanel.Show();
            if (_controlPanel.WindowState == WindowState.Minimized)
                _controlPanel.WindowState = WindowState.Normal;
            _controlPanel.Activate();
        });
    }

    /// <summary>Apre la finestra dedicata alla scelta del dispositivo audio di uscita.</summary>
    public void OpenAudioDeviceWindow()
    {
        Dispatch(() =>
        {
            var window = new AudioDeviceWindow(this) { Owner = Application.Current.MainWindow };
            window.SourceInitialized += (_, _) => WindowCaptureExclusion.Exclude(window);
            window.Closed += (_, _) => WindowCaptureExclusion.Restore(window);
            window.ShowDialog();
        });
    }

    /// <summary>Apre la finestra per scegliere posizione e dimensioni dell'overlay delle traduzioni.</summary>
    public void OpenOverlayGeometryWindow()
    {
        Dispatch(() =>
        {
            var window = new OverlayGeometryWindow(this) { Owner = Application.Current.MainWindow };
            window.SourceInitialized += (_, _) => WindowCaptureExclusion.Exclude(window);
            window.Closed += (_, _) => WindowCaptureExclusion.Restore(window);
            window.ShowDialog();
        });
    }

    /// <summary>Applica la geometria personalizzata dell'overlay e la salva.</summary>
    public void SetOverlayGeometry(double left, double top, double width, double height)
    {
        _overlay.ApplyCustomGeometry(left, top, width, height);
        _settingsService.Save(Settings);
        AppendLog($"Overlay personalizzato: X={left:0}, Y={top:0}, larghezza={width:0}, altezza={height:0}.");
    }

    /// <summary>Mostra o nasconde il pannello di controllo rapido in-game.</summary>
    public void ToggleQuickControl()
    {
        Dispatch(() =>
        {
            if (_quickControl is { IsVisible: true }) HideQuickControl();
            else ShowQuickControl();
        });
    }

    private void ShowQuickControl()
    {
        if (_quickControl is null)
        {
            var window = new QuickControlWindow(this);
            window.SourceInitialized += (_, _) => WindowCaptureExclusion.Exclude(window);
            window.Closed += (_, _) =>
            {
                WindowCaptureExclusion.Restore(window);
                _quickControl = null;
                OnPropertyChanged(nameof(QuickControlVisible));
            };
            _quickControl = window;
        }

        _quickControl.Show();
        _quickControl.Activate();
        OnPropertyChanged(nameof(QuickControlVisible));
    }

    public void HideQuickControl()
    {
        if (_quickControl is not { IsVisible: true }) return;
        _quickControl.Hide();
        OnPropertyChanged(nameof(QuickControlVisible));
    }

    public bool IsPreviewSpeaking
    {
        get => _isPreviewSpeaking;
        private set
        {
            if (_isPreviewSpeaking == value) return;
            _isPreviewSpeaking = value;
            OnPropertyChanged(nameof(IsPreviewSpeaking));
            Dispatch(() => { TestVoiceCommand.RaiseCanExecuteChanged(); StopVoicePreviewCommand.RaiseCanExecuteChanged(); });
        }
    }

    /// <summary>Anteprima voce con le impostazioni correnti.</summary>
    private async Task TestVoiceAsync()
    {
        if (IsPreviewSpeaking) return;
        var deviceName = SelectedAudioOutputDevice?.Name ?? "predefinito di Windows";
        IsPreviewSpeaking = true;
        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        try
        {
            _previewSpeech.SetOutputDevice(_speechOutputDevice);
            _previewSpeech.SetPlayOnAllDevices(Settings.PlayOnAllAudioDevices);
            _previewSpeech.SetVoice(Settings.TtsVoiceName);
            var sample = BuildVoiceSample(Settings.TargetLanguage);
            AppendLog($"Prova voce: {Settings.TtsVoiceName ?? "predefinita"} ({deviceName}).");
            await _previewSpeech.SpeakAsync(new SpeechRequest(
                sample, Settings.VoiceVolume, Settings.VoiceRate, Settings.VoicePitch, Settings.VoiceStyle),
                _previewCts.Token);
            AppendLog("Prova voce completata.");
        }
        catch (OperationCanceledException)
        {
            AppendLog("Prova voce interrotta.");
        }
        catch (Exception ex)
        {
            AppendLog($"Prova voce non riuscita su {deviceName}: {ex.Message}");
        }
        finally
        {
            IsPreviewSpeaking = false;
        }
    }

    private void StopVoicePreview()
    {
        _previewCts?.Cancel();
        _previewSpeech.Stop();
    }

    private static string BuildVoiceSample(string? targetLanguage)
    {
        var lang = (targetLanguage ?? "").ToLowerInvariant();
        if (lang.StartsWith("it")) return "Questa ? una prova della voce selezionata per i sottotitoli tradotti.";
        if (lang.StartsWith("en")) return "This is a test of the selected voice for translated subtitles.";
        if (lang.StartsWith("es")) return "Esta es una prueba de la voz seleccionada para los subt?tulos traducidos.";
        if (lang.StartsWith("fr")) return "Ceci est un test de la voix s?lectionn?e pour les sous-titres traduits.";
        if (lang.StartsWith("de")) return "Dies ist ein Test der ausgew?hlten Stimme f?r ?bersetzte Untertitel.";
        if (lang.StartsWith("pt")) return "Este ? um teste da voz selecionada para as legendas traduzidas.";
        return "Questa ? una prova della voce selezionata. This is a voice preview test.";
    }

    /// <summary>Riascolta manualmente l'ultima frase, senza venire bloccato dall'anti-ripetizione.</summary>
    private async Task ReplayLastVoiceAsync()
    {
        string? text;
        string? regionId;
        lock (_speechHistoryGate)
        {
            text = _lastSpokenText;
            regionId = _lastSpokenRegionId;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            AppendLog("Riascolto non disponibile: nessuna frase è stata ancora letta.");
            return;
        }

        if (!Settings.VoiceEnabled && !_forceVoice)
        {
            AppendLog("Riascolto non eseguito: attiva prima 'Leggi i sottotitoli a voce'.");
            return;
        }

        await SpeakSafeAsync(text, regionId, allowRepeat: true);
        AppendLog("Ultima frase riascoltata.");
    }

    private void ToggleSystemMute()
    {
        try
        {
            var device = SelectedAudioOutputDevice;
            var muted = !SystemMuted;
            _systemVolumeController.SetMute(muted, device is { VolumeAvailable: true } ? device.Id : null);
            SystemMuted = muted;
            AppendLog(muted ? "Muto audio di sistema attivato." : "Muto audio di sistema disattivato.");
        }
        catch (Exception ex)
        {
            AppendLog($"Impossibile cambiare il muto audio: {ex.Message}");
        }
    }

    private void ToggleRegions() => UseCaptureRegions = !UseCaptureRegions;

    public void SelectRegion(CaptureRegionConfig? region)
    {
        if (region is null)
        {
            // Nessuna selezione disponibile: il comando "Crea / modifica"
            // comporta come "Aggiungi riquadro" invece di non fare nulla.
            AddRegion();
            return;
        }
        var index = Settings.CaptureRegions.IndexOf(region);
        if (index < 0) return;

        var area = ResolveArea();
        if (area.Width <= 0 || area.Height <= 0)
        {
            AppendLog("Selezione riquadro impossibile: area di cattura non valida.");
            return;
        }

        Dispatch(() =>
        {
            var selector = new RegionSelectorWindow(area, Settings.CaptureRegions, index,
                r => DeleteRegion(r, askConfirmation: false))
            {
                Owner = Application.Current.MainWindow
            };
            if (selector.ShowDialog() != true) return;

            Settings.UseCaptureRegions = true;
            OnPropertyChanged(nameof(UseCaptureRegions));
            OnPropertyChanged(nameof(CaptureSource));
            OnPropertyChanged(nameof(RegionsSummary));
            SaveAndRestartIfRunning($"Riquadro '{region.Name}' selezionato: {region.Coordinates}.");
            ShowSelectedRegionPreview(region);
        });
    }

    public void ToggleRegionMute(CaptureRegionConfig? region)
    {
        if (region is null) return;

        region.Muted = !region.Muted;
        _settingsService.Save(Settings);
        OnPropertyChanged(nameof(RegionsSummary));
        _overlay.UpdateRegionState(region.Id, region.Name, region.Muted, ModeLabel(region.MuteMode));

        if (region.Muted)
        {
            if (string.Equals(_speakingRegionId, region.Id, StringComparison.OrdinalIgnoreCase))
            {
                _speech.Stop();
                _speakingRegionId = null;
            }
            AppendLog($"Riquadro '{region.Name}' silenziato ({ModeLabel(region.MuteMode)}).");
            return;
        }

        AppendLog($"Riquadro '{region.Name}' riattivato.");
        if (region.MuteMode == RegionMuteMode.Accoda &&
            _pendingSpeech.TryGetValue(region.Id, out var queue) && queue.Count > 0)
        {
            SpeakQueueAsync(region.Id);
        }
    }

    public void SetRegionMute(CaptureRegionConfig? region, bool muted)
    {
        if (region is null || region.Muted == muted) return;
        ToggleRegionMute(region);
    }

    public void SetRegionEnabled(CaptureRegionConfig? region, bool enabled)
    {
        if (region is null || region.Enabled == enabled) return;
        region.Enabled = enabled;
        OnPropertyChanged(nameof(RegionsSummary));
        SaveAndRestartIfRunning($"Riquadro '{region.Name}' {(enabled ? "attivato" : "disattivato")}.");
    }

    public void RenameRegion(CaptureRegionConfig? region, string name)
    {
        if (region is null || string.IsNullOrWhiteSpace(name)) return;
        region.Name = name.Trim();
        _settingsService.Save(Settings);
        _overlay.UpdateRegionState(region.Id, region.Name, region.Muted, ModeLabel(region.MuteMode));
    }

    public void CycleRegionMode(CaptureRegionConfig? region)
    {
        if (region is null) return;
        var modes = Enum.GetValues<RegionMuteMode>();
        var current = Array.IndexOf(modes, region.MuteMode);
        region.MuteMode = modes[(current + 1) % modes.Length];
        _settingsService.Save(Settings);
        _overlay.UpdateRegionState(region.Id, region.Name, region.Muted, ModeLabel(region.MuteMode));
        AppendLog($"Riquadro '{region.Name}': modalità muto {ModeLabel(region.MuteMode)}.");
    }

    public void SetRegionMode(CaptureRegionConfig? region, RegionMuteMode mode)
    {
        if (region is null || region.MuteMode == mode) return;
        region.MuteMode = mode;
        _settingsService.Save(Settings);
        _overlay.UpdateRegionState(region.Id, region.Name, region.Muted, ModeLabel(mode));
        AppendLog($"Riquadro '{region.Name}': modalità muto {ModeLabel(mode)}.");
    }

    public void RemoveRegion(CaptureRegionConfig? region)
    {
        if (region is null) return;
        region.Enabled = false;
        region.Muted = false;
        _pendingSpeech.Remove(region.Id);
        ForgetSpeechHistory(region.Id);
        _overlay.RemoveRegionEntry(region.Id);
        _settingsService.Save(Settings);
        OnPropertyChanged(nameof(RegionsSummary));
        AppendLog($"Riquadro '{region.Name}' disattivato (la selezione resta salvata).");
    }

    /// <summary>
    /// Elimina davvero una selezione: la toglie dall'elenco persistente, abbassa
    /// RegionCount prima di salvare (altrimenti EnsureCaptureRegions la ricrea) e
    /// azzera lo stato di pipeline/overlay/voce. Le altre selezioni non cambiano.
    /// </summary>
    public void DeleteRegion(CaptureRegionConfig? region, bool askConfirmation = true)
    {
        if (_updateApplyRunning || _languageInstallRunning)
        {
            AppendLog("Eliminazione non consentita durante un aggiornamento o l'installazione delle lingue.");
            return;
        }
        if (region is null)
        {
            MessageBox.Show(Application.Current.MainWindow,
                "Scegli prima la selezione da eliminare.", "Elimina selezione",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var index = Settings.CaptureRegions.IndexOf(region);
        if (index < 0) return;

        if (askConfirmation)
        {
            var confirm = MessageBox.Show(Application.Current.MainWindow,
                $"Eliminare la selezione '{region.Name}' ({region.Coordinates})?\n\n" +
                "Le altre selezioni restano invariate. Questa operazione non è annullabile.",
                "Elimina selezione", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;
        }

        var id = region.Id;
        var name = region.Name;
        var previousCount = Settings.RegionCount;
        Settings.CaptureRegions.RemoveAt(index);
        Settings.RegionCount = Settings.CaptureRegions.Count;

        try
        {
            _settingsService.Save(Settings);
        }
        catch (Exception ex)
        {
            Settings.CaptureRegions.Insert(index, region);
            Settings.RegionCount = previousCount;
            OnPropertyChanged(nameof(Regions));
            OnPropertyChanged(nameof(RegionCount));
            MessageBox.Show(Application.Current.MainWindow,
                $"Selezione non eliminata: {ex.Message}", "Elimina selezione",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _pendingSpeech.Remove(id);
        ForgetSpeechHistory(id);
        if (string.Equals(_speakingRegionId, id, StringComparison.OrdinalIgnoreCase))
        {
            _speech.Stop();
            _speakingRegionId = null;
        }
        _overlay.RemoveRegionEntry(id);

        OnPropertyChanged(nameof(Regions));
        OnPropertyChanged(nameof(RegionCount));
        OnPropertyChanged(nameof(RegionsSummary));
        if (IsRunning)
        {
            Stop();
            Start();
        }
        AppendLog($"Selezione '{name}' eliminata e salvata in {_settingsService.SettingsPath}.");
    }

    private void AddRegion()
    {
        if (Settings.CaptureRegions.Count >= 12)
        {
            AppendLog("Numero massimo di riquadri (12) raggiunto.");
            return;
        }

        Settings.RegionCount++;
        Settings.EnsureCaptureRegions();
        OnPropertyChanged(nameof(RegionCount));
        OnPropertyChanged(nameof(Regions));
        OnPropertyChanged(nameof(RegionsSummary));
        _settingsService.Save(Settings);
        SelectRegion(Settings.CaptureRegions[^1]);
    }

    private void QueueSpeech(string regionId, string text)
    {
        if (!_pendingSpeech.TryGetValue(regionId, out var queue))
        {
            queue = new Queue<string>();
            _pendingSpeech[regionId] = queue;
        }
        queue.Enqueue(text);
        while (queue.Count > 30) queue.Dequeue();
    }

    private void EnqueueSpeech(string text, string? regionId, bool allowRepeat = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _speechQueue.Enqueue(new SpeechQueueItem(text.Trim(), regionId, allowRepeat));
        _speechSignal.Release();
    }

    /// <summary>
    /// Mette in coda l'analisi del consiglio senza toccare la pipeline di
    /// traduzione: se arriva una battuta nuova, quella precedente viene sostituita.
    /// </summary>
    private void RequestAdvice(string source, string translated, string regionId, string regionName, bool muted)
    {
        if (!Settings.GameAdviceEnabled) return;

        var gameName = SelectedGameWindow?.Title ?? Settings.SelectedWindowTitle;
        lock (_adviceGate)
        {
            _pendingAdvice = (source, translated, regionId, regionName, muted, gameName);
            if (_adviceWorkerRunning) return;
            _adviceWorkerRunning = true;
        }

        _ = Task.Run(AdviceWorkerAsync);
    }

    private Task AdviceWorkerAsync()
    {
        while (true)
        {
            (string Source, string Translated, string RegionId, string RegionName, bool Muted, string? GameName) request;
            lock (_adviceGate)
            {
                if (_pendingAdvice is null)
                {
                    _adviceWorkerRunning = false;
                    return Task.CompletedTask;
                }

                request = _pendingAdvice.Value;
                _pendingAdvice = null;
            }

            try
            {
                var advice = _adviceService.Analyze(
                    request.Source, request.Translated, request.GameName, request.RegionId);
                if (advice is null) continue;

                Dispatch(() =>
                {
                    if (!Settings.GameAdviceEnabled) return;

                    LastAdviceText = $"[{request.RegionName}] {advice.Text}";
                    _overlay.ShowAdvice(request.RegionId, advice.Text);

                    if (!request.Muted && Settings.SpeakGameAdvice &&
                        (Settings.VoiceEnabled || _forceVoice))
                    {
                        // Chiave separata: il consiglio non sostituisce la traduzione
                        // nella coda vocale e viene letto soltanto dopo di essa.
                        EnqueueSpeech(advice.Text, request.RegionId + ":advice");
                    }
                });
            }
            catch (Exception ex)
            {
                Dispatch(() => AppendLog($"Consiglio di gioco non disponibile: {ex.Message}", "WARN"));
            }
        }
    }

    private async Task SpeechWorkerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await _speechSignal.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            if (!_speechQueue.TryDequeue(out var item)) continue;

            // Coalesce backlog: keep newest per region when queue grows too much.
            if (_speechQueue.Count > 8)
            {
                var latest = new Dictionary<string, SpeechQueueItem>(StringComparer.OrdinalIgnoreCase);
                latest[item.RegionId ?? string.Empty] = item;
                while (_speechQueue.TryDequeue(out var next))
                    latest[next.RegionId ?? string.Empty] = next;
                // drain signal excess
                while (_speechSignal.CurrentCount > 0 && _speechSignal.Wait(0)) { }
                foreach (var v in latest.Values)
                    await SpeakNowAsync(v, ct).ConfigureAwait(false);
                continue;
            }

            await SpeakNowAsync(item, ct).ConfigureAwait(false);
        }
    }

    private async Task SpeakNowAsync(SpeechQueueItem item, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(item.Text)) return;
        if (!item.AllowRepeat && IsRepeatSpeech(item.Text, item.RegionId)) return;
        _speakingRegionId = item.RegionId;
        try
        {
            await _speech.SpeakAsync(new SpeechRequest(item.Text, Settings.VoiceVolume, Settings.VoiceRate, Settings.VoicePitch, Settings.VoiceStyle), ct)
                .ConfigureAwait(false);
            if (!item.AllowRepeat) RememberSpeech(item.Text, item.RegionId);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Dispatch(() =>
            {
                VoiceStatus = new ComponentStatus(ComponentState.Errore, ex.Message);
                AppendLog($"Voce: {ex.Message}");
            });
        }
        finally
        {
            if (string.Equals(_speakingRegionId, item.RegionId, StringComparison.OrdinalIgnoreCase))
                _speakingRegionId = null;
        }
    }

    private void SpeakQueueAsync(string regionId)
    {
        if (!_pendingSpeech.TryGetValue(regionId, out var queue)) return;
        while (queue.Count > 0)
        {
            if (queue.TryDequeue(out var text))
                EnqueueSpeech(text, regionId);
        }
    }

    private void ToggleVoice() => VoiceEnabled = !VoiceEnabled;

    private void EvaluateVoiceStatus()
    {
        if (!Settings.VoiceEnabled)
        {
            VoiceStatus = new ComponentStatus(ComponentState.Disabilitato, "Disattivata");
            return;
        }

        VoiceStatus = _speech.VoiceName is not null
            ? new ComponentStatus(ComponentState.Pronto, $"Voce: {_speech.VoiceName}")
            : new ComponentStatus(ComponentState.Avviso, "Nessuna voce italiana installata in Windows");
    }

    private Task SpeakSafeAsync(string text, string? regionId = null, bool allowRepeat = false)
    {
        // Legacy callers: enqueue to preserve ordering and avoid overlapping playback.
        EnqueueSpeech(text, regionId, allowRepeat);
        return Task.CompletedTask;
    }

    private bool IsRepeatSpeech(string text, string? regionId)
    {
        lock (_speechHistoryGate)
        {
            var key = regionId ?? string.Empty;
            if (_lastSpokenByRegion.TryGetValue(key, out var previous) &&
                string.Equals(previous, text, StringComparison.Ordinal))
                return true;

            return string.Equals(text, _lastSpokenText, StringComparison.Ordinal) &&
                   string.Equals(regionId, _lastSpokenRegionId, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void RememberSpeech(string text, string? regionId)
    {
        lock (_speechHistoryGate)
        {
            _lastSpokenByRegion[regionId ?? string.Empty] = text;
            _lastSpokenRegionId = regionId;
        }
        LastSpokenText = text;
    }

    private void ForgetSpeechHistory(string regionId)
    {
        bool clearLast;
        lock (_speechHistoryGate)
        {
            _lastSpokenByRegion.Remove(regionId);
            clearLast = string.Equals(_lastSpokenRegionId, regionId, StringComparison.OrdinalIgnoreCase);
            if (clearLast) _lastSpokenRegionId = null;
        }
        if (clearLast) LastSpokenText = null;
    }

    private void ClearSpeechHistory()
    {
        lock (_speechHistoryGate)
        {
            _lastSpokenByRegion.Clear();
            _lastSpokenRegionId = null;
        }
        LastSpokenText = null;
    }

    private void Start()
    {
        if (_pipeline is { IsRunning: true }) return;

        ScreenRect area = ResolveArea();
        if (area.Width <= 0 || area.Height <= 0)
        {
            CaptureStatus = new ComponentStatus(ComponentState.Errore, "Area di cattura non valida");
            StatusText = "Errore: seleziona una sorgente valida";
            return;
        }

        _provider = CreateProvider();
        _pipeline = new TranslationPipeline(Settings, _provider);
        HookPipeline(_pipeline);

        var (overlayArea, showOverlay, forceVoice) = ResolveOverlayFallback(area);
        _forceVoice = forceVoice;
        _overlayPreviewTimer?.Stop();
        _overlay.SetEditMode(false);
        _overlay.SetTargetArea(overlayArea);
        _overlay.ApplySettings();
        if (showOverlay) _overlay.Show(); else _overlay.Hide();

        // Evita che OCR legga l'interfaccia dell'app o l'overlay quando la cattura è l'intero monitor.
        WindowCaptureExclusion.Exclude(Application.Current.MainWindow);
        WindowCaptureExclusion.Exclude(_overlay);
        if (_controlPanel is not null) WindowCaptureExclusion.Exclude(_controlPanel);
        if (_quickControl is not null) WindowCaptureExclusion.Exclude(_quickControl);

        SubtitleCount = 0;
        TranslationCount = 0;
        LastSourceText = "—";
        LastTranslatedText = "—";
        _overlay.ClearTranslations();
        _pendingSpeech.Clear();
        _speakingRegionId = null;
        ClearSpeechHistory();

        _pipeline.Start(Monitors.ToList(), Windows.ToList());
        IsRunning = true;
        StatusText = "Traduzione avviata";
        AppendLog(Settings.UseCaptureRegions
            ? $"Pipeline avviata su {Settings.CaptureRegions.Count(r => r.Enabled)} riquadri attivi."
            : "Pipeline avviata: cattura reale → OCR di Windows → traduzione locale → overlay.");
    }

    private void Stop()
    {
        WindowCaptureExclusion.Restore(Application.Current.MainWindow);
        WindowCaptureExclusion.Restore(_overlay);
        if (_controlPanel is not null) WindowCaptureExclusion.Restore(_controlPanel);
        if (_quickControl is not null) WindowCaptureExclusion.Restore(_quickControl);

        _pipeline?.Stop();
        _pipeline = null;
        _speech.Stop();
        _speakingRegionId = null;
        _overlayPreviewTimer?.Stop();
        _overlay.SetEditMode(false);
        _overlay.ClearTranslations();
        _overlay.Hide();
        _pendingSpeech.Clear();
        ClearSpeechHistory();

        IsRunning = false;
        StatusText = "Interrotto";
        AppendLog("Traduzione interrotta.");
    }

    private ScreenRect ResolveArea() => GameWindowResolver.ResolveArea(
        Settings.CaptureMode,
        Settings.SelectedMonitorIndex,
        Settings.SelectedWindowHandle,
        Settings.SelectedWindowPid,
        Settings.SelectedWindowTitle,
        Monitors,
        Windows);

    private (ScreenRect Area, bool ShowOverlay, bool ForceVoice) ResolveOverlayFallback(ScreenRect sourceArea)
    {
        // Il fallback serve solo quando l'overlay non può essere composto sopra il gioco
        // (schermo intero esclusivo). Nella cattura della finestra di gioco l'overlay è
        // sempre visibile: "Solo voce" non deve nasconderlo.
        if (Settings.CaptureMode != CaptureMode.FullScreen)
        {
            if (Settings.OverlayFallback != OverlayFallback.SoloAvviso)
                AppendLog("Overlay sempre attivo con la finestra di gioco: fallback schermo intero ignorato.");
            return (sourceArea, true, false);
        }

        switch (Settings.OverlayFallback)
        {
            case OverlayFallback.SoloVoce:
                AppendLog("Fallback attivo: overlay disattivato, traduzione solo vocale.");
                return (sourceArea, false, true);

            case OverlayFallback.MonitorSecondario:
                var secondary = FindSecondaryMonitor();
                if (secondary is not null)
                {
                    AppendLog($"Fallback attivo: overlay spostato su {secondary.Name}.");
                    return (secondary.Bounds, true, false);
                }
                AppendLog("Monitor secondario non disponibile: overlay mantenuto sul monitor di gioco.");
                return (sourceArea, true, false);

            case OverlayFallback.SecondaryMonitorAndVoice:
                var secondaryVoice = FindSecondaryMonitor();
                if (secondaryVoice is not null)
                {
                    AppendLog($"Fallback attivo: overlay su {secondaryVoice.Name} + lettura vocale forzata.");
                    return (secondaryVoice.Bounds, true, true);
                }
                AppendLog("Monitor secondario non disponibile: lettura vocale forzata.");
                return (sourceArea, true, true);

            case OverlayFallback.SoloAvviso:
            default:
                return (sourceArea, true, false);
        }
    }

    private MonitorInfo? FindSecondaryMonitor()
        => Settings.CaptureMode == CaptureMode.FullScreen
            ? Monitors.FirstOrDefault(m => m.Index != Settings.SelectedMonitorIndex)
            : Monitors.FirstOrDefault(m => !m.IsPrimary);

    private void HookPipeline(TranslationPipeline pipeline)
    {
        pipeline.CaptureStatusChanged += (_, s) => Dispatch(() => CaptureStatus = s);
        pipeline.OcrStatusChanged += (_, s) => Dispatch(() => OcrStatus = s);
        pipeline.TranslationStatusChanged += (_, s) => Dispatch(() => TranslationStatus = s);
        pipeline.ErrorOccurred += (_, message) => Dispatch(() => AppendLog(message));

        pipeline.SubtitleRecognized += (_, args) => Dispatch(() =>
        {
            SubtitleCount++;
            LastSourceText = $"[{args.RegionName}] {args.Text}";
        });

        pipeline.Translated += (_, args) => Dispatch(() =>
        {
            TranslationCount++;
            LastTranslatedText = $"[{args.RegionName}] {args.Translated}";
            StatusText = "Traduzione attiva";

            var region = Settings.CaptureRegions.FirstOrDefault(r =>
                string.Equals(r.Id, args.RegionId, StringComparison.OrdinalIgnoreCase));
            var muted = region?.Muted ?? false;
            var mode = region?.MuteMode ?? RegionMuteMode.SoloVoce;
            var name = string.IsNullOrWhiteSpace(args.RegionName)
                ? region?.Name ?? "Riquadro"
                : args.RegionName;

            _overlay.ShowTranslation(
                args.Source,
                args.Translated,
                Settings.ShowOriginalAndTranslation,
                args.RegionId,
                name,
                muted,
                ModeLabel(mode));

            // Il consiglio viene calcolato dopo la traduzione e non la rallenta.
            RequestAdvice(args.Source, args.Translated, args.RegionId, name, muted);

            if (!Settings.VoiceEnabled && !_forceVoice) return;

            if (muted)
            {
                if (mode == RegionMuteMode.Accoda) QueueSpeech(args.RegionId, args.Translated);
                return;
            }

            EnqueueSpeech(args.Translated, args.RegionId);
        });
    }

    private void ToggleOverlayEdit()
    {
        _overlay.SetEditMode(!_overlay.IsEditMode);
        AppendLog(_overlay.IsEditMode
            ? "Overlay sbloccato: trascina il riquadro per spostarlo, usa l'angolo per ridimensionarlo."
            : "Overlay bloccato e trasparente ai click.");
    }

    private void OpenSettings()
    {
        AppendLog("Apertura impostazioni…");
        var draft = Settings.Clone();
        var pendingBefore = Settings.PendingAudioDeviceName;
        SettingsWindow window;
        try
        {
            window = new SettingsWindow(draft, ResolveArea, device => _ = ConnectAudioDeviceAsync(device))
            {
                Owner = Application.Current.MainWindow
            };
        }
        catch (Exception ex)
        {
            AppendLog($"Errore creazione finestra impostazioni: {ex}", "ERROR");
            return;
        }
        if (window.ShowDialog() != true)
        {
            AppendLog("Impostazioni chiuse senza salvataggio.");
            return;
        }

        Settings.CopyFrom(draft);
        Settings.PendingAudioDeviceName = pendingBefore;
        Settings.EnsureCaptureRegions();
        _settingsService.Save(Settings);
        _overlay.ApplySettings();
        if (!Settings.GameAdviceEnabled)
        {
            lock (_adviceGate) _pendingAdvice = null;
            _overlay.ClearAdvice();
            LastAdviceText = "Consigli di gioco disattivati.";
        }
        if (!_speech.SetVoice(Settings.TtsVoiceName))
            AppendLog("Voce TTS richiesta non disponibile: uso quella predefinita.");
        _speech.SetPlayOnAllDevices(Settings.PlayOnAllAudioDevices);
        ApplyAudioOutputDevice(SelectedAudioOutputDevice);
        _ = RefreshAudioDevicesAsync();
        EvaluateVoiceStatus();
        OnPropertyChanged(string.Empty);
        OnPropertyChanged(nameof(RegionCount));
        OnPropertyChanged(nameof(Regions));
        OnPropertyChanged(nameof(RegionsSummary));
        RefreshHotkeys();
        if (Settings.CheckForUpdatesOnStartup) StartUpdateTimer();
        else { _updateTimer?.Dispose(); _updateTimer = null; }
        UpdateStatusText = $"Versione {CurrentVersion} — prossimo controllo tra {Math.Clamp(Settings.UpdateCheckIntervalHours, 1, 168)} ore.";

        _provider = CreateProvider();
        _pipeline?.UpdateProvider(_provider);
        _pipeline?.ApplyLanguageSettings();
        _ = LoadLanguageOptionsAsync();

        AppendLog("Impostazioni salvate e applicate senza riavvio.");
    }

    private async Task<bool> RepairLocalRuntimeAsync(bool automatic = false)
    {
        if (_runtimeRepairRunning) return false;
        if (LocalRuntimeRepairService.HasUsableRuntime()) return true;
        if (automatic && _runtimeRepairAttempted) return false;
        _runtimeRepairAttempted = true;
        _runtimeRepairRunning = true;
        _languageInstallStatus = "Riparazione del motore locale in corso…";
        OnPropertyChanged(nameof(LanguageInstallStatus));
        try
        {
            AppendLog("Motore locale assente: ripristino automatico dal pacchetto ufficiale in corso…");
            StopTranslationProcess();
            var progress = new Progress<string>(message => AppendLog(message));
            var result = await new LocalRuntimeRepairService()
                .RepairAsync(Settings.GitHubToken, progress, CancellationToken.None)
                .ConfigureAwait(false);
            _autoStartAttempted = false;
            _languageInstallStatus = result.Repaired
                ? "Motore locale ripristinato: riprova l'installazione delle lingue."
                : result.Message;
            AppendLog(result.Message, result.Repaired ? "INFO" : "WARN");
            return result.Repaired;
        }
        catch (Exception ex)
        {
            _languageInstallStatus = $"Riparazione del motore locale non riuscita: {ex.Message}";
            AppendLog(_languageInstallStatus, "ERROR");
            return false;
        }
        finally
        {
            _runtimeRepairRunning = false;
            OnPropertyChanged(nameof(LanguageInstallStatus));
            OnPropertyChanged(nameof(CanInstallLanguages));
        }
    }

    private void OpenDiagnostic()
    {
        try
        {
            AppendLog("Apertura log e console errori…");
            var window = new DiagnosticWindow
            {
                Owner = Application.Current.MainWindow
            };
            window.Show();
        }
        catch (Exception ex)
        {
            AppendLog($"Errore apertura diagnostica: {ex}", "ERROR");
        }
    }

    private ITranslationProvider CreateProvider()
    {
        var timeout = Math.Clamp(Settings.TranslationTimeoutMs, 500, 30000);
        var provider = new CompositeTranslationProvider(
            new LibreTranslateProvider(Settings.LocalTranslateBaseUrl, timeout),
            new OnlineTranslationProvider(Math.Max(8000, timeout)),
            () => Settings.AllowOnlineFallbackForMissingLanguages);
        if (_lastAvailableLanguages is not null)
            provider.UpdateLanguages(_lastAvailableLanguages.SourceCodes, _lastAvailableLanguages.TargetCodes);
        return provider;
    }

    private async Task TestTranslationAsync()
    {
        TranslationStatus = new ComponentStatus(ComponentState.Attesa, "Verifica del servizio locale in corso…");
        try
        {
            var context = new TranslationContext(Settings.SourceLanguage, Settings.TargetLanguage,
                Array.Empty<string>(), Array.Empty<string>(), null);
            var result = await _provider.TranslateAsync("Hello world", context, CancellationToken.None);
            TranslationStatus = new ComponentStatus(ComponentState.Pronto,
                $"{result.ProviderName} — esito: {result.TranslatedText}");
            AppendLog($"Verifica traduzione riuscita: 'Hello world' → '{result.TranslatedText}' ({result.ProviderName}).");
        }
        catch (Exception ex)
        {
            TranslationStatus = new ComponentStatus(ComponentState.Errore, ex.Message);
            AppendLog($"Verifica traduzione non riuscita: {ex.Message}", "ERROR");
        }
    }

    private void StartUpdateTimer()
    {
        _updateTimer?.Dispose();
        var hours = Math.Clamp(Settings.UpdateCheckIntervalHours, 1, 168);
        var interval = TimeSpan.FromHours(hours);
        _updateTimer = new System.Threading.Timer(
            _ => { _ = CheckForUpdatesAsync(true, true); }, null, interval, interval);
    }

    public async Task CheckForUpdatesAsync(bool showWindowIfAvailable, bool silentErrors)
    {
        if (_disposed || _updateCheckRunning) return;
        _updateCheckRunning = true;

        try
        {
            UpdateStatus = new ComponentStatus(ComponentState.Attivo, "Verifica in corso");
            UpdateStatusText = "Verifica aggiornamenti in corso…";

            var result = await _updateService.CheckAsync(Settings.GitHubToken).ConfigureAwait(false);
            if (!result.Success)
            {
                var message = result.ErrorMessage ?? "Errore sconosciuto durante la verifica.";
                UpdateStatus = new ComponentStatus(ComponentState.Errore, message);
                UpdateStatusText = "Verifica aggiornamenti non riuscita";
                AppendLog($"Controllo aggiornamenti non riuscito: {message}", "ERROR");
                if (!silentErrors)
                    AppendLog("L'app continua a funzionare normalmente. Controlla la connessione o il token GitHub in Impostazioni > Aggiornamenti.");
                return;
            }

            Settings.LastUpdateCheckUtc = DateTime.UtcNow;
            _settingsService.Save(Settings);

            var update = result.AvailableUpdate;
            if (update is null)
            {
                UpdateStatus = new ComponentStatus(ComponentState.Pronto, result.StatusMessage);
                UpdateStatusText = result.StatusMessage;
                AppendLog(result.StatusMessage);
                return;
            }

            UpdateStatus = new ComponentStatus(ComponentState.Avviso, $"Disponibile versione {update.Version}");
            UpdateStatusText = $"Nuova versione {update.Version} disponibile";
            AppendLog($"Nuova versione disponibile: {update.Version}. Asset: {update.Asset.Name}.");

            if (string.Equals(Settings.SkippedVersion, update.Version, StringComparison.OrdinalIgnoreCase))
            {
                AppendLog($"Versione {update.Version} ignorata su richiesta dell'utente.");
                return;
            }

            if (showWindowIfAvailable)
                Dispatch(() => ShowUpdateWindow(update));
        }
        catch (Exception ex)
        {
            UpdateStatus = new ComponentStatus(ComponentState.Errore, ex.Message);
            UpdateStatusText = "Verifica aggiornamenti non riuscita";
            AppendLog($"Controllo aggiornamenti interrotto: {ex.Message}", "ERROR");
        }
        finally
        {
            _updateCheckRunning = false;
        }
    }

    private void ShowUpdateWindow(UpdateInfo info)
    {
        if (_updateWindow is { IsLoaded: true })
        {
            _updateWindow.Activate();
            return;
        }

        var window = new UpdateWindow(info, this)
        {
            Owner = Application.Current.MainWindow
        };
        window.SourceInitialized += (_, _) => WindowCaptureExclusion.Exclude(window);
        window.Closed += (_, _) =>
        {
            WindowCaptureExclusion.Restore(window);
            if (ReferenceEquals(_updateWindow, window)) _updateWindow = null;
        };
        _updateWindow = window;
        window.Show();
    }

    public async Task ApplyUpdateAsync(UpdateInfo info, IProgress<string>? progress)
    {
        if (_updateApplyRunning) return;
        _updateApplyRunning = true;
        OnPropertyChanged(nameof(CanInstallLanguages));
        var reporting = progress ?? new Progress<string>(_ => { });

        try
        {
            UpdateStatus = new ComponentStatus(ComponentState.Attivo, "Download aggiornamento");
            UpdateStatusText = "Download e verifica dell'aggiornamento…";

            var delta = new DeltaUpdateService();
            // Se il runtime locale manca (installazione EXE vecchia senza Python),
            // il solo delta non lo aggiungerebbe: si scarica il pacchetto completo,
            // che include il motore di traduzione e ripara l'installazione.
            var result = HasLocalRuntime()
                ? await delta.ApplyAsync(
                        info, Settings.GitHubToken, Settings.UpdateManifestUrl, reporting, CancellationToken.None)
                    .ConfigureAwait(false)
                : new DeltaApplyResult(false,
                    "Motore di traduzione locale assente: si usa il pacchetto completo per installarlo.", 0, 0);

            if (!result.Applied)
            {
                // Nessun manifest per questo canale: si usa comunque il pacchetto
                // completo già pubblicato, con SHA256 e rollback esistenti.
                reporting.Report($"{result.Message} Si usa il pacchetto completo.");
                await _updateService.DownloadAndApplyAsync(info, Settings.GitHubToken, reporting).ConfigureAwait(false);
            }
            else
            {
                reporting.Report(result.Message);
            }

            // Chiude anche LibreTranslate: i file sotto Runtime\LibreTranslate
            // altrimenti resterebbero bloccati durante la sostituzione.
            StopTranslationProcess();
            _settingsService.Save(Settings);
            AppendLog($"Aggiornamento {info.Version} scaricato e verificato. Riavvio in corso…");
            Dispatch(() => Application.Current.Shutdown());
        }
        catch (Exception ex)
        {
            UpdateStatus = new ComponentStatus(ComponentState.Errore, ex.Message);
            UpdateStatusText = "Aggiornamento non riuscito";
            AppendLog($"Aggiornamento non riuscito: {ex.Message}");
            throw;
        }
        finally
        {
            _updateApplyRunning = false;
            OnPropertyChanged(nameof(CanInstallLanguages));
        }
    }

    public void IgnoreUpdate(string version)
    {
        Settings.SkippedVersion = version;
        _settingsService.Save(Settings);
        AppendLog($"Aggiornamento {version} ignorato. Sarà riproposto alla versione successiva.");
        UpdateStatusText = $"Versione {version} ignorata";
        UpdateStatus = new ComponentStatus(ComponentState.Disabilitato, UpdateStatusText);
    }

    private void Dispatch(Action action)
    {
        var app = Application.Current;
        if (app is null) return;
        if (app.Dispatcher.CheckAccess()) action();
        else app.Dispatcher.BeginInvoke(action);
    }

    private void AppendLog(string message, string level = "INFO")
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        DiagnosticLogService.Write(message, level);
        Dispatch(() =>
        {
            LogEntries.Insert(0, line);
            while (LogEntries.Count > 80) LogEntries.RemoveAt(LogEntries.Count - 1);
        });
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public void Dispose()
    {
        if (_disposed) return;
        Stop();
        StopTranslationProcess();
        StopPendingDeviceWatch();
        _pendingDeviceTimer = null;
        _languageRefreshTimer?.Stop();
        _languageRefreshTimer = null;
        _deviceRefreshTimer?.Stop();
        _deviceRefreshTimer = null;
        _overlayPreviewTimer?.Stop();
        _overlayPreviewTimer = null;
        _updateTimer?.Dispose();
        _updateTimer = null;
        _updateWindow?.Close();
        _hotkeys?.Dispose();
        _controlPanel?.Close();
        _quickControl?.Close();
        _overlay.Close();
        _speech.Dispose();
        _disposed = true;
    }
}







