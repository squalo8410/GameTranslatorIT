using System.Globalization;
using System.Text;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Core;
using Windows.Media.Render;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace GameTranslatorIT.Tts;

/// <summary>Voce installata in Windows, selezionabile dall'interfaccia.</summary>
public sealed record SpeechVoice(string Name, string Language, VoiceGender Gender)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Language) ? Name : $"{Name} ({Language})";
    public string LanguageName
    {
        get
        {
            try { return CultureInfo.GetCultureInfo(Language).DisplayName; }
            catch { return Language; }
        }
    }
    public string GenderLabel => Gender switch
    {
        VoiceGender.Female => "Femminile",
        VoiceGender.Male => "Maschile",
        _ => "Non specificato"
    };
    public override string ToString() => DisplayName;
}

public sealed record SpeechRequest(
    string Text,
    int Volume,
    int Rate,
    int Pitch = 0,
    string? Style = null);

public static class VoiceSpeedPresets
{
    public static int ToRate(string? preset) => preset switch
    {
        "VerySlow" => 65,
        "Slow" => 80,
        "Normal" => 100,
        "Fast" => 125,
        "VeryFast" => 150,
        _ => 100
    };
}

/// <summary>
/// Sintesi vocale reale tramite Windows.Media.SpeechSynthesis. L'audio viene
/// instradato sull'uscita selezionata, su tutte le uscite attive (se richiesto)
/// oppure su quella predefinita di Windows.
/// </summary>
public sealed class ItalianSpeechService : IDisposable
{
    private sealed class OutputTarget : IDisposable
    {
        public required string Key { get; init; }
        public required AudioGraph Graph { get; init; }
        public required AudioDeviceOutputNode Output { get; init; }
        public MediaSourceAudioInputNode? SourceNode { get; set; }
        public MediaSource? MediaSource { get; set; }
        public TaskCompletionSource<bool>? Completion { get; set; }

        public void DisposePlayback()
        {
            SourceNode?.Dispose();
            SourceNode = null;
            MediaSource?.Dispose();
            MediaSource = null;
            Completion?.TrySetResult(true);
            Completion = null;
        }

        public void Dispose()
        {
            DisposePlayback();
            Output.Dispose();
            Graph.Dispose();
        }
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, OutputTarget> _targets = new(StringComparer.OrdinalIgnoreCase);
    private DeviceInformation? _outputDevice;
    private bool _playOnAllDevices;
    private bool _disposed;
    private CancellationTokenSource? _playbackCts;

    /// <summary>Voce selezionata, se presente nel sistema.</summary>
    public string? VoiceName { get; private set; }

    /// <summary>Dispositivo di uscita usato quando non e attiva la riproduzione multipla.</summary>
    public string? OutputDeviceName => _outputDevice?.Name;

    public static bool SupportsPitch => true;
    public static bool SupportsStyle => false; // Windows.Media.SpeechSynthesis non espone stili per voce.
    public static IReadOnlyList<string> AvailableStyles { get; } = new[] { "Default" };

