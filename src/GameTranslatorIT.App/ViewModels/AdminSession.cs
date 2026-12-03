using System.ComponentModel;
using System.Net;
using System.Runtime.CompilerServices;
using GameTranslatorIT.App.Services;

namespace GameTranslatorIT.App.ViewModels;

/// <summary>
/// Sessione amministratore solo in memoria. Il token arriva dal servizio locale
/// dopo la verifica della password; non viene mai salvato su disco e non viene
/// ripristinato all'avvio: ogni avvio richiede un nuovo accesso esplicito.
/// </summary>
public sealed class AdminSession : INotifyPropertyChanged
{
    private readonly BackendClient _client;
    private string? _token;
    private DateTimeOffset? _expiresAt;

    public AdminSession(BackendClient client) => _client = client;

    public bool IsAdmin => !string.IsNullOrWhiteSpace(_token) &&
                           (_expiresAt is null || _expiresAt > DateTimeOffset.UtcNow);

    public DateTimeOffset? ExpiresAt => _expiresAt;

    public event PropertyChangedEventHandler? PropertyChanged;

    public async Task<(bool Success, string Error)> LoginAsync(string password)
    {
        try
        {
            var response = await _client.LoginAsync(password).ConfigureAwait(false);
            _token = response.Token;
            _expiresAt = response.ExpiresAt;
            OnPropertyChanged(nameof(IsAdmin));
            OnPropertyChanged(nameof(ExpiresAt));
            return (true, string.Empty);
        }
        catch (BackendException ex)
        {
            return (false, ex.Message);
        }
        catch (Exception)
        {
            return (false, "Servizio di assistenza non disponibile. Riprova tra poco.");
        }
    }

    public async Task LogoutAsync()
    {
        var token = _token;
        _token = null;
        _expiresAt = null;
        OnPropertyChanged(nameof(IsAdmin));
        OnPropertyChanged(nameof(ExpiresAt));

        if (string.IsNullOrWhiteSpace(token)) return;
        try
        {
            await _client.LogoutAsync(token).ConfigureAwait(false);
        }
        catch
        {
            // La sessione locale è comunque terminata; quella sul servizio scadrà.
        }
    }

    public string RequireToken()
    {
        ClearIfExpired();
        if (IsAdmin && _token is not null) return _token;
        throw new BackendException(
            "Sessione amministratore non valida o scaduta. Effettua un nuovo accesso.",
            HttpStatusCode.Unauthorized);
    }

    public void ClearIfExpired()
    {
        if (!IsAdmin && _token is not null)
        {
            _token = null;
            _expiresAt = null;
            OnPropertyChanged(nameof(IsAdmin));
            OnPropertyChanged(nameof(ExpiresAt));
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
