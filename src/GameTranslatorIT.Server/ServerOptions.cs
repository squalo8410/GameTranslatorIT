using System.IO;
using System.Text;

namespace GameTranslatorIT.Server;

/// <summary>
/// Opzioni del servizio locale. I dati restano nel profilo Windows dell'utente:
/// l'aggiornamento dell'app non li tocca e non richiede permessi amministrativi.
/// </summary>
public sealed class ServerOptions
{
    public const int MaxBodyBytes = 20 * 1024 * 1024;
    public const int MaxAttachmentBytes = 4 * 1024 * 1024;
    public const int MaxAttachmentsPerMessage = 3;
    public const int LoginAttemptsPerMinute = 5;
    public const int TicketsPerHour = 20;
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(2);

    public ServerOptions(string dataDirectory, int port, string bindAddress = "127.0.0.1")
    {
        DataDirectory = dataDirectory;
        Port = port;
        BindAddress = bindAddress;
    }

    public string DataDirectory { get; }
    public int Port { get; }
    public string BindAddress { get; }
    public string ServerLogPath => Path.Combine(DataDirectory, "server.log");
    public string CredentialsPath => Path.Combine(DataDirectory, "admin.json");
    public string SessionsPath => Path.Combine(DataDirectory, "sessions.json");
    public string TicketsPath => Path.Combine(DataDirectory, "tickets.json");
    public string AttachmentsDirectory => Path.Combine(DataDirectory, "attachments");
    public string EndpointPath => Path.Combine(DataDirectory, "endpoint.json");

    public static ServerOptions FromArguments(string[] args)
    {
        var data = Environment.GetEnvironmentVariable("GTIT_SERVER_DATA");
        if (string.IsNullOrWhiteSpace(data))
        {
            data = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GameTranslatorIT",
                "Server");
        }

        var port = 0;
        var portText = Environment.GetEnvironmentVariable("GTIT_SERVER_PORT");
        if (int.TryParse(portText, out var parsed) && parsed >= 0 && parsed <= 65535)
            port = parsed;

        var bind = Environment.GetEnvironmentVariable("GTIT_SERVER_BIND");
        if (string.IsNullOrWhiteSpace(bind)) bind = "127.0.0.1";

        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--server-data", StringComparison.OrdinalIgnoreCase))
                data = args[i + 1];
            else if (string.Equals(args[i], "--server-port", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(args[i + 1], out var argPort) && argPort >= 0 && argPort <= 65535)
                port = argPort;
            else if (string.Equals(args[i], "--server-bind", StringComparison.OrdinalIgnoreCase))
                bind = args[i + 1];
        }

        var options = new ServerOptions(Path.GetFullPath(data), port, bind.Trim());
        Directory.CreateDirectory(options.DataDirectory);
        Directory.CreateDirectory(options.AttachmentsDirectory);
        return options;
    }
}

/// <summary>Log del servizio separato dal log dell'interfaccia, con rotazione semplice.</summary>
public static class ServerLog
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Initialize(string path)
    {
        _path = path;
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
    }

    public static void Write(string level, string message)
    {
        if (string.IsNullOrEmpty(_path)) return;
        try
        {
            lock (Gate)
            {
                RotateIfNeeded(_path);
                File.AppendAllText(_path,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}{Environment.NewLine}",
                    new UTF8Encoding(false));
            }
        }
        catch
        {
            // Il log non deve mai fermare il servizio.
        }
    }

    private static void RotateIfNeeded(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 2 * 1024 * 1024) return;
            var backup = path + ".1";
            if (File.Exists(backup)) File.Delete(backup);
            File.Move(path, backup);
        }
        catch
        {
            // Rotazione facoltativa.
        }
    }
}
