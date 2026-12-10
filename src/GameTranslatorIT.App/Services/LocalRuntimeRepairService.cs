using System.IO;
using System.IO.Compression;

namespace GameTranslatorIT.App.Services;

/// <summary>
/// Ripara un'installazione che ha i file nuovi dell'app ma non il runtime locale
/// (tipico dopo un delta da una versione che non lo includeva). Scarica solo la
/// portable ufficiale della release corrente, verifica SHA256 e copia esclusivamente
/// Runtime\LibreTranslate nella cartella dell'app. Impostazioni, modelli e selezioni
/// non vengono toccati.
/// </summary>
public sealed record LocalRuntimeRepairResult(bool Repaired, string Message);

public sealed class LocalRuntimeRepairService
{
    private readonly UpdateService _updateService = new();

    public static string TargetDirectory =>
        Path.Combine(AppContext.BaseDirectory, "Runtime", "LibreTranslate");

    public static bool IsPortableRuntimeComplete(string directory) =>
        File.Exists(Path.Combine(directory, "Scripts", "python.exe")) &&
        File.Exists(Path.Combine(directory, "Scripts", "libretranslate.exe")) &&
        File.Exists(Path.Combine(directory, "avvia-libretranslate.py")) &&
        File.Exists(Path.Combine(directory, "Python", "python.exe"));

    public static bool IsLegacyRuntimeComplete(string directory) =>
        File.Exists(Path.Combine(directory, "Scripts", "python.exe")) &&
        File.Exists(Path.Combine(directory, "Scripts", "libretranslate.exe"));

    public static bool HasUsableRuntime()
    {
        if (IsPortableRuntimeComplete(TargetDirectory)) return true;
        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GameTranslatorIT", "LibreTranslate");
        return IsLegacyRuntimeComplete(installed) || IsPortableRuntimeComplete(installed);
    }

    public async Task<LocalRuntimeRepairResult> RepairAsync(
        string? token, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        progress?.Report("Verifica della release ufficiale per il ripristino del motore locale…");
        var check = await _updateService.FetchLatestAsync(token, cancellationToken).ConfigureAwait(false);
        if (!check.Success || check.AvailableUpdate is null)
            throw new InvalidOperationException(check.ErrorMessage ?? check.StatusMessage);

        var info = check.AvailableUpdate;
        var portableName = $"GameTranslatorIT-Portable-{info.Version}.zip";
        var portable = info.AllAssets.FirstOrDefault(a =>
            string.Equals(a.Name, portableName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Asset {portableName} non trovato nella release {info.Tag}.");
        var checksum = info.AllAssets.FirstOrDefault(a =>
            string.Equals(a.Name, portableName + ".sha256", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Checksum {portableName}.sha256 non trovato nella release {info.Tag}.");

        var (_, allowLocal) = UpdateService.ResolveApiUri();
        var resolvedToken = UpdateService.ResolveToken(token);
        var work = Path.Combine(Path.GetTempPath(), "GameTranslatorIT", "RuntimeRepair", info.Version);
        Directory.CreateDirectory(work);

        progress?.Report($"Download di {portableName} (il runtime viene estratto, il resto non viene installato)…");
        var zipPath = await UpdateService.DownloadAssetAsync(
            portable, work, allowLocal, resolvedToken, progress, cancellationToken).ConfigureAwait(false);
        progress?.Report("Download del checksum in corso…");
        var checksumPath = await UpdateService.DownloadAssetAsync(
            checksum, work, allowLocal, resolvedToken, progress, cancellationToken).ConfigureAwait(false);
        progress?.Report("Verifica SHA256 del pacchetto in corso…");
        await UpdateService.VerifySha256Async(zipPath, checksumPath, portable.Size).ConfigureAwait(false);

        var stagedRuntime = Path.Combine(work, "stage", "Runtime", "LibreTranslate");
        if (Directory.Exists(stagedRuntime)) Directory.Delete(stagedRuntime, true);
        Directory.CreateDirectory(stagedRuntime);

        progress?.Report("Estrazione del runtime LibreTranslate in corso…");
        const string prefix = "GameTranslatorIT/Runtime/LibreTranslate/";
        var entries = 0;
        using (var archive = ZipFile.OpenRead(zipPath))
        {
            var stageFull = Path.GetFullPath(stagedRuntime).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (var entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var relative = entry.FullName[prefix.Length..].Replace('/', Path.DirectorySeparatorChar);
                if (string.IsNullOrWhiteSpace(relative)) continue;
                var target = Path.GetFullPath(Path.Combine(stageFull, relative));
                if (!target.StartsWith(stageFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Voce non valida nell'archivio del runtime.");
                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, true);
                entries++;
            }
        }
        if (entries == 0 || !IsPortableRuntimeComplete(stagedRuntime))
            throw new InvalidDataException("L'archivio ufficiale non contiene un runtime LibreTranslate completo.");

        var targetRuntime = TargetDirectory;
        var parent = Path.GetDirectoryName(targetRuntime)!;
        Directory.CreateDirectory(parent);
        var backup = targetRuntime + ".gtit-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var hadExisting = Directory.Exists(targetRuntime);
        if (hadExisting)
        {
            if (Directory.Exists(backup)) Directory.Delete(backup, true);
            Directory.Move(targetRuntime, backup);
        }
        try
        {
            Directory.Move(stagedRuntime, targetRuntime);
        }
        catch
        {
            if (hadExisting && Directory.Exists(backup)) Directory.Move(backup, targetRuntime);
            throw;
        }

        try
        {
            File.Delete(zipPath);
            File.Delete(checksumPath);
        }
        catch
        {
            // I file temporanei possono restare senza compromettere la riparazione.
        }

        var message = hadExisting
            ? $"Motore locale ripristinato dalla release {info.Tag}. Backup della copia incompleta: {backup}"
            : $"Motore locale installato dalla release {info.Tag}.";
        progress?.Report(message);
        return new LocalRuntimeRepairResult(true, message);
    }
}
