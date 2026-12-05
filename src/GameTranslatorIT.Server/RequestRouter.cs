using System.Text.Json;
using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.Server;

/// <summary>
/// Instradamento delle richieste. Le azioni amministratore richiedono sempre un
/// token di sessione valido verificato qui, nel servizio: il client non decide
/// autonomamente se un utente è amministratore.
/// </summary>
public sealed class RequestRouter
{
    private const string WrongPasswordMessage = "Password amministratore non corretta.";
    private const string TooManyAttemptsMessage = "Troppi tentativi di accesso. Attendi un minuto e riprova.";
    private const string TooManyTicketsMessage = "Hai inviato troppe richieste. Attendi un'ora e riprova.";
    private const long MaxPackageBytes = 14L * 1024 * 1024;

    private readonly AdminCredentialStore _credentials;
    private readonly SessionStore _sessions;
    private readonly TicketStore _tickets;
    private readonly string _version;
    private readonly RateLimiter _loginLimiter = new(ServerOptions.LoginAttemptsPerMinute, TimeSpan.FromMinutes(1));
    private readonly RateLimiter _ticketLimiter = new(ServerOptions.TicketsPerHour, TimeSpan.FromHours(1));

    public RequestRouter(
        AdminCredentialStore credentials,
        SessionStore sessions,
        TicketStore tickets,
        string version)
    {
        _credentials = credentials;
        _sessions = sessions;
        _tickets = tickets;
        _version = version;
    }

    public async Task<HttpResponse> HandleAsync(HttpRequest request)
    {
        try
        {
            var segments = request.Path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (request.Method == "GET" && segments is ["api", "health"])
                return HttpResponse.Json(new HealthResponse { Version = _version });

            if (segments is ["api", "admin", "login"] && request.Method == "POST")
                return await LoginAsync(request).ConfigureAwait(false);
            if (segments is ["api", "admin", "logout"] && request.Method == "POST")
                return Logout(request);
            if (segments is ["api", "admin", "session"] && request.Method == "GET")
                return Session(request);
            if (segments is ["api", "admin", "password"] && request.Method == "POST")
                return ChangePassword(request);

            if (segments is ["api", "admin", "tickets"] && request.Method == "GET")
                return await AdminListAsync(request).ConfigureAwait(false);
            if (segments is ["api", "admin", "tickets", _] && request.Method == "GET")
                return await AdminDetailAsync(request, segments[3]).ConfigureAwait(false);
            if (segments is ["api", "admin", "tickets", _, "replies"] && request.Method == "POST")
                return await AdminReplyAsync(request, segments[3]).ConfigureAwait(false);
            if (segments is ["api", "admin", "tickets", _, "status"] && request.Method == "POST")
                return await AdminStatusAsync(request, segments[3]).ConfigureAwait(false);
            if (segments is ["api", "admin", "tickets", _, "export"] && request.Method == "GET")
                return await AdminExportAsync(request, segments[3]).ConfigureAwait(false);
            if (segments is ["api", "admin", "import"] && request.Method == "POST")
                return await AdminImportAsync(request).ConfigureAwait(false);
            if (segments is ["api", "admin", "attachments", _, _] && request.Method == "GET")
                return await AdminAttachmentAsync(request, segments[3], segments[4]).ConfigureAwait(false);

            if (segments is ["api", "support", "tickets"] && request.Method == "POST")
                return await CreateTicketAsync(request).ConfigureAwait(false);
            if (segments is ["api", "support", "lookup"] && request.Method == "POST")
                return await LookupAsync(request).ConfigureAwait(false);
            if (segments is ["api", "support", "import"] && request.Method == "POST")
                return await UserImportAsync(request).ConfigureAwait(false);
            if (segments is ["api", "support", "tickets", _] && request.Method == "GET")
                return await UserDetailAsync(request, segments[3]).ConfigureAwait(false);
            if (segments is ["api", "support", "tickets", _, "messages"] && request.Method == "POST")
                return await UserReplyAsync(request, segments[3]).ConfigureAwait(false);
            if (segments is ["api", "support", "tickets", _, "export"] && request.Method == "GET")
                return await UserExportAsync(request, segments[3]).ConfigureAwait(false);
            if (segments is ["api", "support", "attachments", _, _] && request.Method == "GET")
                return await UserAttachmentAsync(request, segments[3], segments[4]).ConfigureAwait(false);

            return HttpResponse.Error(404, "Endpoint non trovato.");
        }
        catch (JsonException)
        {
            return HttpResponse.Error(400, "Dati della richiesta non validi.");
        }
        catch (Exception ex)
        {
            ServerLog.Write("ERROR", $"Errore durante {request.Method} {request.Path}: {ex}");
            return HttpResponse.Error(500, "Errore interno del servizio di assistenza.");
        }
    }

