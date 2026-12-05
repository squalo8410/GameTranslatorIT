using System.IO;
using System.Security.Cryptography;
using System.Text;
using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.Server;

/// <summary>
/// Credenziali amministratore. La password non è mai salvata in chiaro: nel file
/// restano solo sale e hash PBKDF2-SHA256. Il client non conosce né hash né password.
/// </summary>
public sealed class AdminCredentialStore
{
    // Provisioning iniziale: hash PBKDF2-SHA256 (210.000 iterazioni) della password
    // amministratore definita dal requisito. Nel codice non compare la password.
    private static readonly byte[] InitialSalt =
        Convert.FromBase64String("JtF80FUHYXhIIH7Bn/3AtQ1egdTeqKqOO5LiORb5Cxo=");

    private static readonly byte[] InitialHash =
        Convert.FromBase64String("O6uul+15PnPP1p1J/HmGYw+WyNw812nKQCAAof8oTkw=");

    private const int InitialIterations = 210_000;
    private const int SaltBytes = 32;
    private const int HashBytes = 32;

    private readonly string _path;
    private readonly object _gate = new();
    private CredentialFile _credentials;

    public AdminCredentialStore(ServerOptions options)
    {
        _path = options.CredentialsPath;
        _credentials = LoadOrProvision(options.CredentialsPath);
    }

    public bool Verify(string password)
    {
        if (string.IsNullOrEmpty(password)) return false;
        lock (_gate)
        {
            var salt = Convert.FromBase64String(_credentials.Salt);
            var expected = Convert.FromBase64String(_credentials.Hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                password, salt, _credentials.Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
    }

    public bool Change(string currentPassword, string newPassword, out string error)
    {
        error = string.Empty;
        if (!Verify(currentPassword))
        {
            error = "Password amministratore non corretta.";
            return false;
        }

        var trimmed = newPassword?.Trim() ?? string.Empty;
        if (trimmed.Length < 8)
        {
            error = "La nuova password deve contenere almeno 8 caratteri.";
            return false;
        }

        if (trimmed.Length > 128)
        {
            error = "La nuova password è troppo lunga (massimo 128 caratteri).";
            return false;
        }

        lock (_gate)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltBytes);
            var hash = Rfc2898DeriveBytes.Pbkdf2(
                trimmed, salt, InitialIterations, HashAlgorithmName.SHA256, HashBytes);
            _credentials = new CredentialFile
            {
                Iterations = InitialIterations,
                Salt = Convert.ToBase64String(salt),
                Hash = Convert.ToBase64String(hash),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            Save();
        }

        return true;
    }

    private CredentialFile LoadOrProvision(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                var loaded = ApiJson.Deserialize<CredentialFile>(File.ReadAllText(path, Encoding.UTF8));
                if (loaded is not null &&
                    loaded.Iterations >= 100_000 &&
                    !string.IsNullOrWhiteSpace(loaded.Salt) &&
                    !string.IsNullOrWhiteSpace(loaded.Hash))
                {
                    return loaded;
                }
            }
            catch (Exception ex)
            {
                ServerLog.Write("WARN", $"File credenziali non leggibile: {ex.Message}");
            }

            // Un file corrotto non deve bloccare l'assistenza: viene conservato
            // per analisi e viene ripristinata la password iniziale.
            try
            {
                var backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Move(path, backup, true);
                ServerLog.Write("WARN", $"Credenziali danneggiate conservate in {backup}.");
            }
            catch (Exception ex)
            {
                ServerLog.Write("ERROR", $"Impossibile conservare le credenziali danneggiate: {ex.Message}");
            }
        }

