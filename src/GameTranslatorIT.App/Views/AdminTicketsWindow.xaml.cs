using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using GameTranslatorIT.App.Services;
using GameTranslatorIT.App.ViewModels;
using GameTranslatorIT.Server.Contracts;
using Microsoft.Win32;

namespace GameTranslatorIT.App.Views;

public partial class AdminTicketsWindow : Window
{
    private readonly BackendClient _client;
    private readonly AdminSession _session;
    private TicketDetail? _detail;
    private bool _busy;

    public AdminTicketsWindow(BackendClient client, AdminSession session, string version)
    {
        InitializeComponent();
        _client = client;
        _session = session;

        StatusFilter.ItemsSource = new[] { "Tutti" }.Concat(TicketStatuses.All).ToList();
        StatusFilter.SelectedIndex = 0;
        TicketStatusCombo.ItemsSource = TicketStatuses.All;
        AdminInfoText.Text = session.ExpiresAt is { } expires
            ? $"Sessione amministratore valida fino alle {expires.ToLocalTime():HH:mm}. Versione {version}."
            : $"Sessione amministratore attiva. Versione {version}.";

        Loaded += async (_, _) => await LoadTicketsAsync(null);
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) =>
        await LoadTicketsAsync((TicketsList.SelectedItem as TicketRow)?.Id);

