using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.App.Services;

/// <summary>
/// Avvia e raggiunge il servizio locale di assistenza, che gira in un processo
/// separato avviato dallo stesso eseguibile con l'argomento --server. Il client
/// non conosce la password: riceve solo un token di sessione dal servizio.
/// </summary>
public static class BackendHost
{
    private const string HealthPath = "/api/health";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HttpClient HealthClient = new(new SocketsHttpHandler
    {
        UseProxy = false,
        ConnectTimeout = TimeSpan.FromSeconds(1),
        AllowAutoRedirect = false
    })
    {
        Timeout = TimeSpan.FromSeconds(1.5)
    };

    private static string? _baseUrl;

    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GameTranslatorIT",
        "Server");

    public static string EndpointPath => Path.Combine(DataDirectory, "endpoint.json");

    public static async Task EnsureRunningAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await GetBaseUrlAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Write($"Servizio assistenza non avviato: {ex.Message}", "WARN");
        }
    }

    public static async Task<string> GetBaseUrlAsync(CancellationToken cancellationToken = default)
    {
        if (_baseUrl is not null && await IsHealthyAsync(_baseUrl, cancellationToken).ConfigureAwait(false))
            return _baseUrl;

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_baseUrl is not null && await IsHealthyAsync(_baseUrl, cancellationToken).ConfigureAwait(false))
                return _baseUrl;

            var existing = TryReadBaseUrl();
            if (existing is not null && await IsHealthyAsync(existing, cancellationToken).ConfigureAwait(false))
            {
                _baseUrl = existing;
                return existing;
            }

            StartServer();
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
                var url = TryReadBaseUrl();
                if (url is not null && await IsHealthyAsync(url, cancellationToken).ConfigureAwait(false))
                {
                    _baseUrl = url;
                    return url;
                }
            }

            throw new BackendException("Servizio di assistenza non disponibile. Riprova tra poco.");
        }
        finally
        {
            Gate.Release();
        }
    }

    private static void StartServer()
    {
        var executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable) ||
            string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            executable = Path.Combine(AppContext.BaseDirectory, "GameTranslatorIT.App.exe");
        }

        if (!File.Exists(executable))
            throw new BackendException("Servizio di assistenza non disponibile: eseguibile non trovato.");

        try
        {
            var start = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "--server",
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(start);
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Write($"Avvio del servizio assistenza non riuscito: {ex.Message}", "ERROR");
            throw new BackendException("Impossibile avviare il servizio di assistenza. Riprova tra poco.");
        }
    }

    private static string? TryReadBaseUrl()
    {
        try
        {
            if (!File.Exists(EndpointPath)) return null;
            var info = JsonSerializer.Deserialize<EndpointInfo>(
                File.ReadAllText(EndpointPath), ApiJson.Options);
            if (info is null || info.Port <= 0 || info.Port > 65535) return null;
            return $"http://127.0.0.1:{info.Port}";
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> IsHealthyAsync(string baseUrl, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await HealthClient.GetAsync(baseUrl + HealthPath, cancellationToken)
                .ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}
