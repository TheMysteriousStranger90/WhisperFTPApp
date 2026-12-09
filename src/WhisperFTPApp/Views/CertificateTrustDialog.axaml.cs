using Avalonia.Controls;
using Avalonia.Interactivity;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Views;

/// <summary>Asks whether to trust a server certificate; closes with <see langword="true"/> only on "Trust".</summary>
internal sealed partial class CertificateTrustDialog : Window
{
    public CertificateTrustDialog()
    {
        InitializeComponent();
    }

    public CertificateTrustDialog(CertificateInfo certificate) : this()
    {
        DataContext = certificate;
    }

    private void OnTrustClick(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
