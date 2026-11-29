using System.Diagnostics;
using System.IO;

namespace GameTranslatorIT.App.Services;

/// <summary>Runtime locale individuato senza percorsi assoluti del PC di sviluppo.</summary>
public sealed record LocalRuntime(
    bool IsPortable,
    string PythonExecutable,
    string RuntimeDirectory,
    string? PythonHome,
    string? ArgosPackagesDirectory);

/// <summary>
/// Cerca sempre prima il runtime portable accanto all'app, poi il venv installato
/// dall'EXE, infine un Python eventualmente presente nel PATH. Non scarica nulla.
/// </summary>
public static class LocalRuntimeLocator
{
    public static LocalRuntime? Find(string? configuredPythonPath, string? configuredPackagesDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configuredPythonPath))
        {
            var configured = Environment.ExpandEnvironmentVariables(configuredPythonPath.Trim());
            if (File.Exists(configured))
                return new LocalRuntime(false, configured,
                    Path.GetDirectoryName(configured) ?? AppContext.BaseDirectory, null,
                    ResolvePackagesDirectory(configuredPackagesDirectory, false));
        }

        var appDirectory = AppContext.BaseDirectory;
        var portableRuntime = Path.Combine(appDirectory, "Runtime", "LibreTranslate");
        var portablePython = Path.Combine(portableRuntime, "Scripts", "python.exe");
        var portableHome = Path.Combine(portableRuntime, "Python");
        if (File.Exists(portablePython))
        {
            return new LocalRuntime(true, portablePython, portableRuntime,
                Directory.Exists(portableHome) ? portableHome : null,
                ResolvePackagesDirectory(configuredPackagesDirectory, true));
        }

        var installedRuntime = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameTranslatorIT", "LibreTranslate");
        var installedPython = Path.Combine(installedRuntime, "Scripts", "python.exe");
        if (File.Exists(installedPython))
        {
            return new LocalRuntime(false, installedPython, installedRuntime, null,
                ResolvePackagesDirectory(configuredPackagesDirectory, false));
        }

        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(entry.Trim('"'), "python.exe");
                if (File.Exists(candidate))
                {
                    return new LocalRuntime(false, candidate,
                        Path.GetDirectoryName(candidate) ?? appDirectory, null,
                        ResolvePackagesDirectory(configuredPackagesDirectory, false));
                }
            }
            catch (ArgumentException)
            {
                // Voce PATH non valida: si ignora.
            }
        }

        return null;
    }

    public static string ResolvePackagesDirectory(string? configured, bool portable)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var expanded = Environment.ExpandEnvironmentVariables(configured.Trim());
            return expanded;
        }

        var portableModels = Path.Combine(AppContext.BaseDirectory, "Models", "argos-translate", "packages");
        if (portable && Directory.Exists(portableModels)) return portableModels;

        // Nelle portable senza archivi modello manteniamo i modelli già presenti
        // nel profilo, ma solo se la cartella è reale: un junction rotto impedisce
        // a Python di importare argostranslate.
        if (portable)
        {
            var legacy = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".local", "share", "argos-translate", "packages");
            if (Directory.Exists(legacy) &&
                (new DirectoryInfo(legacy).Attributes & FileAttributes.ReparsePoint) == 0)
                return legacy;
        }

        // La cartella predefinita di Argos Translate nel profilo utente può essere
        // un junction rotto (per esempio verso un disco non più collegato): in quel
        // caso Python non riesce nemmeno a importare argostranslate. Usiamo sempre
        // una cartella scrivibile controllata dall'app.
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameTranslatorIT", "Models", "argos-translate", "packages");
    }

    /// <summary>
    /// Crea la cartella modelli, rimuovendo solo un collegamento simbolico rotto.
    /// Non tocca mai una cartella o un file esistente con dati dell'utente.
    /// </summary>
    public static void EnsurePackagesDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;

        var info = new DirectoryInfo(directory);
        if (info.Exists)
        {
            if ((info.Attributes & FileAttributes.ReparsePoint) == 0) return;
            try
            {
                if (Directory.EnumerateFileSystemEntries(directory).Any()) return;
            }
            catch (IOException)
            {
                // Junction verso una destinazione non raggiungibile: viene sostituita.
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }

            try
            {
                info.Delete();
            }
            catch (IOException)
            {
                return;
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
        }
        else if (File.Exists(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
    }
}
