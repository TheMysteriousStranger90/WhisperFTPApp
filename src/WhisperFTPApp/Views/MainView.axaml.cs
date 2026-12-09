using System.Reactive.Disposables;
using Avalonia.Controls;
using ReactiveUI;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Views;

internal sealed partial class MainView : UserControl
{
    private CompositeDisposable? _dialogHandlers;

    public MainView()
    {
        InitializeComponent();
    }

    // Showing dialogs is a view concern: the view models only raise interactions.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        _dialogHandlers?.Dispose();
        _dialogHandlers = null;

        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        _dialogHandlers =
        [
            viewModel.Connection.ConfirmUntrustedCertificate.RegisterHandler(async interaction =>
            {
                var trusted = false;
                if (TopLevel.GetTopLevel(this) is Window owner)
                {
                    trusted = await new CertificateTrustDialog(interaction.Input).ShowDialog<bool>(owner);
                }

                interaction.SetOutput(trusted);
            }),
            viewModel.ConfirmAction.RegisterHandler(async interaction =>
            {
                var confirmed = false;
                if (TopLevel.GetTopLevel(this) is Window owner)
                {
                    confirmed = await new ConfirmationDialog(interaction.Input).ShowDialog<bool>(owner);
                }

                interaction.SetOutput(confirmed);
            }),
        ];
    }
}
