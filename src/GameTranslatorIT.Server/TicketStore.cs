using System.IO;
using System.Security.Cryptography;
using System.Text;
using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.Server;

public sealed record PendingAttachment(string FileName, byte[] Content);

public sealed record AttachmentDownload(string FileName, byte[] Content);

/// <summary>
/// Archivio delle richieste di assistenza. I dati sono in un unico file JSON con
/// scrittura atomica; gli allegati restano in una cartella dedicata sotto il profilo
/// dell'utente. Il servizio è l'unico punto che può leggere o modificare i ticket.
/// </summary>
public sealed class TicketStore
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly string _path;
    private readonly string _backupPath;
    private readonly string _attachmentsDirectory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<TicketRecord> _tickets = new();
    private int _nextTicketId = 1;
    private int _nextMessageId = 1;

    public TicketStore(ServerOptions options)
    {
        _path = options.TicketsPath;
        _backupPath = _path + ".bak";
        _attachmentsDirectory = options.AttachmentsDirectory;
        Directory.CreateDirectory(_attachmentsDirectory);
        Load();
    }

    public int Count
    {
        get
        {
            _gate.Wait();
            try { return _tickets.Count; }
            finally { _gate.Release(); }
        }
    }

    public async Task<CreateTicketResponse> CreateAsync(
        CreateTicketRequest request,
        IReadOnlyList<PendingAttachment> attachments)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        var writtenFiles = new List<string>();
        try
        {
            var now = DateTimeOffset.UtcNow;
            var ticket = new TicketRecord
            {
                Id = _nextTicketId,
                Code = CreateUniqueCode(),
                UserName = request.UserName.Trim(),
                Email = request.Email.Trim(),
                Category = request.Category.Trim(),
                Subject = request.Subject.Trim(),
                Status = TicketStatuses.Open,
                CreatedAt = now,
                UpdatedAt = now
            };

            var folder = Path.Combine(_attachmentsDirectory, ticket.Id.ToString());
            var message = new MessageRecord
            {
                Id = _nextMessageId,
                Author = ticket.UserName,
                IsAdmin = false,
                Body = request.Body.Trim(),
                CreatedAt = now
            };

            if (attachments.Count > 0)
            {
                Directory.CreateDirectory(folder);
                foreach (var pending in attachments)
                {
                    var safeName = SanitizeFileName(pending.FileName);
                    var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
                    var stored = id + "_" + safeName;
                    var fullPath = Path.Combine(folder, stored);
                    await File.WriteAllBytesAsync(fullPath, pending.Content).ConfigureAwait(false);
                    writtenFiles.Add(fullPath);
                    message.Attachments.Add(new AttachmentRecord
                    {
                        Id = id,
                        FileName = safeName,
                        StoredName = stored,
                        Size = pending.Content.LongLength
                    });
                }
            }

            ticket.Messages.Add(message);
            _tickets.Add(ticket);
            _nextTicketId++;
            _nextMessageId++;
            Save();

            ServerLog.Write("INFO", $"Nuova richiesta di assistenza {ticket.Code} ({ticket.Category}).");
            return new CreateTicketResponse
            {
                Id = ticket.Id,
                Code = ticket.Code,
                CreatedAt = ticket.CreatedAt
            };
        }
        catch
        {
            foreach (var file in writtenFiles)
            {
                try { if (File.Exists(file)) File.Delete(file); }
                catch { /* Pulizia facoltativa. */ }
            }
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<TicketSummary>> ListAllAsync(string? status, string? search)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            IEnumerable<TicketRecord> query = _tickets;
            if (!string.IsNullOrWhiteSpace(status))
                query = query.Where(t => string.Equals(t.Status, status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(t =>
                    t.UserName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    t.Subject.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    t.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    t.Email.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            return query
                .OrderByDescending(t => t.UpdatedAt)
                .Select(ToSummary)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<TicketSummary>> ListByUserAsync(string userName)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return _tickets
                .Where(t => string.Equals(t.UserName, userName.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.UpdatedAt)
                .Select(ToSummary)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TicketDetail?> GetAsync(int id)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var ticket = _tickets.FirstOrDefault(t => t.Id == id);
            return ticket is null ? null : ToDetail(ticket);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TicketDetail?> GetForUserAsync(int id, string userName, string code)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var ticket = _tickets.FirstOrDefault(t => t.Id == id);
            if (ticket is null || !MatchesUser(ticket, userName, code)) return null;
            return ToDetail(ticket);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(TicketDetail? Detail, string Error)> AddUserReplyAsync(
        int id, string userName, string code, string body)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var ticket = _tickets.FirstOrDefault(t => t.Id == id);
            if (ticket is null || !MatchesUser(ticket, userName, code))
                return (null, "Richiesta di assistenza non trovata.");
            if (string.Equals(ticket.Status, TicketStatuses.Closed, StringComparison.OrdinalIgnoreCase))
                return (null, "La richiesta è chiusa. Apri una nuova richiesta di assistenza.");

            var now = DateTimeOffset.UtcNow;
            ticket.Messages.Add(new MessageRecord
            {
                Id = _nextMessageId++,
                Author = ticket.UserName,
                IsAdmin = false,
                Body = body.Trim(),
                CreatedAt = now
            });
            ticket.UpdatedAt = now;
            Save();
            return (ToDetail(ticket), string.Empty);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TicketDetail?> AddAdminReplyAsync(int id, string body)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var ticket = _tickets.FirstOrDefault(t => t.Id == id);
            if (ticket is null) return null;

            var now = DateTimeOffset.UtcNow;
            ticket.Messages.Add(new MessageRecord
            {
                Id = _nextMessageId++,
                Author = "Assistenza GameTranslator IT",
                IsAdmin = true,
                Body = body.Trim(),
                CreatedAt = now
            });
            if (string.Equals(ticket.Status, TicketStatuses.Open, StringComparison.OrdinalIgnoreCase))
                ticket.Status = TicketStatuses.InProgress;
            ticket.UpdatedAt = now;
            Save();
            return ToDetail(ticket);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TicketDetail?> SetStatusAsync(int id, string status)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var ticket = _tickets.FirstOrDefault(t => t.Id == id);
            if (ticket is null) return null;
            ticket.Status = TicketStatuses.All
                .First(s => string.Equals(s, status, StringComparison.OrdinalIgnoreCase));
            ticket.UpdatedAt = DateTimeOffset.UtcNow;
            Save();
            return ToDetail(ticket);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Esporta una richiesta (con allegati) in un pacchetto scambiabile su file.
    /// L'utente normale può esportare solo una propria richiesta.
    /// </summary>
    public async Task<TicketPackage?> ExportAsync(int id, string? userName, string? code, bool admin)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var ticket = _tickets.FirstOrDefault(t => t.Id == id);
            if (ticket is null) return null;
            if (!admin && !MatchesUser(ticket, userName ?? string.Empty, code ?? string.Empty)) return null;

            var package = new TicketPackage
            {
                FormatVersion = 1,
                ExportedAt = DateTimeOffset.UtcNow,
                Code = ticket.Code,
                UserName = ticket.UserName,
                Email = ticket.Email,
                Category = ticket.Category,
                Subject = ticket.Subject,
                Status = ticket.Status,
                CreatedAt = ticket.CreatedAt,
                UpdatedAt = ticket.UpdatedAt
            };

            foreach (var message in ticket.Messages.OrderBy(m => m.Id))
            {
                var packaged = new TicketPackageMessage
                {
                    Author = message.Author,
                    IsAdmin = message.IsAdmin,
                    Body = message.Body,
                    CreatedAt = message.CreatedAt
                };

                foreach (var attachment in message.Attachments)
                {
                    var fullPath = Path.Combine(_attachmentsDirectory, ticket.Id.ToString(), attachment.StoredName);
                    if (!File.Exists(fullPath)) continue;
                    var content = await File.ReadAllBytesAsync(fullPath).ConfigureAwait(false);
                    packaged.Attachments.Add(new TicketPackageAttachment
                    {
                        FileName = attachment.FileName,
                        Size = content.LongLength,
                        ContentBase64 = Convert.ToBase64String(content)
                    });
                }

                package.Messages.Add(packaged);
            }

            return package;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Importa una richiesta esportata da un altro PC. I messaggi già presenti
    /// vengono riconosciuti da data, autore e testo e non duplicati. L'utente
    /// normale può importare solo nella propria richiesta, che deve già esistere
    /// su questo servizio.
    /// </summary>
    public async Task<(TicketDetail? Detail, bool Created, int AddedMessages, string Error)> ImportAsync(
        TicketPackage package, bool admin, string? userName, string? code)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        var writtenFiles = new List<string>();
        try
        {
            if (package is null)
                return (null, false, 0, "File della richiesta non valido.");
            if (package.FormatVersion != 1)
                return (null, false, 0, "Versione del file della richiesta non supportata.");

            var packageCode = (package.Code ?? string.Empty).Trim();
            if (packageCode.Length < 5 || packageCode.Length > 40)
                return (null, false, 0, "Il file non contiene un codice richiesta valido.");

            var messages = package.Messages ?? new List<TicketPackageMessage>();
            if (messages.Count == 0)
                return (null, false, 0, "Il file non contiene messaggi.");

            var existing = _tickets.FirstOrDefault(t =>
                string.Equals(t.Code, packageCode, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                if (!admin)
                    return (null, false, 0,
                        "Richiesta non trovata su questo PC. Importa il file dal PC dove è stata creata.");

                var userNameValue = (package.UserName ?? string.Empty).Trim();
                if (userNameValue.Length < 2 || userNameValue.Length > 40)
                    return (null, false, 0, "Il file non contiene un nome utente valido.");
                var subject = (package.Subject ?? string.Empty).Trim();
                if (subject.Length < 3 || subject.Length > 120)
                    return (null, false, 0, "Il file non contiene un oggetto valido.");
                if (messages.Count > 500)
                    return (null, false, 0, "Il file contiene troppi messaggi.");

                var now = DateTimeOffset.UtcNow;
                var ticket = new TicketRecord
                {
                    Id = _nextTicketId,
                    Code = packageCode,
                    UserName = userNameValue,
                    Email = (package.Email ?? string.Empty).Trim(),
                    Category = TicketCategories.IsValid(package.Category) ? NormalizeCategory(package.Category) : TicketCategories.All[^1],
                    Subject = subject,
                    Status = NormalizeStatus(package.Status),
                    CreatedAt = package.CreatedAt == default ? now : package.CreatedAt,
                    UpdatedAt = package.UpdatedAt == default ? now : package.UpdatedAt
                };

                foreach (var message in messages)
                {
                    var built = await BuildImportedMessageAsync(ticket.Id, message).ConfigureAwait(false);
                    if (built.Error.Length > 0)
                    {
                        DeleteFiles(writtenFiles);
                        return (null, false, 0, built.Error);
                    }
                    ticket.Messages.Add(built.Record!);
                    writtenFiles.AddRange(built.Files);
                }

                _tickets.Add(ticket);
                _nextTicketId++;
                Save();
                ServerLog.Write("INFO", $"Richiesta {ticket.Code} importata da file ({messages.Count} messaggi).");
                return (ToDetail(ticket), true, messages.Count, string.Empty);
            }

            if (!admin && !MatchesUser(existing, userName ?? string.Empty, code ?? string.Empty))
                return (null, false, 0, "Richiesta non trovata: nome utente o codice non corretti.");

            if (!admin &&
                !string.Equals((package.UserName ?? string.Empty).Trim(), existing.UserName,
                    StringComparison.OrdinalIgnoreCase))
                return (null, false, 0, "Il file appartiene a un'altra richiesta.");

            var added = 0;
            foreach (var message in messages)
            {
                if (IsDuplicateMessage(existing, message)) continue;

                var built = await BuildImportedMessageAsync(existing.Id, message).ConfigureAwait(false);
                if (built.Error.Length > 0)
                {
                    DeleteFiles(writtenFiles);
                    return (null, false, 0, built.Error);
                }
                existing.Messages.Add(built.Record!);
                writtenFiles.AddRange(built.Files);
                added++;
            }

            var statusChanged = false;
            if (TicketStatuses.IsValid(package.Status) &&
                package.UpdatedAt >= existing.UpdatedAt &&
                !string.Equals(existing.Status, package.Status, StringComparison.OrdinalIgnoreCase))
            {
                existing.Status = NormalizeStatus(package.Status);
                statusChanged = true;
            }

            if (added == 0 && !statusChanged)
                return (ToDetail(existing), false, 0, string.Empty);

            existing.UpdatedAt = added > 0 ? DateTimeOffset.UtcNow : existing.UpdatedAt;
            Save();
            ServerLog.Write("INFO",
                $"Importati {added} messaggi nella richiesta {existing.Code}.");
            return (ToDetail(existing), false, added, string.Empty);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(MessageRecord? Record, List<string> Files, string Error)> BuildImportedMessageAsync(
        int ticketId, TicketPackageMessage source)
    {
        var files = new List<string>();
        var body = (source.Body ?? string.Empty).Trim();
        if (body.Length < 2 || body.Length > 4000)
            return (null, files, "Un messaggio importato non è valido (da 2 a 4000 caratteri).");

        var uploads = source.Attachments ?? new List<TicketPackageAttachment>();
        if (uploads.Count > ServerOptions.MaxAttachmentsPerMessage)
            return (null, files, "Un messaggio importato contiene troppi allegati.");

        var record = new MessageRecord
        {
            Id = _nextMessageId++,
            Author = string.IsNullOrWhiteSpace(source.Author)
                ? (source.IsAdmin ? "Assistenza GameTranslator IT" : "Utente")
                : source.Author.Trim(),
            IsAdmin = source.IsAdmin,
            Body = body,
            CreatedAt = source.CreatedAt == default ? DateTimeOffset.UtcNow : source.CreatedAt
        };

        var folder = Path.Combine(_attachmentsDirectory, ticketId.ToString());
        foreach (var upload in uploads)
        {
            if (string.IsNullOrWhiteSpace(upload.ContentBase64)) continue;
            byte[] content;
            try
            {
                content = Convert.FromBase64String(upload.ContentBase64);
            }
            catch (FormatException)
            {
                DeleteFiles(files);
                return (null, new List<string>(), "Un allegato importato non è valido.");
            }

            if (content.Length == 0) continue;
            if (content.Length > ServerOptions.MaxAttachmentBytes)
            {
                DeleteFiles(files);
                return (null, new List<string>(), "Un allegato importato supera il limite di 4 MB.");
            }

            var safeName = SanitizeFileName(upload.FileName);
            var attachmentId = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
            var stored = attachmentId + "_" + safeName;
            Directory.CreateDirectory(folder);
            var fullPath = Path.Combine(folder, stored);
            await File.WriteAllBytesAsync(fullPath, content).ConfigureAwait(false);
            files.Add(fullPath);
            record.Attachments.Add(new AttachmentRecord
            {
                Id = attachmentId,
                FileName = safeName,
                StoredName = stored,
                Size = content.LongLength
            });
        }

        return (record, files, string.Empty);
    }

    private static bool IsDuplicateMessage(TicketRecord ticket, TicketPackageMessage candidate)
    {
        var body = (candidate.Body ?? string.Empty).Trim();
        var createdAt = candidate.CreatedAt.ToUniversalTime().Ticks;
        return ticket.Messages.Any(m =>
            m.CreatedAt.ToUniversalTime().Ticks == createdAt &&
            m.IsAdmin == candidate.IsAdmin &&
            string.Equals(m.Body, body, StringComparison.Ordinal));
    }

    private static string NormalizeStatus(string? status) =>
        TicketStatuses.IsValid(status)
            ? TicketStatuses.All.First(s => string.Equals(s, status, StringComparison.OrdinalIgnoreCase))
            : TicketStatuses.Open;

    private static string NormalizeCategory(string? category) =>
        TicketCategories.IsValid(category)
            ? TicketCategories.All.First(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase))
            : TicketCategories.All[^1];

    private static void DeleteFiles(IEnumerable<string> files)
    {
        foreach (var file in files)
        {
            try { if (File.Exists(file)) File.Delete(file); }
            catch { /* Pulizia facoltativa. */ }
        }
    }

    public async Task<AttachmentDownload?> GetAttachmentAsync(
        int ticketId, string attachmentId, string? userName, string? code, bool admin)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var ticket = _tickets.FirstOrDefault(t => t.Id == ticketId);
            if (ticket is null) return null;
            if (!admin && !MatchesUser(ticket, userName ?? string.Empty, code ?? string.Empty)) return null;

            var attachment = ticket.Messages
                .SelectMany(m => m.Attachments)
                .FirstOrDefault(a => string.Equals(a.Id, attachmentId, StringComparison.OrdinalIgnoreCase));
            if (attachment is null) return null;

            var fullPath = Path.Combine(_attachmentsDirectory, ticket.Id.ToString(), attachment.StoredName);
            if (!File.Exists(fullPath)) return null;
            return new AttachmentDownload(attachment.FileName, await File.ReadAllBytesAsync(fullPath).ConfigureAwait(false));
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool MatchesUser(TicketRecord ticket, string userName, string code) =>
        string.Equals(ticket.UserName, userName.Trim(), StringComparison.OrdinalIgnoreCase) &&
        string.Equals(ticket.Code, code.Trim(), StringComparison.OrdinalIgnoreCase);

    private string CreateUniqueCode()
    {
        var date = DateTime.Now.ToString("yyyyMMdd");
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var chars = new char[6];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
            var code = $"GT-{date}-{new string(chars)}";
            if (!_tickets.Any(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase)))
                return code;
        }

        return $"GT-{date}-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
    }

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(name)) name = "allegato";
        foreach (var invalid in Path.GetInvalidFileNameChars())
            name = name.Replace(invalid, '_');
        if (name.Length > 100) name = name[^100..];
        return name;
    }

    private TicketSummary ToSummary(TicketRecord ticket) => new()
    {
        Id = ticket.Id,
        Code = ticket.Code,
        UserName = ticket.UserName,
        Email = ticket.Email,
        Category = ticket.Category,
        Subject = ticket.Subject,
        Status = ticket.Status,
        CreatedAt = ticket.CreatedAt,
        UpdatedAt = ticket.UpdatedAt,
        MessageCount = ticket.Messages.Count
    };

    private TicketDetail ToDetail(TicketRecord ticket) => new()
    {
        Ticket = ToSummary(ticket),
        Messages = ticket.Messages
            .OrderBy(m => m.Id)
            .Select(m => new TicketMessageDto
            {
                Id = m.Id,
                Author = m.Author,
                IsAdmin = m.IsAdmin,
                Body = m.Body,
                CreatedAt = m.CreatedAt,
                Attachments = m.Attachments.Select(a => new AttachmentDto
                {
                    Id = a.Id,
                    FileName = a.FileName,
                    Size = a.Size
                }).ToList()
            })
            .ToList()
    };

    private void Load()
    {
        var source = _path;
        if (!File.Exists(source))
        {
            if (!File.Exists(_backupPath)) return;
            source = _backupPath;
            ServerLog.Write("WARN", "Archivio assistenza principale assente; ripristino dalla copia di sicurezza.");
        }

        try
        {
            var file = ApiJson.Deserialize<TicketFile>(File.ReadAllText(source, Encoding.UTF8));
            if (file?.Tickets is null) return;
            _tickets = file.Tickets;
            foreach (var ticket in _tickets)
            {
                ticket.Messages ??= new List<MessageRecord>();
                foreach (var message in ticket.Messages)
                    message.Attachments ??= new List<AttachmentRecord>();
            }
            _nextTicketId = _tickets.Count == 0 ? 1 : _tickets.Max(t => t.Id) + 1;
            _nextMessageId = _tickets.SelectMany(t => t.Messages).Select(m => m.Id).DefaultIfEmpty(0).Max() + 1;

            if (!string.Equals(source, _path, StringComparison.OrdinalIgnoreCase))
            {
                Save();
                ServerLog.Write("INFO", "Archivio assistenza ripristinato dalla copia di sicurezza.");
            }
        }
        catch (Exception ex)
        {
            var corrupt = _path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try { File.Move(source, corrupt, true); } catch { /* Conservazione facoltativa. */ }
            _tickets = new List<TicketRecord>();
            ServerLog.Write("WARN", $"Archivio assistenza non leggibile ({ex.Message}); copia conservata in {corrupt}.");
        }
    }

    private void Save()
    {
        var content = ApiJson.Serialize(new TicketFile { Tickets = _tickets });
        try
        {
            var previous = File.Exists(_path) ? File.ReadAllText(_path, Encoding.UTF8) : content;
            AdminCredentialStore.WriteAtomic(_backupPath, previous);
        }
        catch (Exception ex)
        {
            ServerLog.Write("WARN", $"Copia di sicurezza dell'archivio assistenza non aggiornata: {ex.Message}.");
        }

        AdminCredentialStore.WriteAtomic(_path, content);
    }

    private sealed class TicketFile
    {
        public List<TicketRecord> Tickets { get; set; } = new();
    }

    private sealed class TicketRecord
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Status { get; set; } = TicketStatuses.Open;
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public List<MessageRecord> Messages { get; set; } = new();
    }

    private sealed class MessageRecord
    {
        public int Id { get; set; }
        public string Author { get; set; } = string.Empty;
        public bool IsAdmin { get; set; }
        public string Body { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public List<AttachmentRecord> Attachments { get; set; } = new();
    }

    private sealed class AttachmentRecord
    {
        public string Id { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string StoredName { get; set; } = string.Empty;
        public long Size { get; set; }
    }
}
