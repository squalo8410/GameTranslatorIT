using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameTranslatorIT.App.Services;
using GameTranslatorIT.Core.Models;
using GameTranslatorIT.Tts;
using Windows.Media.SpeechSynthesis;
using Microsoft.Win32;

namespace GameTranslatorIT.App.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Func<ScreenRect>? _captureAreaProvider;
    private readonly Action<AudioOutputDevice>? _onDeviceChosen;
    private IReadOnlyList<AudioOutputDevice> _allAudioDevices = Array.Empty<AudioOutputDevice>();
    private IReadOnlyList<SpeechVoice> _allVoices = Array.Empty<SpeechVoice>();
    private readonly ItalianSpeechService _previewSpeech = new();
    private CancellationTokenSource? _previewCts;
    private bool _previewing;

    public SettingsWindow(AppSettings settings, Func<ScreenRect>? captureAreaProvider = null,
        Action<AudioOutputDevice>? onDeviceChosen = null)
    {
        InitializeComponent();
        _settings = settings;
        _captureAreaProvider = captureAreaProvider;
        _onDeviceChosen = onDeviceChosen;

        // Posizionamento esplicito: CenterOwner può aprire la finestra fuori schermo
        // quando la finestra principale è massimizzata o ripristinata fuori area utile.
        var work = SystemParameters.WorkArea;
        Left = Math.Max(work.Left, work.Left + (work.Width - Width) / 2);
        Top = Math.Max(work.Top, work.Top + (work.Height - Height) / 2);
        Topmost = true;
        Loaded += (_, _) =>
        {
            Topmost = false;
            Activate();
        };

        var ocrTags = LanguageCatalog.GetOcrLanguageTags();
        var initial = new AvailableLanguages(new HashSet<string>(), new HashSet<string>(), false);
        SourceLanguageCombo.ItemsSource = LanguageCatalog.BuildSourceOptions(
            ocrTags, initial, settings.SourceLanguage, settings.AllowOnlineFallbackForMissingLanguages);
        TargetLanguageCombo.ItemsSource = LanguageCatalog.BuildTargetOptions(
            ocrTags, initial, settings.TargetLanguage, settings.AllowOnlineFallbackForMissingLanguages);
        OcrLanguageCombo.ItemsSource = LanguageCatalog.BuildOcrOptions(ocrTags, EffectiveOcrTag(settings));

        DataContext = settings;
        GitHubTokenBox.Password = settings.GitHubToken ?? string.Empty;

        OverlayPositionCombo.ItemsSource = Enum.GetValues<OverlayPosition>();
        OverlayFallbackCombo.ItemsSource = new[]
        {
            new OverlayFallbackOption(OverlayFallback.SoloAvviso, "Solo avviso (overlay visibile)"),
            new OverlayFallbackOption(OverlayFallback.MonitorSecondario, "Monitor secondario"),
            new OverlayFallbackOption(OverlayFallback.SecondaryMonitorAndVoice, "Monitor secondario + voce"),
            new OverlayFallbackOption(OverlayFallback.SoloVoce, "Solo voce (overlay nascosto)")
        };
        OverlayFallbackCombo.SelectedValue = settings.OverlayFallback;
        RegionCountCombo.ItemsSource = Enumerable.Range(1, 12).ToArray();

        _allVoices = ItalianSpeechService.GetInstalledVoices();
        VoiceFilterCombo.ItemsSource = BuildVoiceFilters(_allVoices);
        VoiceFilterCombo.SelectedIndex = 0;
        VoiceSpeedPresetCombo.ItemsSource = new[]
        {
            new NamedOption("VerySlow", "Molto lenta"),
            new NamedOption("Slow", "Lenta"),
            new NamedOption("Normal", "Normale"),
            new NamedOption("Fast", "Veloce"),
            new NamedOption("VeryFast", "Molto veloce"),
            new NamedOption("Custom", "Personalizzata")
        };
        SelectNamedOption(VoiceSpeedPresetCombo, settings.VoiceSpeedPreset, "Normal");
        VoiceStyleCombo.ItemsSource = BuildStyleOptions();
        SelectNamedOption(VoiceStyleCombo, settings.VoiceStyle, "Default");
        ApplyVoiceFilter(selectSaved: true);
        UpdateVoiceCapabilityInfo();

        _ = LoadLanguagesAsync(ocrTags);
        _ = LoadAudioDevicesAsync();
        _ = LoadInputDevicesAsync();
    }

    private async Task LoadInputDevicesAsync()
    {
        var devices = await AudioInputDeviceService.GetDevicesAsync();
        await Dispatcher.InvokeAsync(() =>
        {
            AudioInputCombo.ItemsSource = devices;
            AudioInputCombo.SelectedItem = devices.FirstOrDefault(d =>
                                               string.Equals(d.Id, _settings.AudioInputDeviceId, StringComparison.OrdinalIgnoreCase))
                                           ?? devices.FirstOrDefault(d => d.IsDefault)
                                           ?? devices.FirstOrDefault(d => d.IsActive);
        });
    }

    private async Task LoadAudioDevicesAsync()
    {
        var devices = await AudioOutputDeviceService.GetDevicesAsync();

        await Dispatcher.InvokeAsync(() =>
        {
            _allAudioDevices = devices;
            ApplyAudioDeviceFilter();
        });
    }

    private void ApplyAudioDeviceFilter()
    {
        var visible = _settings.ShowOnlyActiveAudioDevices
            ? _allAudioDevices.Where(device => device.IsActive).ToList()
            : _allAudioDevices.ToList();

        AudioOutputCombo.ItemsSource = visible;
        var saved = _settings.AudioOutputDeviceId;
        var savedDevice = saved is null ? null : visible.FirstOrDefault(d =>
            string.Equals(d.Id, saved, StringComparison.OrdinalIgnoreCase));
        AudioOutputCombo.SelectedItem =
            savedDevice
            ?? visible.FirstOrDefault(d => d.IsDefault)
            ?? visible.FirstOrDefault(d => d.IsActive)
            ?? visible.FirstOrDefault();
    }

    private void RefreshAudioDevices_Click(object sender, RoutedEventArgs e)
        => _ = LoadAudioDevicesAsync();

    private void ActiveAudioFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { IsLoaded: true }) ApplyAudioDeviceFilter();
    }

    private sealed record NamedOption(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    private static IReadOnlyList<NamedOption> BuildVoiceFilters(IReadOnlyList<SpeechVoice> voices)
    {
        var list = new List<NamedOption>
        {
            new("All", "Tutte le voci"),
        };
        if (voices.Any(v => v.Gender == VoiceGender.Female)) list.Add(new("Female", "Femminile"));
        if (voices.Any(v => v.Gender == VoiceGender.Male)) list.Add(new("Male", "Maschile"));
        // "Natural/Neural" can only be labeled from real name metadata.
        if (voices.Any(IsNaturalVoice)) list.Add(new("Natural", "Naturali (nome contiene Natural/Neural)"));
        // Style-like presets: only expose when we can map honestly; otherwise keep as speed/behavior presets.
        list.Add(new("Calm", "Calma (preset velocit?)"));
        list.Add(new("Energetic", "Energica (preset velocit?)"));
        list.Add(new("Clear", "Chiara (preset velocit?)"));
        list.Add(new("Fast", "Veloce (preset velocit?)"));
        list.Add(new("Slow", "Lenta (preset velocit?)"));
        // Language groups
        foreach (var lang in voices.Select(v => v.Language).Where(l => !string.IsNullOrWhiteSpace(l)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(l => l))
        {
            string label;
            try { label = $"Lingua: {System.Globalization.CultureInfo.GetCultureInfo(lang).DisplayName} ({lang})"; }
            catch { label = $"Lingua: {lang}"; }
            list.Add(new($"Lang:{lang}", label));
        }
        return list;
    }

    private static bool IsNaturalVoice(SpeechVoice v)
    {
        var n = (v.Name ?? string.Empty);
        return n.Contains("Natural", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Neural", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Online", StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<NamedOption> BuildStyleOptions()
    {
        var styles = new List<NamedOption> { new("Default", "Predefinito") };
        foreach (var s in ItalianSpeechService.AvailableStyles)
        {
            if (string.Equals(s, "Default", StringComparison.OrdinalIgnoreCase)) continue;
            styles.Add(new(s, s));
        }
        return styles;
    }

    private static void SelectNamedOption(ComboBox combo, string? value, string fallback)
    {
        var items = combo.ItemsSource as IEnumerable<NamedOption> ?? combo.Items.OfType<NamedOption>();
        combo.SelectedItem = items.FirstOrDefault(i => string.Equals(i.Value, value, StringComparison.OrdinalIgnoreCase))
                             ?? items.FirstOrDefault(i => string.Equals(i.Value, fallback, StringComparison.OrdinalIgnoreCase))
                             ?? items.FirstOrDefault();
    }

    private string? SelectedVoiceFilter => (VoiceFilterCombo.SelectedItem as NamedOption)?.Value;

    private void ApplyVoiceFilter(bool selectSaved)
    {
        var filter = SelectedVoiceFilter ?? "All";
        IEnumerable<SpeechVoice> filtered = _allVoices;
        if (filter == "Female") filtered = filtered.Where(v => v.Gender == VoiceGender.Female);
        else if (filter == "Male") filtered = filtered.Where(v => v.Gender == VoiceGender.Male);
        else if (filter == "Natural") filtered = filtered.Where(IsNaturalVoice);
        else if (filter.StartsWith("Lang:", StringComparison.OrdinalIgnoreCase))
        {
            var lang = filter.Substring(5);
            filtered = filtered.Where(v => string.Equals(v.Language, lang, StringComparison.OrdinalIgnoreCase));
        }
        // Calm/Energetic/Clear/Fast/Slow are behavior presets, not voice metadata filters.
        var list = filtered.ToList();
        if (list.Count == 0) list = _allVoices.ToList();
        TtsVoiceCombo.ItemsSource = list;

        var targetName = selectSaved ? _settings.TtsVoiceName : (TtsVoiceCombo.SelectedItem as SpeechVoice)?.Name;
        TtsVoiceCombo.SelectedItem = list.FirstOrDefault(v => string.Equals(v.Name, targetName, StringComparison.OrdinalIgnoreCase))
                                     ?? list.FirstOrDefault(v => v.Language.StartsWith("it", StringComparison.OrdinalIgnoreCase))
                                     ?? list.FirstOrDefault();
        UpdateVoiceCapabilityInfo();
    }

    private void VoiceFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var filter = SelectedVoiceFilter ?? "All";
        // Map behavior presets to real speed settings (honest labels).
        switch (filter)
        {
            case "Calm": _settings.VoiceSpeedPreset = "Slow"; _settings.VoiceRate = 85; _settings.VoicePitch = -5; SelectNamedOption(VoiceSpeedPresetCombo, "Slow", "Normal"); break;
            case "Energetic": _settings.VoiceSpeedPreset = "Fast"; _settings.VoiceRate = 130; _settings.VoicePitch = 4; SelectNamedOption(VoiceSpeedPresetCombo, "Fast", "Normal"); break;
            case "Clear": _settings.VoiceSpeedPreset = "Normal"; _settings.VoiceRate = 95; _settings.VoicePitch = 0; SelectNamedOption(VoiceSpeedPresetCombo, "Normal", "Normal"); break;
            case "Fast": _settings.VoiceSpeedPreset = "Fast"; _settings.VoiceRate = VoiceSpeedPresets.ToRate("Fast"); SelectNamedOption(VoiceSpeedPresetCombo, "Fast", "Normal"); break;
            case "Slow": _settings.VoiceSpeedPreset = "Slow"; _settings.VoiceRate = VoiceSpeedPresets.ToRate("Slow"); SelectNamedOption(VoiceSpeedPresetCombo, "Slow", "Normal"); break;
        }
        ApplyVoiceFilter(selectSaved: false);
    }

    private void TtsVoiceCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateVoiceCapabilityInfo();
    }

    private void VoiceSpeedPreset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var preset = (VoiceSpeedPresetCombo.SelectedItem as NamedOption)?.Value ?? "Normal";
        _settings.VoiceSpeedPreset = preset;
        if (!string.Equals(preset, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            _settings.VoiceRate = VoiceSpeedPresets.ToRate(preset);
            VoiceRateSlider.Value = _settings.VoiceRate;
        }
    }

    private void VoiceRateSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        // manual slider move => custom
        _settings.VoiceSpeedPreset = "Custom";
        SelectNamedOption(VoiceSpeedPresetCombo, "Custom", "Custom");
    }

    private void UpdateVoiceCapabilityInfo()
    {
        var voice = TtsVoiceCombo.SelectedItem as SpeechVoice;
        if (voice is null)
        {
            VoiceInfoText.Text = "Nessuna voce di sistema trovata. Installa una voce in Windows (Impostazioni > Ora e lingua > Voce / Sintesi vocale).";
        }
        else
        {
            var natural = IsNaturalVoice(voice) ? " | nome indica voce Natural/Neural" : "";
            VoiceInfoText.Text = $"Voce: {voice.Name} | Lingua: {voice.LanguageName} ({voice.Language}) | Genere: {voice.GenderLabel}{natural}";
        }

        PitchSupportText.Text = ItalianSpeechService.SupportsPitch
            ? "Tono supportato dal motore Windows (SSML prosody pitch)."
            : "Tono non supportato da questo motore: impostazione ignorata.";
        VoicePitchSlider.IsEnabled = ItalianSpeechService.SupportsPitch;

        var styles = ItalianSpeechService.AvailableStyles;
        VoiceStyleCombo.IsEnabled = styles.Count > 1;
        StyleSupportText.Text = styles.Count > 1
            ? "Stili supportati dal motore selezionato."
            : "Il motore Windows.Media.SpeechSynthesis usato dall'app non espone stili voce selezionabili; verr? usata la voce naturale predefinita.";
    }

    private async void TestVoice_Click(object sender, RoutedEventArgs e)
    {
        if (_previewing) return;
        var voice = TtsVoiceCombo.SelectedItem as SpeechVoice;
        if (voice is null)
        {
            MessageBox.Show(this, "Seleziona una voce.", "Prova voce", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _previewing = true;
        TestVoiceButton.IsEnabled = false;
        StopVoiceButton.IsEnabled = true;
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        try
        {
            _settings.TtsVoiceName = voice.Name;
            _settings.VoiceStyle = (VoiceStyleCombo.SelectedItem as NamedOption)?.Value ?? "Default";
            _settings.VoiceSpeedPreset = (VoiceSpeedPresetCombo.SelectedItem as NamedOption)?.Value ?? "Normal";

            // Use selected output from settings.
            var selectedOutput = AudioOutputCombo.SelectedItem as AudioOutputDevice;
            _previewSpeech.SetOutputDevice(selectedOutput?.Device);
            _previewSpeech.SetPlayOnAllDevices(_settings.PlayOnAllAudioDevices);
            _previewSpeech.SetVoice(voice.Name);

            var sample = BuildSampleForLanguage(voice.Language, _settings.TargetLanguage);
            await _previewSpeech.SpeakAsync(new SpeechRequest(
                sample, _settings.VoiceVolume, _settings.VoiceRate, _settings.VoicePitch, _settings.VoiceStyle),
                _previewCts.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Prova voce non riuscita: " + ex.Message, "Prova voce", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _previewing = false;
            TestVoiceButton.IsEnabled = true;
            StopVoiceButton.IsEnabled = true;
        }
    }

    private void StopVoice_Click(object sender, RoutedEventArgs e)
    {
        _previewCts?.Cancel();
        _previewSpeech.Stop();
    }

    private static string BuildSampleForLanguage(string? voiceLanguage, string? targetLanguage)
    {
        var lang = (voiceLanguage ?? targetLanguage ?? "").ToLowerInvariant();
        if (lang.StartsWith("it")) return "Questa ? una prova della voce selezionata per i sottotitoli tradotti.";
        if (lang.StartsWith("en")) return "This is a test of the selected voice for translated subtitles.";
        if (lang.StartsWith("es")) return "Esta es una prueba de la voz seleccionada para los subt?tulos traducidos.";
        if (lang.StartsWith("fr")) return "Ceci est un test de la voix s?lectionn?e pour les sous-titres traduits.";
        if (lang.StartsWith("de")) return "Dies ist ein Test der ausgew?hlten Stimme f?r ?bersetzte Untertitel.";
        if (lang.StartsWith("pt")) return "Este ? um teste da voz selecionada para as legendas traduzidas.";
        return "This is a voice preview test for translated subtitles.";
    }

    private void SelectRegionSetting_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CaptureRegionConfig region) return;
        _settings.EnsureCaptureRegions();

        if (_captureAreaProvider is null)
        {
            MessageBox.Show(this, "Area di cattura non disponibile.", "Selezione riquadro",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var area = _captureAreaProvider();
        if (area.Width <= 0 || area.Height <= 0)
        {
            MessageBox.Show(this, "Seleziona prima un monitor o una finestra valida.", "Selezione riquadro",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var index = _settings.CaptureRegions.IndexOf(region);
        var selector = new RegionSelectorWindow(area, _settings.CaptureRegions, index, deleted =>
        {
            _settings.CaptureRegions.Remove(deleted);
            _settings.RegionCount = _settings.CaptureRegions.Count;
        }) { Owner = this };
        if (selector.ShowDialog() == true)
        {
            _settings.UseCaptureRegions = true;
            SelectionSourceRadio.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
        }
    }

    private void RemoveRegionSetting_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is CaptureRegionConfig region)
            region.Enabled = false;
    }

    private async Task LoadLanguagesAsync(IReadOnlyList<string> ocrTags)
    {
        var available = await LanguageCatalog.QueryAsync(
            _settings.LocalTranslateBaseUrl, _settings.TranslationTimeoutMs);
        var allowOnline = _settings.AllowOnlineFallbackForMissingLanguages;

        // Acquisiamo i valori prima di toccare ItemsSource: il binding SelectedValue
        // è a due vie e, se l'elenco cambia, può riscrivere temporaneamente null.
        var currentSource = _settings.SourceLanguage;
        var currentTarget = _settings.TargetLanguage;
        var currentOcr = EffectiveOcrTag(_settings);

        var sources = LanguageCatalog.BuildSourceOptions(ocrTags, available, currentSource, allowOnline);
        var targets = LanguageCatalog.BuildTargetOptions(ocrTags, available, currentTarget, allowOnline);

        await Dispatcher.InvokeAsync(() =>
        {
            SourceLanguageCombo.ItemsSource = sources;
            TargetLanguageCombo.ItemsSource = targets;
            OcrLanguageCombo.ItemsSource = LanguageCatalog.BuildOcrOptions(ocrTags, currentOcr);
            SourceLanguageCombo.SelectedValue = currentSource;
            TargetLanguageCombo.SelectedValue = currentTarget;
            OcrLanguageCombo.SelectedValue = currentOcr;
            _settings.SourceLanguage = currentSource;
            _settings.TargetLanguage = currentTarget;

            var localTargets = targets.Count(o => o.Installed && !o.OnlineOnly);
            var onlineTargets = targets.Count(o => o.OnlineOnly && o.Installed);
            var onlineNote = allowOnline
                ? "Fallback online ATTIVO: islandese, croato, serbo, macedone, tamil, telugu, gallese e latino inviano il testo a un servizio online."
                : "Fallback online disattivato: le 8 lingue senza modello locale non sono traducibili finché non lo attivi.";

            LanguageInfoText.Text = available.TranslationServiceReachable
                ? $"{LanguageCatalog.TotalCount} lingue selezionabili · {localTargets} destinazioni locali pronte · {onlineTargets} online. Per la sorgente serve un riconoscitore OCR di Windows ({string.Join(", ", ocrTags)}). Con 'Rilevamento automatico' la lingua è indovinata dal testo, mentre la lettura usa la lingua OCR scelta. {onlineNote}"
                : $"LibreTranslate non è raggiungibile: {LanguageCatalog.TotalCount} lingue restano selezionabili, ma i modelli installati non sono verificabili. Avvia il servizio locale per aggiornare gli indicatori. {onlineNote}";
        });
    }

    private static string EffectiveOcrTag(AppSettings settings)
        => !string.Equals(settings.SourceLanguage, "auto", StringComparison.OrdinalIgnoreCase)
            ? settings.SourceLanguage
            : string.IsNullOrWhiteSpace(settings.OcrLanguage) ? "en-US" : settings.OcrLanguage;

    private void OnlineFallback_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _ = LoadLanguagesAsync(LanguageCatalog.GetOcrLanguageTags());
    }

    private void InstallOcrLanguages_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "ms-settings:regionlanguage",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Impossibile aprire le impostazioni di Windows: " + ex.Message,
                "Lingue OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenDiagnostic_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            new DiagnosticWindow { Owner = this }.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Impossibile aprire il log: {ex.Message}", "Log", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StartTranslationWithConsole_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var baseUrl = string.IsNullOrWhiteSpace(_settings.LocalTranslateBaseUrl)
                ? "http://127.0.0.1:5000"
                : _settings.LocalTranslateBaseUrl.Trim();
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
                throw new InvalidOperationException("URL del servizio locale non valido.");

            var appDirectory = AppContext.BaseDirectory;
            var runtime = Path.Combine(appDirectory, "Runtime", "LibreTranslate");
            var portableExe = Path.Combine(runtime, "Scripts", "libretranslate.exe");
            var portablePython = Path.Combine(runtime, "Scripts", "python.exe");
            var launcher = Path.Combine(runtime, "avvia-libretranslate.py");
            var usePython = File.Exists(portablePython) && File.Exists(launcher) && Directory.Exists(Path.Combine(runtime, "Python"));
            var exe = usePython ? portablePython
                : File.Exists(portableExe) ? portableExe
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "GameTranslatorIT", "LibreTranslate", "Scripts", "libretranslate.exe");
            if (!File.Exists(exe))
                throw new FileNotFoundException("Motore LibreTranslate non trovato. Reinstalla con l'ultimo installer o usa la portable.", exe);

            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = false,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            };
            if (usePython)
            {
                start.ArgumentList.Add(launcher);
                start.EnvironmentVariables["PYTHONHOME"] = Path.Combine(runtime, "Python");
            }
            start.ArgumentList.Add("--host");
            start.ArgumentList.Add(uri.Host);
            start.ArgumentList.Add("--port");
            start.ArgumentList.Add(uri.Port.ToString());
            start.ArgumentList.Add("--disable-web-ui");
            start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";

            var models = LocalRuntimeLocator.ResolvePackagesDirectory(
                string.IsNullOrWhiteSpace(_settings.ArgosPackagesDirectory) ? null : _settings.ArgosPackagesDirectory,
                File.Exists(portableExe));
            LocalRuntimeLocator.EnsurePackagesDirectory(models);
            start.EnvironmentVariables["ARGOS_PACKAGES_DIR"] = models;

            Process.Start(start);
            ConsoleHint.Text = "Motore avviato in una finestra console: controlla lì gli errori di LibreTranslate/Argos.";
            DiagnosticLogService.Write("Avviata console del motore di traduzione locale dalla finestra Impostazioni.");
        }
        catch (Exception ex)
        {
            ConsoleHint.Text = $"Avvio console non riuscito: {ex.Message}";
            DiagnosticLogService.Write($"Avvio console traduzione locale non riuscito: {ex.Message}", "ERROR");
            MessageBox.Show(this, ConsoleHint.Text, "Console traduzione", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void RepairRuntime_Click(object sender, RoutedEventArgs e)
    {
        if (LocalRuntimeRepairService.HasUsableRuntime())
        {
            ConsoleHint.Text = "Il motore locale è già presente e completo.";
            return;
        }
        ConsoleHint.Text = "Riparazione del motore locale in corso…";
        try
        {
            var progress = new Progress<string>(message => ConsoleHint.Text = message);
            var result = await new LocalRuntimeRepairService()
                .RepairAsync(_settings.GitHubToken, progress, CancellationToken.None);
            ConsoleHint.Text = result.Message;
            DiagnosticLogService.Write(result.Message, result.Repaired ? "INFO" : "WARN");
        }
        catch (Exception ex)
        {
            ConsoleHint.Text = $"Riparazione non riuscita: {ex.Message}";
            DiagnosticLogService.Write($"Riparazione motore locale non riuscita: {ex.Message}", "ERROR");
            MessageBox.Show(this, ConsoleHint.Text, "Ripara motore locale", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowGitHubToken_Changed(object sender, RoutedEventArgs e)
    {
        GitHubTokenBox.PasswordChar = ShowGitHubTokenCheck.IsChecked == true ? '\0' : '●';
    }

    private void BrowseGlossary_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Seleziona il file glossario",
            Filter = "File di testo (*.txt)|*.txt|Tutti i file (*.*)|*.*",
            CheckFileExists = false
        };

        if (dialog.ShowDialog() == true)
            _settings.GlossaryPath = dialog.FileName;
    }

    protected override void OnClosed(EventArgs e)
    {
        _previewCts?.Cancel();
        _previewSpeech.Dispose();
        _previewCts?.Dispose();
        base.OnClosed(e);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        // ShowDialog restituisce null/false quando DialogResult non è stato impostato:
        // impostarlo esplicitamente può sollevare un'eccezione se la finestra non è
        // ancora entrata nel loop modale. Chiudere è sufficiente per "Annulla".
        Close();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_settings.SourceLanguage) || string.IsNullOrWhiteSpace(_settings.TargetLanguage))
        {
            MessageBox.Show(this,
                "Seleziona una lingua sorgente e una lingua target dagli elenchi.",
                "Lingue non valide", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.Equals(_settings.TargetLanguage, "auto", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this,
                "Il rilevamento automatico può essere usato solo per la lingua sorgente.",
                "Lingue non valide", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.Equals(_settings.SourceLanguage, "auto", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(_settings.OcrLanguage))
                _settings.OcrLanguage = "en-US";
        }
        else
        {
            // Con una sorgente esplicita la lettura OCR segue la lingua scelta.
            _settings.OcrLanguage = _settings.SourceLanguage;
        }

        if (!IsValidHex(TextColorBox.Text) || !IsValidHex(BackgroundColorBox.Text))
        {
            MessageBox.Show(this,
                "I colori devono essere in formato HEX, ad esempio #FFFFFFFF.",
                "Colore non valido", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.EnsureCaptureRegions();
        _settings.SubtitleFontSize = Math.Clamp(_settings.SubtitleFontSize, 16, 64);
        _settings.BackgroundOpacity = Math.Clamp(_settings.BackgroundOpacity, 0, 1);
        _settings.UpdateIntervalMs = Math.Clamp(_settings.UpdateIntervalMs, 100, 2000);
        _settings.OcrSensitivity = Math.Clamp(_settings.OcrSensitivity, 0, 100);
        _settings.VoiceVolume = Math.Clamp(_settings.VoiceVolume, 0, 100);
        _settings.VoiceRate = Math.Clamp(_settings.VoiceRate, 50, 200);
        _settings.VoicePitch = Math.Clamp(_settings.VoicePitch, -50, 50);
        _settings.VoiceSpeedPreset = (VoiceSpeedPresetCombo.SelectedItem as NamedOption)?.Value ?? _settings.VoiceSpeedPreset ?? "Normal";
        _settings.VoiceStyle = (VoiceStyleCombo.SelectedItem as NamedOption)?.Value ?? _settings.VoiceStyle ?? "Default";
        _settings.SystemVolume = Math.Clamp(_settings.SystemVolume, 0, 100);
        _settings.MicrophoneVolume = Math.Clamp(_settings.MicrophoneVolume, 0, 100);
        _settings.TranslationTimeoutMs = Math.Clamp(_settings.TranslationTimeoutMs, 500, 30000);
        _settings.UpdateCheckIntervalHours = Math.Clamp(_settings.UpdateCheckIntervalHours, 1, 168);
        _settings.UpdateManifestUrl = _settings.UpdateManifestUrl?.Trim() ?? string.Empty;
        _settings.LanguageInstallPythonPath = _settings.LanguageInstallPythonPath?.Trim() ?? string.Empty;
        _settings.ArgosPackagesDirectory = _settings.ArgosPackagesDirectory?.Trim() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(_settings.UpdateManifestUrl) &&
            (!Uri.TryCreate(_settings.UpdateManifestUrl, UriKind.Absolute, out var manifestUri) ||
             manifestUri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show(this,
                "L'URL del manifest aggiornamenti deve essere HTTPS (oppure lasciare il campo vuoto).",
                "URL non valido", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _settings.TtsVoiceName = (TtsVoiceCombo.SelectedItem as SpeechVoice)?.Name;
        _settings.AudioInputDeviceId = (AudioInputCombo.SelectedItem as AudioInputDevice)?.Id;
        _settings.GitHubToken = GitHubTokenBox.Password.Trim();

        var audioDevice = AudioOutputCombo.SelectedItem as AudioOutputDevice;
        _settings.AudioOutputDeviceId = audioDevice?.Id;
        if (audioDevice is not null) _onDeviceChosen?.Invoke(audioDevice);
        var usableDeviceId = audioDevice is { VolumeAvailable: true } ? audioDevice.Id : null;

        var microphone = AudioInputCombo.SelectedItem as AudioInputDevice;
        try
        {
            var controller = new SystemVolumeController();
            controller.SetVolume(_settings.SystemVolume, usableDeviceId);
            controller.SetCaptureVolume(_settings.MicrophoneVolume, microphone?.Id);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "Impostazioni salvate, ma il volume audio non è stato applicato: " + ex.Message,
                "Volume audio", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        if (!string.IsNullOrWhiteSpace(_settings.GlossaryPath) && !File.Exists(_settings.GlossaryPath))
        {
            var result = MessageBox.Show(this,
                "Il file glossario specificato non esiste. Salvare comunque le impostazioni?",
                "Glossario non trovato", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
        }

        DialogResult = true;
        Close();
    }

    private static bool IsValidHex(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        try
        {
            _ = ColorConverter.ConvertFromString(value.Trim());
            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed record OverlayFallbackOption(OverlayFallback Value, string Label);
}