    /// <summary>Tutte le voci installate in Windows.</summary>
    public static IReadOnlyList<SpeechVoice> GetInstalledVoices()
    {
        try
        {
            return SpeechSynthesizer.AllVoices
                .Select(v => new SpeechVoice(v.DisplayName, v.Language, v.Gender))
                .OrderBy(v => v.LanguageName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(v => v.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch
        {
            return Array.Empty<SpeechVoice>();
        }
    }

    /// <summary>Imposta l'uscita per le prossime frasi.</summary>
    public void SetOutputDevice(DeviceInformation? device)
    {
        Stop();
        _outputDevice = device;
    }

    /// <summary>Abilita/disabilita la lettura simultanea su tutte le uscite attive.</summary>
    public void SetPlayOnAllDevices(bool enabled)
    {
        if (_playOnAllDevices == enabled) return;
        Stop();
        _playOnAllDevices = enabled;
    }

    /// <summary>Seleziona una voce installata; null o nome sconosciuto ripristina la prima italiana.</summary>
    public bool SetVoice(string? voiceName)
    {
        if (!string.IsNullOrWhiteSpace(voiceName))
        {
            var match = GetInstalledVoices().FirstOrDefault(v =>
                string.Equals(v.Name, voiceName, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                VoiceName = match.Name;
                return true;
            }
        }
        return Initialize();
    }

    /// <summary>Cerca una voce italiana installata in Windows.</summary>
    public bool Initialize()
    {
        try
        {
            var voices = GetInstalledVoices();
            var italian = voices.FirstOrDefault(v => v.Language.StartsWith("it", StringComparison.OrdinalIgnoreCase));
            var first = italian ?? voices.FirstOrDefault();
            VoiceName = first?.Name;
            return first is not null;
        }
        catch
        {
            return false;
        }
    }

    public Task SpeakAsync(string text, int volume, int rate)
        => SpeakAsync(new SpeechRequest(text, volume, rate), CancellationToken.None);

    /// <summary>Legge il testo a voce alta.</summary>
    public async Task SpeakAsync(SpeechRequest request, CancellationToken cancellationToken = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ItalianSpeechService));
        var clean = NormalizeText(request.Text);
        if (string.IsNullOrWhiteSpace(clean)) return;
        if (VoiceName is null && !Initialize())
            throw new InvalidOperationException("Nessuna voce installata in Windows.");

        var voiceInfo = GetInstalledVoices().FirstOrDefault(v =>
            string.Equals(v.Name, VoiceName, StringComparison.OrdinalIgnoreCase));
        var voice = voiceInfo is null
            ? null
            : SpeechSynthesizer.AllVoices.FirstOrDefault(v =>
                string.Equals(v.DisplayName, voiceInfo.Name, StringComparison.OrdinalIgnoreCase));

        var targets = await ResolveTargetsAsync().ConfigureAwait(false);
        StopPlayback();

        byte[] audioBytes;
        var speakingRate = Math.Clamp((request.Rate / 100.0) * 0.92, 0.5, 2.0);
        var pitch = Math.Clamp(request.Pitch, -50, 50);
        using (var synthesizer = new SpeechSynthesizer())
        {
            if (voice is not null) synthesizer.Voice = voice;
            synthesizer.Options.AudioVolume = Math.Clamp(request.Volume / 100.0, 0, 1);
            synthesizer.Options.SpeakingRate = speakingRate;
            synthesizer.Options.AudioPitch = 1.0;

            var ssml = BuildSsml(clean, voice?.Language ?? voiceInfo?.Language, speakingRate, pitch);
            SpeechSynthesisStream stream;
            try { stream = await synthesizer.SynthesizeSsmlToStreamAsync(ssml); }
            catch { stream = await synthesizer.SynthesizeTextToStreamAsync(clean); }

            using (stream)
                audioBytes = await ReadAllBytesAsync(stream).ConfigureAwait(false);
        }

        var created = new List<Task>();
        string? lastError = null;
        _playbackCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ct = _playbackCts.Token;
        foreach (var device in targets)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var target = await GetOrCreateTargetAsync(device).ConfigureAwait(false);
                var mediaSource = MediaSource.CreateFromStream(CreateMemoryStream(audioBytes), "audio/wav");
                var inputResult = await target.Graph.CreateMediaSourceAudioInputNodeAsync(mediaSource);
                if (inputResult.Status != MediaSourceAudioInputNodeCreationStatus.Success)
                {
                    lastError = $"Sorgente audio non creata: {inputResult.Status}";
                    mediaSource.Dispose();
                    continue;
                }

                target.DisposePlayback();
                target.MediaSource = mediaSource;
                target.SourceNode = inputResult.Node;
                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                target.Completion = tcs;
                target.SourceNode.MediaSourceCompleted += (_, _) => tcs.TrySetResult(true);
                target.SourceNode.AddOutgoingConnection(target.Output);
                target.Graph.Start();
                created.Add(tcs.Task);
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }
        }

        if (created.Count == 0)
            throw new InvalidOperationException(lastError
                ?? "Nessun dispositivo di uscita audio disponibile per la voce.");

        using (ct.Register(StopPlayback))
            await Task.WhenAll(created).ConfigureAwait(false);
    }

