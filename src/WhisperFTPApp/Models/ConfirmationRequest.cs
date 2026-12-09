namespace WhisperFTPApp.Models;

/// <summary>A yes/no question a view model asks the user; the view decides how to show it.</summary>
public sealed record ConfirmationRequest(string Title, string Message, string ConfirmText, string CancelText);
