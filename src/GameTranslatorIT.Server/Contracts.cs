using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameTranslatorIT.Server.Contracts;

/// <summary>Opzioni JSON condivise tra client e servizio locale.</summary>
public static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false
    };

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}

public sealed class HealthResponse
{
    public string Status { get; set; } = "ok";
    public string Product { get; set; } = "GameTranslator IT";
    public string Version { get; set; } = string.Empty;
}

/// <summary>Contenuto del file endpoint letto dal client per conoscere la porta effettiva.</summary>
public sealed class EndpointInfo
{
    public int Port { get; set; }
    public int ProcessId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
}

public sealed class LoginRequest
{
    public string Password { get; set; } = string.Empty;
}

public sealed class LoginResponse
{
    public string Token { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class ErrorResponse
{
    public string Message { get; set; } = string.Empty;
}

public sealed class MessageResponse
{
    public string Message { get; set; } = string.Empty;
}

public sealed class SessionResponse
{
    public bool Authenticated { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class ChangePasswordRequest
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class AttachmentDto
{
    public string Id { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long Size { get; set; }
}

public sealed class AttachmentUpload
{
    public string FileName { get; set; } = string.Empty;
    public string ContentBase64 { get; set; } = string.Empty;
}

public sealed class TicketMessageDto
{
    public int Id { get; set; }
    public string Author { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public List<AttachmentDto> Attachments { get; set; } = new();
}

public sealed class TicketSummary
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public int MessageCount { get; set; }
}

public sealed class TicketDetail
{
    public TicketSummary Ticket { get; set; } = new();
    public List<TicketMessageDto> Messages { get; set; } = new();
}

public sealed class CreateTicketRequest
{
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public List<AttachmentUpload> Attachments { get; set; } = new();
}

public sealed class CreateTicketResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class LookupRequest
{
    public string UserName { get; set; } = string.Empty;
}

public sealed class TicketListResponse
{
    public List<TicketSummary> Tickets { get; set; } = new();
}

public sealed class UserReplyRequest
{
    public string UserName { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}

public sealed class AdminReplyRequest
{
    public string Body { get; set; } = string.Empty;
}

public sealed class StatusRequest
{
    public string Status { get; set; } = string.Empty;
}

/// <summary>Allegato contenuto in un file di scambio della richiesta (base64).</summary>
public sealed class TicketPackageAttachment
{
    public string FileName { get; set; } = string.Empty;
    public long Size { get; set; }
    public string ContentBase64 { get; set; } = string.Empty;
}

public sealed class TicketPackageMessage
{
    public string Author { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public List<TicketPackageAttachment> Attachments { get; set; } = new();
}

/// <summary>
/// Richiesta di assistenza esportabile su file. Serve a scambiare una richiesta
/// tra PC diversi quando non è configurato un server assistenza condiviso.
/// </summary>
public sealed class TicketPackage
{
    public int FormatVersion { get; set; } = 1;
    public DateTimeOffset ExportedAt { get; set; }
    public string Code { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Status { get; set; } = TicketStatuses.Open;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<TicketPackageMessage> Messages { get; set; } = new();
}

public sealed class UserTicketImportRequest
{
    public string UserName { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public TicketPackage Package { get; set; } = new();
}

public sealed class AdminTicketImportRequest
{
    public TicketPackage Package { get; set; } = new();
}

public sealed class ImportTicketResponse
{
    public TicketDetail Ticket { get; set; } = new();
    public bool Created { get; set; }
    public int AddedMessages { get; set; }
}

/// <summary>Stati ammessi per una richiesta di assistenza.</summary>
public static class TicketStatuses
{
    public const string Open = "Aperto";
    public const string InProgress = "In lavorazione";
    public const string Closed = "Chiuso";

    public static readonly string[] All = { Open, InProgress, Closed };

    public static bool IsValid(string? status) =>
        All.Any(s => string.Equals(s, status, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Categorie ammesse per una richiesta di assistenza.</summary>
public static class TicketCategories
{
    public static readonly string[] All =
    {
        "Problema tecnico",
        "Traduzione",
        "Audio e voce",
        "Aggiornamento",
        "Altro"
    };

    public static bool IsValid(string? category) =>
        All.Any(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase));
}