    private static string NormalizeText(string text)
    {
        var clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (clean.Contains("  ", StringComparison.Ordinal))
            clean = clean.Replace("  ", " ", StringComparison.Ordinal);
        clean = clean.Replace("...", ", ").Replace(":", ", ").Replace(";", ", ");
        return clean.Trim();
    }

    private static string BuildSsml(string text, string? language, double rate, int pitch)
    {
        var lang = string.IsNullOrWhiteSpace(language) ? "it-IT" : language;
        var escaped = System.Security.SecurityElement.Escape(text) ?? string.Empty;
        var ratePercent = Math.Clamp((int)Math.Round((rate - 1.0) * 100), -40, 60);
        var rateAttr = ratePercent == 0 ? "0%" : $"{ratePercent:+0;-0}%";
        var pitchAttr = pitch == 0 ? "default" : $"{Math.Clamp(pitch, -50, 50):+0;-0}%";
        return $"<speak version='1.0' xml:lang='{EscapeXml(lang)}'><prosody rate='{rateAttr}' pitch='{pitchAttr}'>{escaped}</prosody></speak>";
    }

    private static string EscapeXml(string value) => System.Security.SecurityElement.Escape(value) ?? value;

    private static InMemoryRandomAccessStream CreateMemoryStream(byte[] bytes)
    {
        var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
            writer.FlushAsync().AsTask().GetAwaiter().GetResult();
        }
        stream.Seek(0);
        return stream;
    }

    private static async Task<byte[]> ReadAllBytesAsync(IRandomAccessStream stream)
    {
        stream.Seek(0);
        var size = stream.Size;
        if (size == 0) return Array.Empty<byte>();
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)size);
        var bytes = new byte[size];
        reader.ReadBytes(bytes);
        return bytes;
    }

    private async Task<IReadOnlyList<DeviceInformation?>> ResolveTargetsAsync()
    {
        if (!_playOnAllDevices) return new DeviceInformation?[] { _outputDevice };
        try
        {
            var devices = await DeviceInformation.FindAllAsync(DeviceClass.AudioRender);
            var active = devices.Where(d => d.IsEnabled).Cast<DeviceInformation?>().ToList();
            return active.Count > 0 ? active : new DeviceInformation?[] { _outputDevice };
        }
        catch
        {
            return new DeviceInformation?[] { _outputDevice };
        }
    }

    private async Task<OutputTarget> GetOrCreateTargetAsync(DeviceInformation? device)
    {
        var key = device?.Id ?? "__default__";
        lock (_gate)
        {
            if (_targets.TryGetValue(key, out var existing)) return existing;
        }

        var settings = new AudioGraphSettings(AudioRenderCategory.Speech);
        if (device is not null) settings.PrimaryRenderDevice = device;
        var graphResult = await AudioGraph.CreateAsync(settings);
        if (graphResult.Status != AudioGraphCreationStatus.Success)
            throw new InvalidOperationException($"AudioGraph non disponibile: {graphResult.Status}");

        var graph = graphResult.Graph;
        var outputResult = await graph.CreateDeviceOutputNodeAsync();
        if (outputResult.Status != AudioDeviceNodeCreationStatus.Success)
        {
            graph.Dispose();
            throw new InvalidOperationException($"Nodo audio di uscita non creato: {outputResult.Status}");
        }

        var target = new OutputTarget { Key = key, Graph = graph, Output = outputResult.DeviceOutputNode };
        lock (_gate)
        {
            if (_targets.TryGetValue(key, out var existing))
            {
                target.Dispose();
                return existing;
            }
            _targets[key] = target;
        }
        return target;
    }

    private void StopPlayback()
    {
        try { _playbackCts?.Cancel(); } catch { }
        lock (_gate)
        {
            foreach (var target in _targets.Values)
                target.DisposePlayback();
        }
    }

    public void Stop()
    {
        StopPlayback();
        lock (_gate)
        {
            foreach (var target in _targets.Values)
                target.Dispose();
            _targets.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _playbackCts?.Dispose();
    }
}
