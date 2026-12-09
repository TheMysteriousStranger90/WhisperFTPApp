namespace WhisperFTPApp.Models.Transfer;

/// <summary>An item that could not be transferred, with the reason.</summary>
internal sealed record TransferFailure(string DisplayName, string Reason);
