using GameTranslatorIT.Server.Contracts;

namespace GameTranslatorIT.App.ViewModels;

/// <summary>Riga dell'elenco ticket usata dalle finestre di assistenza.</summary>
public sealed class TicketRow
{
    public TicketRow(TicketSummary ticket) => Ticket = ticket;

    public TicketSummary Ticket { get; }
    public int Id => Ticket.Id;
    public string Code => Ticket.Code;
    public string Subject => Ticket.Subject;
    public string UserName => Ticket.UserName;
    public string Email => Ticket.Email;
    public string Category => Ticket.Category;
    public string Status => Ticket.Status;
    public string UpdatedText => Ticket.UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    public string Title => $"{Ticket.Code} — {Ticket.Subject}";
    public string Subtitle => $"{Ticket.UserName} · {Ticket.Status} · {UpdatedText}";
    public string AdminLine => $"{Ticket.UserName} · {Ticket.Email}";
    public override string ToString() => Title;
}

/// <summary>Messaggio visualizzato nella conversazione di un ticket.</summary>
public sealed class MessageRow
{
    public MessageRow(TicketMessageDto message)
    {
        Id = message.Id;
        Author = message.Author;
        IsAdmin = message.IsAdmin;
        Body = message.Body;
        WhenText = message.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        Attachments = message.Attachments;
    }

    public int Id { get; }
    public string Author { get; }
    public bool IsAdmin { get; }
    public string Body { get; }
    public string WhenText { get; }
    public List<AttachmentDto> Attachments { get; }
    public string AuthorLine => IsAdmin ? $"{Author} · Assistenza" : Author;
}

/// <summary>Allegato scelto nel modulo, prima dell'invio.</summary>
public sealed class AttachmentPick
{
    public AttachmentPick(string path)
    {
        Path = path;
        FileName = System.IO.Path.GetFileName(path);
    }

    public string Path { get; }
    public string FileName { get; }
}
