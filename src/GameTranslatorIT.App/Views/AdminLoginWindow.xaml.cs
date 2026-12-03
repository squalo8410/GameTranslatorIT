using System.Windows;
using GameTranslatorIT.App.ViewModels;

namespace GameTranslatorIT.App.Views;

public partial class AdminLoginWindow : Window
{
    private readonly AdminSession _session;
    private bool _syncing;

    public AdminLoginWindow(AdminSession session)
    {
        InitializeComponent();
        _session = session;
        Loaded += (_, _) => PasswordBox.Focus();
    }

    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing) return;
        _syncing = true;
        PasswordVisibleBox.Text = PasswordBox.Password;
        _syncing = false;
    }

    private void PasswordVisibleBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_syncing) return;
        _syncing = true;
        PasswordBox.Password = PasswordVisibleBox.Text;
        _syncing = false;
    }

    private void ShowPassword_Changed(object sender, RoutedEventArgs e)
    {
        var show = ShowPasswordCheck.IsChecked == true;
        if (show)
        {
            PasswordVisibleBox.Text = PasswordBox.Password;
            PasswordBox.Visibility = Visibility.Collapsed;
            PasswordVisibleBox.Visibility = Visibility.Visible;
            PasswordVisibleBox.Focus();
            PasswordVisibleBox.CaretIndex = PasswordVisibleBox.Text.Length;
        }
        else
        {
            PasswordBox.Password = PasswordVisibleBox.Text;
            PasswordVisibleBox.Visibility = Visibility.Collapsed;
            PasswordBox.Visibility = Visibility.Visible;
            PasswordBox.Focus();
        }
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        var password = ShowPasswordCheck.IsChecked == true
            ? PasswordVisibleBox.Text
            : PasswordBox.Password;

        if (string.IsNullOrEmpty(password))
        {
            ShowError("Inserisci la password amministratore.");
            return;
        }

        SetBusy(true);
        var result = await _session.LoginAsync(password);
        SetBusy(false);

        if (result.Success)
        {
            DialogResult = true;
            return;
        }

        ShowError(result.Error);
        _syncing = true;
        PasswordBox.Clear();
        PasswordVisibleBox.Clear();
        _syncing = false;
        if (ShowPasswordCheck.IsChecked == true) PasswordVisibleBox.Focus();
        else PasswordBox.Focus();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SetBusy(bool busy)
    {
        LoginButton.IsEnabled = !busy;
        LoginButton.Content = busy ? "Verifica…" : "Accedi";
        PasswordBox.IsEnabled = !busy;
        PasswordVisibleBox.IsEnabled = !busy;
        ShowPasswordCheck.IsEnabled = !busy;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