    private async Task<HttpResponse> LoginAsync(HttpRequest request)
    {
        if (!_loginLimiter.TryAcquire())
            return HttpResponse.Error(429, TooManyAttemptsMessage);

        var body = request.BodyAs<LoginRequest>();
        if (body is null)
            return HttpResponse.Error(400, "Dati della richiesta non validi.");

        if (!_credentials.Verify(body.Password))
        {
            ServerLog.Write("WARN", "Tentativo di accesso amministratore non riuscito.");
            await Task.Delay(350).ConfigureAwait(false);
            return HttpResponse.Error(401, WrongPasswordMessage);
        }

        _loginLimiter.Reset();
        var (token, expires) = _sessions.Create();
        ServerLog.Write("INFO", "Accesso amministratore autorizzato.");
        return HttpResponse.Json(new LoginResponse { Token = token, ExpiresAt = expires });
    }

    private HttpResponse Logout(HttpRequest request)
    {
        if (!TryGetAdminToken(request, out var token, out _))
            return HttpResponse.Error(401, "Sessione amministratore non valida o scaduta.");

        _sessions.Revoke(token);
        ServerLog.Write("INFO", "Sessione amministratore terminata.");
        return HttpResponse.Json(new MessageResponse { Message = "Sessione terminata." });
    }

    private HttpResponse Session(HttpRequest request)
    {
        if (!TryGetAdminToken(request, out _, out var expires))
            return HttpResponse.Error(401, "Sessione amministratore non valida o scaduta.");
        return HttpResponse.Json(new SessionResponse { Authenticated = true, ExpiresAt = expires });
    }

    private HttpResponse ChangePassword(HttpRequest request)
    {
        if (!TryGetAdminToken(request, out _, out _))
            return HttpResponse.Error(401, "Sessione amministratore non valida o scaduta.");

        var body = request.BodyAs<ChangePasswordRequest>();
        if (body is null)
            return HttpResponse.Error(400, "Dati della richiesta non validi.");

        if (!_credentials.Change(body.CurrentPassword, body.NewPassword, out var error))
            return HttpResponse.Error(400, error);

        ServerLog.Write("INFO", "Password amministratore aggiornata.");
        return HttpResponse.Json(new MessageResponse { Message = "Password amministratore aggiornata." });
    }

    private async Task<HttpResponse> AdminListAsync(HttpRequest request)
    {
        if (!TryGetAdminToken(request, out _, out _)) return Unauthorized();
        var status = request.Query.TryGetValue("status", out var s) ? s : null;
        var search = request.Query.TryGetValue("search", out var q) ? q : null;
        var tickets = await _tickets.ListAllAsync(status, search).ConfigureAwait(false);
        return HttpResponse.Json(new TicketListResponse { Tickets = tickets.ToList() });
    }

    private async Task<HttpResponse> AdminDetailAsync(HttpRequest request, string idText)
    {
        if (!TryGetAdminToken(request, out _, out _)) return Unauthorized();
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var detail = await _tickets.GetAsync(id).ConfigureAwait(false);
        return detail is null ? HttpResponse.Error(404, "Richiesta di assistenza non trovata.") : HttpResponse.Json(detail);
    }

    private async Task<HttpResponse> AdminReplyAsync(HttpRequest request, string idText)
    {
        if (!TryGetAdminToken(request, out _, out _)) return Unauthorized();
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var body = request.BodyAs<AdminReplyRequest>();
        if (body is null || !ValidText(body.Body, 2, 4000))
            return HttpResponse.Error(400, "Scrivi una risposta di almeno 2 caratteri (massimo 4000).");
        var detail = await _tickets.AddAdminReplyAsync(id, body.Body).ConfigureAwait(false);
        return detail is null ? HttpResponse.Error(404, "Richiesta di assistenza non trovata.") : HttpResponse.Json(detail);
    }

    private async Task<HttpResponse> AdminStatusAsync(HttpRequest request, string idText)
    {
        if (!TryGetAdminToken(request, out _, out _)) return Unauthorized();
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var body = request.BodyAs<StatusRequest>();
        if (body is null || !TicketStatuses.IsValid(body.Status))
            return HttpResponse.Error(400, "Stato della richiesta non valido.");
        var detail = await _tickets.SetStatusAsync(id, body.Status).ConfigureAwait(false);
        return detail is null ? HttpResponse.Error(404, "Richiesta di assistenza non trovata.") : HttpResponse.Json(detail);
    }

