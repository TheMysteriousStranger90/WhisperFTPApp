using Avalonia.Controls;
using Avalonia.Interactivity;
using WhisperFTPApp.Models;

namespace WhisperFTPApp.Views;

/// <summary>A yes/no dialog for a <see cref="ConfirmationRequest"/>; closes with <see langword="true"/> only on confirm.</summary>
internal sealed partial class ConfirmationDialog : Window
{
    public ConfirmationDialog()
    {
        InitializeComponent();
    }

    public ConfirmationDialog(ConfirmationRequest request) : this()
    {
        DataContext = request;
    }

    private void OnConfirmClick(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
