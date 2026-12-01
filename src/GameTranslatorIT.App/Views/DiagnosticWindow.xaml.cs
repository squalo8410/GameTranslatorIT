using System.Diagnostics;
using System.IO;
using System.Windows;
using GameTranslatorIT.App.Services;

namespace GameTranslatorIT.App.Views;

public partial class DiagnosticWindow : Window
{
    public DiagnosticWindow()
    {
        InitializeComponent();
        var work = SystemParameters.WorkArea;
        Left = Math.Max(work.Left, work.Left + (work.Width - Width) / 2);
        Top = Math.Max(work.Top, work.Top + (work.Height - Height) / 2);
        Refresh();
    }

    private void Refresh()
    {
        PathText.Text = $"File: {DiagnosticLogService.LogPath}";
        LogBox.Text = DiagnosticLogService.ReadTail();
        LogBox.ScrollToEnd();
        ErrorBox.Text = DiagnosticLogService.ReadErrors();
        ErrorBox.ScrollToEnd();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(DiagnosticLogService.LogPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Impossibile aprire il log: {ex.Message}", "Log", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        var text = $"=== LOG ===\n{LogBox.Text}\n\n=== ERRORI ===\n{ErrorBox.Text}";
        Clipboard.SetText(text);
        MessageBox.Show("Log copiato negli appunti.", "Log", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