    private async Task<HttpResponse> AdminExportAsync(HttpRequest request, string idText)
    {
        if (!TryGetAdminToken(request, out _, out _)) return Unauthorized();
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var package = await _tickets.ExportAsync(id, null, null, admin: true).ConfigureAwait(false);
        if (package is null) return HttpResponse.Error(404, "Richiesta di assistenza non trovata.");
        if (ApiJson.Serialize(package).Length > MaxPackageBytes)
            return HttpResponse.Error(413,
                "La richiesta è troppo grande per essere esportata in un file (massimo 14 MB).");
        return HttpResponse.Json(package);
    }

    private async Task<HttpResponse> AdminImportAsync(HttpRequest request)
    {
        if (!TryGetAdminToken(request, out _, out _)) return Unauthorized();
        if (request.Body.Length > MaxPackageBytes)
            return HttpResponse.Error(413, "Il file della richiesta supera il limite di 14 MB.");
        var body = request.BodyAs<AdminTicketImportRequest>();
        if (body?.Package is null)
            return HttpResponse.Error(400, "File della richiesta non valido.");

        var (detail, created, added, error) = await _tickets
            .ImportAsync(body.Package, admin: true, userName: null, code: null).ConfigureAwait(false);
        if (detail is null) return HttpResponse.Error(400, error);
        return HttpResponse.Json(new ImportTicketResponse { Ticket = detail, Created = created, AddedMessages = added });
    }

    private async Task<HttpResponse> AdminAttachmentAsync(HttpRequest request, string idText, string attachmentId)
    {
        if (!TryGetAdminToken(request, out _, out _)) return Unauthorized();
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var attachment = await _tickets.GetAttachmentAsync(id, attachmentId, null, null, admin: true).ConfigureAwait(false);
        return attachment is null ? HttpResponse.Error(404, "Allegato non trovato.") : HttpResponse.File(attachment);
    }

    private async Task<HttpResponse> CreateTicketAsync(HttpRequest request)
    {
        if (!_ticketLimiter.TryAcquire())
            return HttpResponse.Error(429, TooManyTicketsMessage);

        var body = request.BodyAs<CreateTicketRequest>();
        if (body is null) return HttpResponse.Error(400, "Dati della richiesta non validi.");

        var validation = ValidateTicket(body, out var pendingAttachments);
        if (validation is not null) return validation;

        var created = await _tickets.CreateAsync(body, pendingAttachments).ConfigureAwait(false);
        return HttpResponse.Json(created, 201);
    }

    private HttpResponse? ValidateTicket(CreateTicketRequest body, out List<PendingAttachment> attachments)
    {
        attachments = new List<PendingAttachment>();

        if (!ValidText(body.UserName, 2, 40))
            return HttpResponse.Error(400, "Il nome utente è obbligatorio (da 2 a 40 caratteri).");
        if (!string.IsNullOrWhiteSpace(body.Email) &&
            (!ValidText(body.Email, 3, 120) || !body.Email.Contains('@') || !body.Email.Contains('.')))
            return HttpResponse.Error(400, "L'indirizzo email non è valido.");
        if (!TicketCategories.IsValid(body.Category))
            return HttpResponse.Error(400, "Scegli una categoria valida.");
        if (!ValidText(body.Subject, 3, 120))
            return HttpResponse.Error(400, "L'oggetto è obbligatorio (da 3 a 120 caratteri).");
        if (!ValidText(body.Body, 5, 4000))
            return HttpResponse.Error(400, "La descrizione è obbligatoria (da 5 a 4000 caratteri).");

        var uploads = body.Attachments ?? new List<AttachmentUpload>();
        if (uploads.Count > ServerOptions.MaxAttachmentsPerMessage)
            return HttpResponse.Error(400, "Puoi allegare al massimo 3 file.");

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
                return HttpResponse.Error(400, "Uno degli allegati non è valido.");
            }

            if (content.Length == 0) continue;
            if (content.Length > ServerOptions.MaxAttachmentBytes)
                return HttpResponse.Error(400, $"L'allegato '{upload.FileName}' supera il limite di 4 MB.");

