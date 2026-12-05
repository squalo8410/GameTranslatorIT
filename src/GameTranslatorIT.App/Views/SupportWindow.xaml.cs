using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GameTranslatorIT.App.Services;
using GameTranslatorIT.App.ViewModels;
using GameTranslatorIT.Server.Contracts;
using Microsoft.Win32;

namespace GameTranslatorIT.App.Views;

public partial class SupportWindow : Window
{
    private readonly BackendClient _client;
    private readonly Action<string> _onUserNameChanged;
    private readonly ObservableCollection<AttachmentPick> _attachments = new();
    private TicketDetail? _detail;
    private string _lookupUserName = string.Empty;
    private bool _busy;

    public SupportWindow(BackendClient client, string suggestedUserName, Action<string> onUserNameChanged)
    {
        InitializeComponent();
        _client = client;
        _onUserNameChanged = onUserNameChanged;

        CategoryCombo.ItemsSource = TicketCategories.All;
        CategoryCombo.SelectedIndex = 0;
        AttachmentList.ItemsSource = _attachments;

        Loaded += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(UserNameBox.Text))
                UserNameBox.Text = suggestedUserName;
            if (string.IsNullOrWhiteSpace(LookupNameBox.Text))
                LookupNameBox.Text = suggestedUserName;
            UserNameBox.Focus();
        };
    }

    private async void Submit_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        ClearFormMessages();

        var userName = UserNameBox.Text.Trim();
        var email = EmailBox.Text.Trim();
        var category = CategoryCombo.SelectedItem as string ?? string.Empty;
        var subject = SubjectBox.Text.Trim();
        var body = BodyBox.Text.Trim();

        if (userName.Length < 2)
        {
            ShowFormError("Il nome utente è obbligatorio (almeno 2 caratteri).");
            UserNameBox.Focus();
            return;
        }
        if (email.Length > 0 && (!email.Contains('@') || !email.Contains('.')))
        {
            ShowFormError("L'indirizzo email non è valido.");
            EmailBox.Focus();
            return;
        }
        if (string.IsNullOrWhiteSpace(category))
        {
            ShowFormError("Scegli una categoria.");
            return;
        }
        if (subject.Length < 3)
        {
            ShowFormError("L'oggetto è obbligatorio (almeno 3 caratteri).");
            SubjectBox.Focus();
            return;
        }
        if (body.Length < 5)
        {
            ShowFormError("La descrizione è obbligatoria (almeno 5 caratteri).");
            BodyBox.Focus();
            return;
        }

        var attachments = new List<AttachmentUpload>();
        try
        {
            foreach (var pick in _attachments)
            {
                var bytes = await File.ReadAllBytesAsync(pick.Path);
                if (bytes.LongLength > GameTranslatorIT.Server.ServerOptions.MaxAttachmentBytes)
                {
                    ShowFormError($"L'allegato '{pick.FileName}' supera il limite di 4 MB.");
                    return;
                }
                attachments.Add(new AttachmentUpload
                {
                    FileName = pick.FileName,
                    ContentBase64 = Convert.ToBase64String(bytes)
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowFormError($"Impossibile leggere un allegato: {ex.Message}");
            return;
        }

        SetBusy(true);
        try
        {
            var created = await _client.CreateTicketAsync(new CreateTicketRequest
            {
                UserName = userName,
                Email = email,
                Category = category,
                Subject = subject,
                Body = body,
                Attachments = attachments
            });

            _onUserNameChanged(userName);
            LookupNameBox.Text = userName;
            CreatedCodeText.Text = $"Codice richiesta: {created.Code}";
            CreatedBox.Visibility = Visibility.Visible;
            SubjectBox.Clear();
            BodyBox.Clear();
            _attachments.Clear();
            await LoadTicketsAsync(userName, created.Id);
        }
        catch (BackendException ex)
        {
            ShowFormError(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void AddAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (_attachments.Count >= GameTranslatorIT.Server.ServerOptions.MaxAttachmentsPerMessage)
        {
            ShowFormError("Puoi allegare al massimo 3 file.");
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Allega un file alla richiesta",
            Multiselect = true,
            Filter = "Immagini e log|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.txt;*.log;*.json|Tutti i file|*.*"
        };
        if (dialog.ShowDialog(this) != true) return;

        foreach (var path in dialog.FileNames)
        {
            if (_attachments.Count >= GameTranslatorIT.Server.ServerOptions.MaxAttachmentsPerMessage)
            {
                ShowFormError("Puoi allegare al massimo 3 file.");
                break;
            }

            var info = new FileInfo(path);
            if (!info.Exists) continue;
            if (info.Length > GameTranslatorIT.Server.ServerOptions.MaxAttachmentBytes)
            {
                ShowFormError($"L'allegato '{info.Name}' supera il limite di 4 MB.");
                continue;
            }
            if (_attachments.Any(a => string.Equals(a.Path, info.FullName, StringComparison.OrdinalIgnoreCase)))
                continue;
            _attachments.Add(new AttachmentPick(info.FullName));
        }
    }

    private void RemoveAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (AttachmentList.SelectedItem is AttachmentPick pick)
            _attachments.Remove(pick);
    }

    private async void Lookup_Click(object sender, RoutedEventArgs e) =>
        await LoadTicketsAsync(LookupNameBox.Text.Trim(), null);

    private async void RefreshTickets_Click(object sender, RoutedEventArgs e)
    {
        var selected = (TicketsList.SelectedItem as TicketRow)?.Id;
        await LoadTicketsAsync(LookupNameBox.Text.Trim(), selected);
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (TicketsList.SelectedItem is not TicketRow row)
        {
            ShowTicketsError("Seleziona una richiesta da esportare.");
            return;
        }

        try
        {
            var package = await _client.UserExportTicketAsync(row.Id, _lookupUserName, row.Code);
            var dialog = new SaveFileDialog
            {
                Title = "Esporta richiesta di assistenza",
                Filter = "Richiesta GameTranslator IT (*.gtiticket)|*.gtiticket|JSON (*.json)|*.json|Tutti i file|*.*",
                FileName = SafeFileName(package.Code) + ".gtiticket",
                DefaultExt = ".gtiticket",
                AddExtension = true
            };
            if (dialog.ShowDialog(this) != true) return;

            var json = JsonSerializer.Serialize(
                package, new JsonSerializerOptions(ApiJson.Options) { WriteIndented = true });
            await File.WriteAllTextAsync(dialog.FileName, json);
            MessageBox.Show(this,
                $"Richiesta esportata in:\n{dialog.FileName}\n\nInvia questo file all'amministratore per farla arrivare su un altro PC.",
                "Esporta richiesta", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (BackendException ex)
        {
            ShowTicketsError(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowTicketsError($"Impossibile salvare il file: {ex.Message}");
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importa una richiesta di assistenza",
            Filter = "Richiesta GameTranslator IT (*.gtiticket)|*.gtiticket|JSON (*.json)|*.json|Tutti i file|*.*"
        };
        if (dialog.ShowDialog(this) != true) return;

        TicketPackage? package;
        try
        {
            package = ApiJson.Deserialize<TicketPackage>(await File.ReadAllTextAsync(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ShowTicketsError("Il file selezionato non è una richiesta GameTranslator IT valida.");
            return;
        }

        if (package is null || string.IsNullOrWhiteSpace(package.Code) ||
            string.IsNullOrWhiteSpace(package.UserName))
        {
            ShowTicketsError("Il file selezionato non è una richiesta GameTranslator IT valida.");
            return;
        }

        SetBusy(true);
        try
        {
            var imported = await _client.UserImportTicketAsync(package.UserName, package.Code, package);
            _lookupUserName = package.UserName;
            LookupNameBox.Text = package.UserName;
            await LoadTicketsAsync(package.UserName, imported.Ticket.Ticket.Id);

            var message = imported.Created
                ? "Richiesta importata correttamente."
                : imported.AddedMessages > 0
                    ? $"Importati {imported.AddedMessages} nuovi messaggi."
                    : "La richiesta era già aggiornata: nessun nuovo messaggio da importare.";
            MessageBox.Show(this, message, "Importa richiesta",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (BackendException ex)
        {
            ShowTicketsError(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        return cleaned.Length == 0 ? "richiesta" : cleaned;
    }

    private async Task LoadTicketsAsync(string userName, int? selectId)
    {
        if (userName.Length < 2)
        {
            ShowTicketsError("Inserisci il nome utente usato nella richiesta.");
            return;
        }

        try
        {
            TicketsError.Visibility = Visibility.Collapsed;
            _lookupUserName = userName;
            var response = await _client.LookupTicketsAsync(userName);
            var rows = response.Tickets.Select(t => new TicketRow(t)).ToList();
            TicketsList.ItemsSource = rows;
            TicketsEmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (selectId is { } id)
            {
                var match = rows.FirstOrDefault(r => r.Id == id);
                if (match is not null) TicketsList.SelectedItem = match;
            }
            else if (rows.Count == 0)
            {
                ClearThread();
            }
        }
        catch (BackendException ex)
        {
            ShowTicketsError(ex.Message);
        }
    }

    private async void Ticket_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (TicketsList.SelectedItem is not TicketRow row) return;
        try
        {
            TicketsError.Visibility = Visibility.Collapsed;
            _detail = await _client.GetUserTicketAsync(row.Id, _lookupUserName, row.Code);
            RenderDetail();
        }
        catch (BackendException ex)
        {
            ShowTicketsError(ex.Message);
        }
    }

    private async void Reply_Click(object sender, RoutedEventArgs e)
    {
        if (_detail is null || _busy) return;
        var body = ReplyBox.Text.Trim();
        if (body.Length < 2)
        {
            ShowTicketsError("Scrivi un messaggio di almeno 2 caratteri.");
            return;
        }

        SetBusy(true);
        try
        {
            _detail = await _client.UserReplyAsync(
                _detail.Ticket.Id, _lookupUserName, _detail.Ticket.Code, body);
            ReplyBox.Clear();
            RenderDetail();
            await LoadTicketsAsync(_lookupUserName, _detail.Ticket.Id);
        }
        catch (BackendException ex)
        {
            ShowTicketsError(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void RenderDetail()
    {
        if (_detail is null) return;
        var ticket = _detail.Ticket;
        TicketHeaderText.Text = $"{ticket.Code} — {ticket.Subject}";
        TicketMetaText.Text = $"{ticket.UserName} · {ticket.Category} · {ticket.Status} · aggiornata il {ticket.UpdatedAt.ToLocalTime():dd/MM/yyyy HH:mm}";
        MessagesList.ItemsSource = _detail.Messages.Select(m => new MessageRow(m)).ToList();

        var closed = string.Equals(ticket.Status, TicketStatuses.Closed, StringComparison.OrdinalIgnoreCase);
        ReplyBox.IsEnabled = !closed;
        ReplyButton.IsEnabled = !closed;
        ExportTicketButton.IsEnabled = true;
        ReplyHint.Text = closed
            ? "La richiesta è chiusa: apri una nuova richiesta se serve altro aiuto."
            : "Scrivi una risposta per questa richiesta.";
    }

    private void ClearThread()
    {
        _detail = null;
        TicketHeaderText.Text = "Seleziona una richiesta dall'elenco.";
        TicketMetaText.Text = string.Empty;
        MessagesList.ItemsSource = null;
        ReplyBox.IsEnabled = false;
        ReplyButton.IsEnabled = false;
        ExportTicketButton.IsEnabled = false;
        ReplyHint.Text = "Seleziona una richiesta per rispondere.";
    }

    private async void OpenUserAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AttachmentDto attachment } || _detail is null) return;
        try
        {
            var download = await _client.DownloadUserAttachmentAsync(
                _detail.Ticket.Id, attachment.Id, _lookupUserName, _detail.Ticket.Code);
            AttachmentLauncher.Open(download.FileName, download.Content);
        }
        catch (BackendException ex)
        {
            ShowTicketsError(ex.Message);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        SubmitButton.IsEnabled = !busy;
        ReplyButton.IsEnabled = !busy && _detail is not null &&
            !string.Equals(_detail.Ticket.Status, TicketStatuses.Closed, StringComparison.OrdinalIgnoreCase);
        ExportTicketButton.IsEnabled = !busy && _detail is not null;
        SubmitButton.Content = busy ? "Invio…" : "INVIA RICHIESTA";
    }

    private void ShowFormError(string message)
    {
        FormError.Text = message;
        FormError.Visibility = Visibility.Visible;
    }

    private void ShowTicketsError(string message)
    {
        TicketsError.Text = message;
        TicketsError.Visibility = Visibility.Visible;
    }

    private void ClearFormMessages()
    {
        FormError.Visibility = Visibility.Collapsed;
        CreatedBox.Visibility = Visibility.Collapsed;
    }
}

internal static class AttachmentLauncher
{
    public static void Open(string fileName, byte[] content)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "allegato";
        var folder = Path.Combine(Path.GetTempPath(), "GameTranslatorIT", "Allegati",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, safeName);
        File.WriteAllBytes(path, content);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