        // Bootstrap per un server condiviso: se non esiste ancora il file delle
        // credenziali, una password robusta può arrivare dall'ambiente invece di
        // usare quella iniziale. La password resta solo come hash PBKDF2.
        var bootstrap = Environment.GetEnvironmentVariable("GTIT_ADMIN_PASSWORD")?.Trim();
        if (!string.IsNullOrEmpty(bootstrap) && bootstrap.Length >= 8 && bootstrap.Length <= 128)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltBytes);
            var hash = Rfc2898DeriveBytes.Pbkdf2(
                bootstrap, salt, InitialIterations, HashAlgorithmName.SHA256, HashBytes);
            var provisioned = new CredentialFile
            {
                Iterations = InitialIterations,
                Salt = Convert.ToBase64String(salt),
                Hash = Convert.ToBase64String(hash),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            var provisionedDirectory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(provisionedDirectory)) Directory.CreateDirectory(provisionedDirectory);
            WriteAtomic(path, ApiJson.Serialize(provisioned));
            ServerLog.Write("INFO", "Credenziali amministratore inizializzate da GTIT_ADMIN_PASSWORD.");
            return provisioned;
        }

        var initial = new CredentialFile
        {
            Iterations = InitialIterations,
            Salt = Convert.ToBase64String(InitialSalt),
            Hash = Convert.ToBase64String(InitialHash),
            UpdatedAt = DateTimeOffset.UtcNow
        };

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        WriteAtomic(path, ApiJson.Serialize(initial));
        ServerLog.Write("INFO", "Credenziali amministratore inizializzate con hash PBKDF2.");
        return initial;
    }

    private void Save() => WriteAtomic(_path, ApiJson.Serialize(_credentials));

    internal static void WriteAtomic(string path, string content)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, content, new UTF8Encoding(false));
        File.Move(temp, path, true);
    }

    private sealed class CredentialFile
    {
        public int Version { get; set; } = 1;
        public string Algorithm { get; set; } = "PBKDF2-SHA256";
        public int Iterations { get; set; } = InitialIterations;
        public string Salt { get; set; } = string.Empty;
        public string Hash { get; set; } = string.Empty;
        public DateTimeOffset UpdatedAt { get; set; }
    }
}

/// <summary>
/// Sessioni amministratore. Il client riceve un token casuale, sul disco ne resta
/// solo l'hash SHA256 con scadenza. Ogni azione privilegiata viene autorizzata qui.
/// </summary>
public sealed class SessionStore
{
    private readonly string _path;
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _sessions = new(StringComparer.Ordinal);

    public SessionStore(ServerOptions options)
    {
        _path = options.SessionsPath;
        Load();
    }

    public (string Token, DateTimeOffset ExpiresAt) Create()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var expires = DateTimeOffset.UtcNow.Add(ServerOptions.SessionLifetime);
        lock (_gate)
        {
            Prune();
            _sessions[Hash(token)] = expires;
            Save();
        }
        return (token, expires);
    }

    public bool Validate(string token, out DateTimeOffset expiresAt)
    {
        expiresAt = default;
        if (string.IsNullOrWhiteSpace(token)) return false;
        lock (_gate)
        {
            var changed = Prune();
            if (!_sessions.TryGetValue(Hash(token), out expiresAt))
            {
                if (changed) Save();
                return false;
            }

            if (expiresAt <= DateTimeOffset.UtcNow)
            {
                _sessions.Remove(Hash(token));
                Save();
                return false;
            }

            if (changed) Save();
            return true;
        }
    }

    public void Revoke(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        lock (_gate)
        {
            if (_sessions.Remove(Hash(token))) Save();
        }
    }

    private bool Prune()
    {
        var now = DateTimeOffset.UtcNow;
        var expired = _sessions.Where(p => p.Value <= now).Select(p => p.Key).ToList();
        foreach (var key in expired) _sessions.Remove(key);
        return expired.Count > 0;
    }

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            var file = ApiJson.Deserialize<SessionFile>(File.ReadAllText(_path, Encoding.UTF8));
            if (file is null) return;
            foreach (var session in file.Sessions)
            {
                if (string.IsNullOrWhiteSpace(session.TokenHash) || session.ExpiresAt <= DateTimeOffset.UtcNow)
                    continue;
                _sessions[session.TokenHash] = session.ExpiresAt;
            }
        }
        catch (Exception ex)
        {
            ServerLog.Write("WARN", $"Sessioni non leggibili, riparto vuoto: {ex.Message}");
        }
    }

    private void Save()
    {
        var file = new SessionFile
        {
            Sessions = _sessions.Select(p => new SessionRecord { TokenHash = p.Key, ExpiresAt = p.Value }).ToList()
        };
        AdminCredentialStore.WriteAtomic(_path, ApiJson.Serialize(file));
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private sealed class SessionFile
    {
        public List<SessionRecord> Sessions { get; set; } = new();
    }

    private sealed class SessionRecord
    {
        public string TokenHash { get; set; } = string.Empty;
        public DateTimeOffset ExpiresAt { get; set; }
    }
}
