using Avalonia.Controls;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Views;

internal sealed partial class MainView : UserControl
{
    private IDisposable? _certificateHandler;

    public MainView()
    {
        InitializeComponent();
    }

    // Showing a dialog is a view concern: the view model only raises the interaction.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        _certificateHandler?.Dispose();
        _certificateHandler = (DataContext as MainWindowViewModel)?.Connection.ConfirmUntrustedCertificate
            .RegisterHandler(async interaction =>
            {
                var trusted = false;
                if (TopLevel.GetTopLevel(this) is Window owner)
                {
                    trusted = await new CertificateTrustDialog(interaction.Input).ShowDialog<bool>(owner);
                }

                interaction.SetOutput(trusted);
            });
    }
}
