using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.App.Services;

public sealed class BackendException : Exception
{
    public BackendException(string message, HttpStatusCode? statusCode = null) : base(message)
        => StatusCode = statusCode;

    public HttpStatusCode? StatusCode { get; }
}

/// <summary>Client HTTP verso il servizio locale. Nessuna logica di autorizzazione qui.</summary>
public sealed class BackendClient
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(5)
    })
    {
        Timeout = TimeSpan.FromSeconds(25)
    };

    public async Task<LoginResponse> LoginAsync(string password, CancellationToken cancellationToken = default) =>
        await SendAsync<LoginResponse>(HttpMethod.Post, "/api/admin/login",
            new LoginRequest { Password = password }, null, cancellationToken).ConfigureAwait(false);

    public async Task LogoutAsync(string token, CancellationToken cancellationToken = default)
    {
        await SendAsync<MessageResponse>(HttpMethod.Post, "/api/admin/logout", null, token, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TicketListResponse> ListAllTicketsAsync(
        string token, string? status, string? search, CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(status)) query.Add("status=" + Uri.EscapeDataString(status));
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search));
        var path = "/api/admin/tickets" + (query.Count > 0 ? "?" + string.Join("&", query) : string.Empty);
        return await SendAsync<TicketListResponse>(HttpMethod.Get, path, null, token, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TicketDetail> AdminGetTicketAsync(
        string token, int id, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketDetail>(HttpMethod.Get, $"/api/admin/tickets/{id}", null, token, cancellationToken)
            .ConfigureAwait(false);

    public async Task<TicketDetail> AdminReplyAsync(
        string token, int id, string body, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketDetail>(HttpMethod.Post, $"/api/admin/tickets/{id}/replies",
            new AdminReplyRequest { Body = body }, token, cancellationToken).ConfigureAwait(false);

    public async Task<TicketDetail> AdminSetStatusAsync(
        string token, int id, string status, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketDetail>(HttpMethod.Post, $"/api/admin/tickets/{id}/status",
            new StatusRequest { Status = status }, token, cancellationToken).ConfigureAwait(false);

    public async Task<CreateTicketResponse> CreateTicketAsync(
        CreateTicketRequest request, CancellationToken cancellationToken = default) =>
        await SendAsync<CreateTicketResponse>(HttpMethod.Post, "/api/support/tickets", request, null, cancellationToken)
            .ConfigureAwait(false);

    public async Task<TicketListResponse> LookupTicketsAsync(
        string userName, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketListResponse>(HttpMethod.Post, "/api/support/lookup",
            new LookupRequest { UserName = userName }, null, cancellationToken).ConfigureAwait(false);

    public async Task<TicketDetail> GetUserTicketAsync(
        int id, string userName, string code, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketDetail>(HttpMethod.Get,
            $"/api/support/tickets/{id}?user={Uri.EscapeDataString(userName)}&code={Uri.EscapeDataString(code)}",
            null, null, cancellationToken).ConfigureAwait(false);

    public async Task<TicketDetail> UserReplyAsync(
        int id, string userName, string code, string body, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketDetail>(HttpMethod.Post, $"/api/support/tickets/{id}/messages",
            new UserReplyRequest { UserName = userName, Code = code, Body = body }, null, cancellationToken)
            .ConfigureAwait(false);

    public async Task<AttachmentDownload> DownloadUserAttachmentAsync(
        int ticketId, string attachmentId, string userName, string code,
        CancellationToken cancellationToken = default) =>
        await DownloadAsync(
            $"/api/support/attachments/{ticketId}/{Uri.EscapeDataString(attachmentId)}" +
            $"?user={Uri.EscapeDataString(userName)}&code={Uri.EscapeDataString(code)}",
            null, cancellationToken).ConfigureAwait(false);

    public async Task<AttachmentDownload> DownloadAdminAttachmentAsync(
        string token, int ticketId, string attachmentId, CancellationToken cancellationToken = default) =>
        await DownloadAsync(
            $"/api/admin/attachments/{ticketId}/{Uri.EscapeDataString(attachmentId)}",
            token, cancellationToken).ConfigureAwait(false);

    public async Task<TicketPackage> AdminExportTicketAsync(
        string token, int id, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketPackage>(HttpMethod.Get, $"/api/admin/tickets/{id}/export", null, token,
            cancellationToken).ConfigureAwait(false);

    public async Task<ImportTicketResponse> AdminImportTicketAsync(
        string token, TicketPackage package, CancellationToken cancellationToken = default) =>
        await SendAsync<ImportTicketResponse>(HttpMethod.Post, "/api/admin/import",
            new AdminTicketImportRequest { Package = package }, token, cancellationToken).ConfigureAwait(false);

    public async Task<TicketPackage> UserExportTicketAsync(
        int id, string userName, string code, CancellationToken cancellationToken = default) =>
        await SendAsync<TicketPackage>(HttpMethod.Get,
            $"/api/support/tickets/{id}/export?user={Uri.EscapeDataString(userName)}&code={Uri.EscapeDataString(code)}",
            null, null, cancellationToken).ConfigureAwait(false);

    public async Task<ImportTicketResponse> UserImportTicketAsync(
        string userName, string code, TicketPackage package, CancellationToken cancellationToken = default) =>
        await SendAsync<ImportTicketResponse>(HttpMethod.Post, "/api/support/import",
            new UserTicketImportRequest { UserName = userName, Code = code, Package = package },
            null, cancellationToken).ConfigureAwait(false);

    public sealed record AttachmentDownload(string FileName, byte[] Content);

    /// <summary>
    /// Indirizzo di un server assistenza condiviso. Vuoto = servizio locale.
    /// Impostato dall'app dalle impostazioni; la variabile GTIT_SUPPORT_SERVER
    /// ha la priorità.
    /// </summary>
    public static string? RemoteBaseUrl { get; set; }

    private static async Task<string> ResolveBaseUrlAsync(CancellationToken cancellationToken)
    {
        var remote = Environment.GetEnvironmentVariable("GTIT_SUPPORT_SERVER");
        if (string.IsNullOrWhiteSpace(remote)) remote = RemoteBaseUrl;
        if (!string.IsNullOrWhiteSpace(remote) &&
            Uri.TryCreate(remote.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return remote.Trim().TrimEnd('/');
        }

        return await BackendHost.GetBaseUrlAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<T> SendAsync<T>(
        HttpMethod method, string path, object? body, string? token, CancellationToken cancellationToken)
    {
        var baseUrl = await ResolveBaseUrlAsync(cancellationToken).ConfigureAwait(false);
        using var request = new HttpRequestMessage(method, baseUrl + path);
        if (body is not null)
        {
            request.Content = new StringContent(
                ApiJson.Serialize(body), Encoding.UTF8, "application/json");
        }
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage response;
        try
        {
            response = await Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BackendException("Il servizio di assistenza non risponde. Riprova tra poco.");
        }
        catch (HttpRequestException)
        {
            throw new BackendException("Servizio di assistenza non disponibile. Riprova tra poco.");
        }

        using (response)
        {
            var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new BackendException(
                    ExtractMessage(payload) ?? $"Errore del servizio ({(int)response.StatusCode}).",
                    response.StatusCode);
            }

            try
            {
                return JsonSerializer.Deserialize<T>(payload, ApiJson.Options)
                    ?? throw new BackendException("Risposta del servizio non valida.");
            }
            catch (JsonException)
            {
                throw new BackendException("Risposta del servizio non valida.");
            }
        }
    }

    private static async Task<AttachmentDownload> DownloadAsync(
        string path, string? token, CancellationToken cancellationToken)
    {
        var baseUrl = await ResolveBaseUrlAsync(cancellationToken).ConfigureAwait(false);
        using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + path);
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage response;
        try
        {
            response = await Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BackendException("Il servizio di assistenza non risponde. Riprova tra poco.");
        }
        catch (HttpRequestException)
        {
            throw new BackendException("Servizio di assistenza non disponibile. Riprova tra poco.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new BackendException(
                    ExtractMessage(payload) ?? "Allegato non disponibile.",
                    response.StatusCode);
            }

            var content = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                           ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                           ?? "allegato";
            return new AttachmentDownload(fileName, content);
        }
    }

    private static string? ExtractMessage(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(payload, ApiJson.Options)?.Message;
        }
        catch
        {
            return null;
        }
    }
}