    private async void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        await LoadTicketsAsync((TicketsList.SelectedItem as TicketRow)?.Id);
    }

    private async Task LoadTicketsAsync(int? selectId)
    {
        if (_busy) return;
        try
        {
            ListError.Visibility = Visibility.Collapsed;
            var status = StatusFilter.SelectedItem as string;
            if (string.Equals(status, "Tutti", StringComparison.OrdinalIgnoreCase)) status = null;
            var search = SearchBox.Text.Trim();
            var response = await _client.ListAllTicketsAsync(
                _session.RequireToken(), status, search.Length == 0 ? null : search);

            var rows = response.Tickets.Select(t => new TicketRow(t)).ToList();
            TicketsList.ItemsSource = rows;
            CountText.Text = rows.Count == 1 ? "1 richiesta" : $"{rows.Count} richieste";

            var hasRows = rows.Count > 0;
            TicketsList.Visibility = hasRows ? Visibility.Visible : Visibility.Collapsed;
            EmptyListPanel.Visibility = hasRows ? Visibility.Collapsed : Visibility.Visible;

            if (selectId is { } id)
            {
                var match = rows.FirstOrDefault(r => r.Id == id);
                if (match is not null) TicketsList.SelectedItem = match;
                else ClearDetail(!hasRows);
            }
            else if (!hasRows)
            {
                ClearDetail(true);
            }
        }
        catch (BackendException ex)
        {
            ShowListError(ex.Message);
        }
    }

    private async void Ticket_Selected(object sender, SelectionChangedEventArgs e)
    {
        if (TicketsList.SelectedItem is not TicketRow row) return;
        try
        {
            DetailError.Visibility = Visibility.Collapsed;
            _detail = await _client.AdminGetTicketAsync(_session.RequireToken(), row.Id);
            RenderDetail();
        }
        catch (BackendException ex)
        {
            ShowDetailError(ex.Message);
        }
    }

    private async void Reply_Click(object sender, RoutedEventArgs e)
    {
        if (_detail is null || _busy) return;
        var body = ReplyBox.Text.Trim();
        if (body.Length < 2)
        {
            ShowDetailError("Scrivi una risposta di almeno 2 caratteri.");
            return;
        }

        SetBusy(true);
        try
        {
            _detail = await _client.AdminReplyAsync(_session.RequireToken(), _detail.Ticket.Id, body);
            ReplyBox.Clear();
            RenderDetail();
            await LoadTicketsAsync(_detail.Ticket.Id);
        }
        catch (BackendException ex)
        {
            ShowDetailError(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void ApplyStatus_Click(object sender, RoutedEventArgs e)
    {
        if (_detail is null || _busy) return;
        var status = TicketStatusCombo.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(status)) return;

        SetBusy(true);
        try
        {
            _detail = await _client.AdminSetStatusAsync(_session.RequireToken(), _detail.Ticket.Id, status);
            RenderDetail();
            await LoadTicketsAsync(_detail.Ticket.Id);
        }
        catch (BackendException ex)
        {
            ShowDetailError(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_detail is null)
        {
            ShowDetailError("Seleziona una richiesta da esportare.");
            return;
        }

        try
        {
            var package = await _client.AdminExportTicketAsync(_session.RequireToken(), _detail.Ticket.Id);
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
                $"Richiesta esportata in:\n{dialog.FileName}\n\nInvia questo file all'utente: potrà importarlo nella Chat Assistenza del suo PC.",
                "Esporta richiesta", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (BackendException ex)
        {
            ShowDetailError(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowDetailError($"Impossibile salvare il file: {ex.Message}");
        }
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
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
            ShowListError("Il file selezionato non è una richiesta GameTranslator IT valida.");
            return;
        }

        if (package is null || string.IsNullOrWhiteSpace(package.Code) ||
            string.IsNullOrWhiteSpace(package.UserName))
        {
            ShowListError("Il file selezionato non è una richiesta GameTranslator IT valida.");
            return;
        }

        SetBusy(true);
        try
        {
            ListError.Visibility = Visibility.Collapsed;
            var imported = await _client.AdminImportTicketAsync(_session.RequireToken(), package);
            await LoadTicketsAsync(imported.Ticket.Ticket.Id);

            var message = imported.Created
                ? $"Richiesta {package.Code} di {package.UserName} importata correttamente."
                : imported.AddedMessages > 0
                    ? $"Importati {imported.AddedMessages} nuovi messaggi nella richiesta {package.Code}."
                    : $"La richiesta {package.Code} era già aggiornata: nessun nuovo messaggio.";
            MessageBox.Show(this, message, "Importa richiesta",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (BackendException ex)
        {
            ShowListError(ex.Message);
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

    private void RenderDetail()
    {
        if (_detail is null) return;
        var ticket = _detail.Ticket;
        TicketHeaderText.Text = $"{ticket.Code} — {ticket.Subject}";
        TicketMetaText.Text =
            $"{ticket.UserName} · {ticket.Email} · {ticket.Category} · {ticket.Status} · creata il {ticket.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}";
        MessagesList.ItemsSource = _detail.Messages.Select(m => new MessageRow(m)).ToList();
        TicketStatusCombo.SelectedItem = TicketStatuses.All
            .FirstOrDefault(s => string.Equals(s, ticket.Status, StringComparison.OrdinalIgnoreCase));
        ReplyHintText.Text = "Risposta amministratore: verrà salvata nel servizio e mostrata all'utente.";
        ReplyBox.IsEnabled = true;
        ReplyButton.IsEnabled = true;
        TicketStatusCombo.IsEnabled = true;
        ApplyStatusButton.IsEnabled = true;
        ExportButton.IsEnabled = true;
    }

    private async void OpenAdminAttachment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AttachmentDto attachment } || _detail is null) return;
        try
        {
            var download = await _client.DownloadAdminAttachmentAsync(
                _session.RequireToken(), _detail.Ticket.Id, attachment.Id);
            AttachmentLauncher.Open(download.FileName, download.Content);
        }
        catch (BackendException ex)
        {
            ShowDetailError(ex.Message);
        }
    }

    private void ClearDetail(bool emptyList = false)
    {
        _detail = null;
        TicketHeaderText.Text = emptyList
            ? "Nessuna richiesta presente."
            : "Seleziona una richiesta dall'elenco.";
        TicketMetaText.Text = string.Empty;
        MessagesList.ItemsSource = null;
        ReplyBox.IsEnabled = false;
        ReplyButton.IsEnabled = false;
        TicketStatusCombo.IsEnabled = false;
        ApplyStatusButton.IsEnabled = false;
        ExportButton.IsEnabled = false;
        ReplyHintText.Text = emptyList
            ? "Le nuove richieste compariranno qui dopo un aggiornamento dell'elenco."
            : "Seleziona una richiesta per rispondere.";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ReplyButton.IsEnabled = !busy && _detail is not null;
        ApplyStatusButton.IsEnabled = !busy && _detail is not null;
        ExportButton.IsEnabled = !busy && _detail is not null;
        ReplyButton.Content = busy ? "Invio…" : "INVIA RISPOSTA";
    }

    private void ShowListError(string message)
    {
        ListError.Text = message;
        ListError.Visibility = Visibility.Visible;
    }

    private void ShowDetailError(string message)
    {
        DetailError.Text = message;
        DetailError.Visibility = Visibility.Visible;
    }
}
