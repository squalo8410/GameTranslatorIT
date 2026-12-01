using System.IO;
using System.Text;

namespace GameTranslatorIT.App.Services;

/// <summary>
/// Registro diagnostico persistente e condiviso. Scrive sempre su disco in una
/// cartella dell'utente, così il supporto può leggere gli errori anche quando
/// l'app è già stata chiusa. Non include token o dati sensibili.
/// </summary>
public static class DiagnosticLogService
{
    private static readonly object Gate = new();
    private static string? _logPath;
    private static string? _errorPath;

    public static string LogPath
    {
        get
        {
            if (_logPath is not null) return _logPath;
            lock (Gate)
            {
                if (_logPath is null)
                {
                    var directory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "GameTranslatorIT", "Logs");
                    Directory.CreateDirectory(directory);
                    _logPath = Path.Combine(directory, "GameTranslatorIT.log");
                }
            }
            return _logPath;
        }
    }

    public static string ErrorPath
    {
        get
        {
            if (_errorPath is not null) return _errorPath;
            lock (Gate)
            {
                if (_errorPath is null) _errorPath = Path.Combine(Path.GetDirectoryName(LogPath)!, "GameTranslatorIT-errors.log");
            }
            return _errorPath;
        }
    }

    public static void Write(string message, string level = "INFO")
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
        try
        {
            lock (Gate)
            {
                File.AppendAllText(LogPath, line + Environment.NewLine, Encoding.UTF8);
                if (level is "ERROR" or "FATAL" or "WARN")
                    File.AppendAllText(ErrorPath, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // La diagnostica non deve mai bloccare l'app se il disco non è scrivibile.
        }
    }

    public static string ReadErrors(int maxLines = 400)
    {
        try
        {
            lock (Gate)
            {
                if (!File.Exists(ErrorPath)) return "Nessun errore registrato.";
                var lines = File.ReadAllLines(ErrorPath, Encoding.UTF8);
                return string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - maxLines)));
            }
        }
        catch (Exception ex)
        {
            return $"Impossibile leggere {ErrorPath}: {ex.Message}";
        }
    }

    public static string ReadTail(int maxLines = 400)
    {
        try
        {
            lock (Gate)
            {
                if (!File.Exists(LogPath)) return "Nessun evento registrato.";
                var lines = File.ReadAllLines(LogPath, Encoding.UTF8);
                return string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - maxLines)));
            }
        }
        catch (Exception ex)
        {
            return $"Impossibile leggere {LogPath}: {ex.Message}";
        }
    }
}
