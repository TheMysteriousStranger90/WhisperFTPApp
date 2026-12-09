using System.Reactive.Disposables;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ReactiveUI;
using ReactiveUI.Binding.Reactive;
using ReactiveUI.Reactive;
using WhisperFTPApp.ViewModels;

namespace WhisperFTPApp.Views;

internal sealed partial class MainView : UserControl
{
    private CompositeDisposable? _dialogHandlers;

    public MainView()
    {
        InitializeComponent();
    }

    // Showing dialogs is a view concern: the view models only raise interactions. The view is kept while
    // other pages are shown, so the handlers live only while it is on screen and has a window to own dialogs.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        RegisterDialogHandlers();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        UnregisterDialogHandlers();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (VisualRoot is not null)
        {
            RegisterDialogHandlers();
        }
    }

    private void RegisterDialogHandlers()
    {
        UnregisterDialogHandlers();

        if (DataContext is not FileManagerViewModel viewModel)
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
            viewModel.LocalFiles.PickFolder.RegisterHandler(async interaction =>
            {
                string? path = null;
                if (TopLevel.GetTopLevel(this)?.StorageProvider is { CanPickFolder: true } storage)
                {
                    var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    {
                        Title = interaction.Input,
                        AllowMultiple = false,
                    });
                    path = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
                }

                interaction.SetOutput(path);
            }),
        ];
    }

    private void UnregisterDialogHandlers()
    {
        _dialogHandlers?.Dispose();
        _dialogHandlers = null;
    }
}