            attachments.Add(new PendingAttachment(upload.FileName, content));
        }

        return null;
    }

    private async Task<HttpResponse> LookupAsync(HttpRequest request)
    {
        var body = request.BodyAs<LookupRequest>();
        if (body is null || !ValidText(body.UserName, 2, 40))
            return HttpResponse.Error(400, "Inserisci il nome utente usato nella richiesta.");

        var tickets = await _tickets.ListByUserAsync(body.UserName).ConfigureAwait(false);
        return HttpResponse.Json(new TicketListResponse { Tickets = tickets.ToList() });
    }

    private async Task<HttpResponse> UserDetailAsync(HttpRequest request, string idText)
    {
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var user = request.Query.TryGetValue("user", out var u) ? u : string.Empty;
        var code = request.Query.TryGetValue("code", out var c) ? c : string.Empty;
        var detail = await _tickets.GetForUserAsync(id, user, code).ConfigureAwait(false);
        return detail is null ? HttpResponse.Error(404, "Richiesta di assistenza non trovata.") : HttpResponse.Json(detail);
    }

    private async Task<HttpResponse> UserReplyAsync(HttpRequest request, string idText)
    {
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var body = request.BodyAs<UserReplyRequest>();
        if (body is null) return HttpResponse.Error(400, "Dati della richiesta non validi.");
        if (!ValidText(body.Body, 2, 4000))
            return HttpResponse.Error(400, "Scrivi un messaggio di almeno 2 caratteri (massimo 4000).");

        var (detail, error) = await _tickets.AddUserReplyAsync(id, body.UserName, body.Code, body.Body)
            .ConfigureAwait(false);
        if (detail is not null) return HttpResponse.Json(detail);
        return HttpResponse.Error(string.Equals(error, "La richiesta è chiusa. Apri una nuova richiesta di assistenza.",
            StringComparison.Ordinal) ? 409 : 404, error);
    }

    private async Task<HttpResponse> UserExportAsync(HttpRequest request, string idText)
    {
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var user = request.Query.TryGetValue("user", out var u) ? u : string.Empty;
        var code = request.Query.TryGetValue("code", out var c) ? c : string.Empty;
        var package = await _tickets.ExportAsync(id, user, code, admin: false).ConfigureAwait(false);
        if (package is null) return HttpResponse.Error(404, "Richiesta di assistenza non trovata.");
        if (ApiJson.Serialize(package).Length > MaxPackageBytes)
            return HttpResponse.Error(413,
                "La richiesta è troppo grande per essere esportata in un file (massimo 14 MB).");
        return HttpResponse.Json(package);
    }

    private async Task<HttpResponse> UserImportAsync(HttpRequest request)
    {
        if (request.Body.Length > MaxPackageBytes)
            return HttpResponse.Error(413, "Il file della richiesta supera il limite di 14 MB.");
        var body = request.BodyAs<UserTicketImportRequest>();
        if (body?.Package is null)
            return HttpResponse.Error(400, "File della richiesta non valido.");
        if (!ValidText(body.UserName, 2, 40))
            return HttpResponse.Error(400, "Inserisci il nome utente usato nella richiesta.");

        var (detail, created, added, error) = await _tickets
            .ImportAsync(body.Package, admin: false, body.UserName, body.Code).ConfigureAwait(false);
        if (detail is null)
            return HttpResponse.Error(404, error);
        return HttpResponse.Json(new ImportTicketResponse { Ticket = detail, Created = created, AddedMessages = added });
    }

    private async Task<HttpResponse> UserAttachmentAsync(HttpRequest request, string idText, string attachmentId)
    {
        if (!int.TryParse(idText, out var id)) return HttpResponse.Error(400, "Identificativo non valido.");
        var user = request.Query.TryGetValue("user", out var u) ? u : string.Empty;
        var code = request.Query.TryGetValue("code", out var c) ? c : string.Empty;
        var attachment = await _tickets.GetAttachmentAsync(id, attachmentId, user, code, admin: false)
            .ConfigureAwait(false);
        return attachment is null ? HttpResponse.Error(404, "Allegato non trovato.") : HttpResponse.File(attachment);
    }

    private bool TryGetAdminToken(HttpRequest request, out string token, out DateTimeOffset expiresAt)
    {
        token = string.Empty;
        expiresAt = default;
        var header = request.Header("Authorization");
        if (header is null || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        token = header[7..].Trim();
        return token.Length > 0 && _sessions.Validate(token, out expiresAt);
    }

    private static HttpResponse Unauthorized() =>
        HttpResponse.Error(401, "Sessione amministratore non valida o scaduta.");

    private static bool ValidText(string? value, int min, int max)
    {
        var text = value?.Trim() ?? string.Empty;
        return text.Length >= min && text.Length <= max;
    }
}
