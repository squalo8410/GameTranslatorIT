using System.IO;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.Media.Core;
using Windows.Media.Render;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;

namespace GameTranslatorIT.Tts;

/// <summary>Voice installata in Windows, selezionabile dall'interfaccia.</summary>
public sealed record SpeechVoice(string Name, string Language)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Language) ? Name : $"{Name} ({Language})";
    public override string ToString() => DisplayName;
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

        public void DisposePlayback()
        {
            SourceNode?.Dispose();
            SourceNode = null;
            MediaSource?.Dispose();
            MediaSource = null;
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

    /// <summary>Voce selezionata, se presente nel sistema.</summary>
    public string? VoiceName { get; private set; }

    /// <summary>Dispositivo di uscita usato quando non è attiva la riproduzione multipla.</summary>
    public string? OutputDeviceName => _outputDevice?.Name;

    /// <summary>Tutte le voci installate in Windows, non solo quelle italiane.</summary>
    public static IReadOnlyList<SpeechVoice> GetInstalledVoices()
    {
        try
        {
            return SpeechSynthesizer.AllVoices
                .Select(v => new SpeechVoice(v.DisplayName, v.Language))
                .OrderBy(v => v.DisplayName, StringComparer.OrdinalIgnoreCase)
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
            var italianVoices = GetInstalledVoices()
                .Where(v => v.Language.StartsWith("it", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (italianVoices.Count == 0)
            {
                var first = GetInstalledVoices().FirstOrDefault();
                VoiceName = first?.Name;
                return first is not null;
            }

            VoiceName = italianVoices[0].Name;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Legge il testo a voce alta. Una nuova frase interrompe la precedente.</summary>
    public async Task SpeakAsync(string text, int volume, int rate)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ItalianSpeechService));
        var clean = NormalizeText(text);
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

        // Sintesi una sola volta, poi si riusa l'audio per ogni uscita attiva.
        byte[] audioBytes;
        using (var synthesizer = new SpeechSynthesizer())
        {
            if (voice is not null) synthesizer.Voice = voice;
            synthesizer.Options.AudioVolume = Math.Clamp(volume / 100.0, 0, 1);
            // Leggermente più lento del valore grezzo: rende la lettura più chiara.
            var speakingRate = Math.Clamp((rate / 100.0) * 0.92, 0.5, 1.5);
            synthesizer.Options.SpeakingRate = speakingRate;
            synthesizer.Options.AudioPitch = 1.0;

            var ssml = BuildSsml(clean, voice?.Language, speakingRate);
            SpeechSynthesisStream stream;
            try
            {
                stream = await synthesizer.SynthesizeSsmlToStreamAsync(ssml);
            }
            catch
            {
                stream = await synthesizer.SynthesizeTextToStreamAsync(clean);
            }

            using (stream)
                audioBytes = await ReadAllBytesAsync(stream).ConfigureAwait(false);
        }

        var created = 0;
        string? lastError = null;
        foreach (var device in targets)
        {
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
                target.SourceNode.AddOutgoingConnection(target.Output);
                target.Graph.Start();
                created++;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }
        }

        if (created == 0)
            throw new InvalidOperationException(lastError
                ?? "Nessun dispositivo di uscita audio disponibile per la voce.");
    }

    private static string NormalizeText(string text)
    {
        var clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (clean.Contains("  ", StringComparison.Ordinal))
            clean = clean.Replace("  ", " ", StringComparison.Ordinal);
        // Piccole pause aiutano la scansione senza cambiare il significato.
        clean = clean.Replace("...", "…")
            .Replace("…", ", ")
            .Replace(":", ", ")
            .Replace(";", ", ");
        return clean.Trim();
    }

    private static string BuildSsml(string text, string? language, double rate)
    {
        var lang = string.IsNullOrWhiteSpace(language) ? "it-IT" : language;
        var escaped = System.Security.SecurityElement.Escape(text) ?? string.Empty;
        var ratePercent = Math.Clamp((int)Math.Round((rate - 1.0) * 100), -30, 20);
        var rateAttr = ratePercent == 0 ? "0%" : $"{ratePercent:+0;-0}%";
        return $"<speak version='1.0' xml:lang='{lang}'><prosody rate='{rateAttr}' pitch='default'>{escaped}</prosody></speak>";
    }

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

        var target = new OutputTarget
        {
            Key = key,
            Graph = graph,
            Output = outputResult.DeviceOutputNode
        };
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

    /// <summary>Interrompe la frase in corso mantenendo i grafici audio pronti.</summary>
    private void StopPlayback()
    {
        lock (_gate)
        {
            foreach (var target in _targets.Values)
                target.DisposePlayback();
        }
    }

    /// <summary>Interrompe subito la frase in corso e rilascia i dispositivi audio.</summary>
    public void Stop()
    {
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
    }
}
