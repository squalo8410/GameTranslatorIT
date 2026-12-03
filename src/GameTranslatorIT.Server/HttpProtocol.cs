using System.Net;
using System.Text;
using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.Server;

public sealed class HttpProtocolException : Exception
{
    public HttpProtocolException(int statusCode, string message) : base(message) => StatusCode = statusCode;
    public int StatusCode { get; }
}

public sealed class HttpRequest
{
    public string Method { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public Dictionary<string, string> Query { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Headers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public byte[] Body { get; init; } = Array.Empty<byte>();

    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;

    public T? BodyAs<T>() where T : class
    {
        if (Body.Length == 0) return null;
        try
        {
            return ApiJson.Deserialize<T>(Encoding.UTF8.GetString(Body));
        }
        catch
        {
            return null;
        }
    }

    public static async Task<HttpRequest?> ReadAsync(Stream stream, int maxBodyBytes, CancellationToken cancellationToken)
    {
        const int maxHeaderBytes = 32 * 1024;
        var header = new MemoryStream();
        var single = new byte[1];
        while (header.Length < maxHeaderBytes)
        {
            var read = await stream.ReadAsync(single, cancellationToken).ConfigureAwait(false);
            if (read == 0) return null;
            header.WriteByte(single[0]);
            if (header.Length >= 4)
            {
                var data = header.GetBuffer();
                var length = (int)header.Length;
                if (data[length - 4] == '\r' && data[length - 3] == '\n' &&
                    data[length - 2] == '\r' && data[length - 1] == '\n')
                    break;
            }
        }

        if (header.Length >= maxHeaderBytes)
            throw new HttpProtocolException(431, "Intestazioni della richiesta troppo grandi.");

        var headerText = Encoding.ASCII.GetString(header.GetBuffer(), 0, (int)header.Length);
        var lines = headerText.Split("\r\n", StringSplitOptions.None);
        if (lines.Length == 0 || string.IsNullOrWhiteSpace(lines[0]))
            throw new HttpProtocolException(400, "Richiesta HTTP non valida.");

        var requestLine = lines[0].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (requestLine.Length < 2)
            throw new HttpProtocolException(400, "Richiesta HTTP non valida.");

        var method = requestLine[0].ToUpperInvariant();
        var target = requestLine[1];

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrEmpty(lines[i])) continue;
            var colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
        }

        var path = target;
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var question = target.IndexOf('?');
        if (question >= 0)
        {
            path = target[..question];
            foreach (var pair in target[(question + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('=');
                var key = eq < 0 ? pair : pair[..eq];
                var value = eq < 0 ? string.Empty : pair[(eq + 1)..];
                query[Uri.UnescapeDataString(key)] = Uri.UnescapeDataString(value.Replace('+', ' '));
            }
        }

        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(path, UriKind.Absolute, out var absolute))
                path = absolute.AbsolutePath;
        }

        path = Uri.UnescapeDataString(path);

        var contentLength = 0;
        if (headers.TryGetValue("Content-Length", out var lengthText) &&
            (!int.TryParse(lengthText, out contentLength) || contentLength < 0))
            throw new HttpProtocolException(400, "Lunghezza del contenuto non valida.");

        if (contentLength > maxBodyBytes)
            throw new HttpProtocolException(413, "Contenuto della richiesta troppo grande.");

        if (headers.TryGetValue("Expect", out var expect) &&
            expect.Contains("100-continue", StringComparison.OrdinalIgnoreCase))
        {
            var continueBytes = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
            await stream.WriteAsync(continueBytes, cancellationToken).ConfigureAwait(false);
        }

        var body = contentLength == 0 ? Array.Empty<byte>() : new byte[contentLength];
        if (contentLength > 0)
        {
            var offset = 0;
            while (offset < contentLength)
            {
                var read = await stream.ReadAsync(body.AsMemory(offset, contentLength - offset), cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0) throw new HttpProtocolException(400, "Contenuto della richiesta incompleto.");
                offset += read;
            }
        }

        return new HttpRequest
        {
            Method = method,
            Path = path,
            Query = query,
            Headers = headers,
            Body = body
        };
    }
}

public sealed class HttpResponse
{
    public int StatusCode { get; init; } = 200;
    public string ContentType { get; init; } = "application/json; charset=utf-8";
    public byte[] Body { get; init; } = Array.Empty<byte>();
    public string? DownloadFileName { get; init; }

    public static HttpResponse Json<T>(T value, int statusCode = 200) => new()
    {
        StatusCode = statusCode,
        Body = Encoding.UTF8.GetBytes(ApiJson.Serialize(value))
    };

    public static HttpResponse Error(int statusCode, string message) =>
        Json(new ErrorResponse { Message = message }, statusCode);

    public static HttpResponse File(AttachmentDownload download) => new()
    {
        StatusCode = 200,
        ContentType = "application/octet-stream",
        Body = download.Content,
        DownloadFileName = download.FileName
    };

    public async Task WriteAsync(Stream stream, CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        builder.Append("HTTP/1.1 ").Append(StatusCode).Append(' ').Append(ReasonPhrase(StatusCode)).Append("\r\n");
        builder.Append("Content-Type: ").Append(ContentType).Append("\r\n");
        builder.Append("Content-Length: ").Append(Body.Length).Append("\r\n");
        builder.Append("Cache-Control: no-store\r\n");
        builder.Append("X-Content-Type-Options: nosniff\r\n");
        builder.Append("Connection: close\r\n");
        if (!string.IsNullOrEmpty(DownloadFileName))
        {
            var ascii = DownloadFileName.Select(c => c < 32 || c > 126 || c == '"' ? '_' : c).ToArray();
            builder.Append("Content-Disposition: attachment; filename=\"")
                .Append(new string(ascii)).Append("\"; filename*=UTF-8''")
                .Append(Uri.EscapeDataString(DownloadFileName)).Append("\r\n");
        }
        builder.Append("\r\n");

        var head = Encoding.ASCII.GetBytes(builder.ToString());
        await stream.WriteAsync(head, cancellationToken).ConfigureAwait(false);
        if (Body.Length > 0)
            await stream.WriteAsync(Body, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string ReasonPhrase(int status) => status switch
    {
        200 => "OK",
        201 => "Created",
        400 => "Bad Request",
        401 => "Unauthorized",
        404 => "Not Found",
        405 => "Method Not Allowed",
        409 => "Conflict",
        413 => "Payload Too Large",
        415 => "Unsupported Media Type",
        429 => "Too Many Requests",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        _ => "Status"
    };
}

/// <summary>Orologio condiviso per l'arresto automatico del servizio inattivo.</summary>
public sealed class ActivityClock
{
    private long _ticks = DateTime.UtcNow.Ticks;

    public DateTimeOffset LastActivity => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    public void Touch() => Interlocked.Exchange(ref _ticks, DateTime.UtcNow.Ticks);
}
