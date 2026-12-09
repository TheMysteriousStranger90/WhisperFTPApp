namespace WhisperFTPApp.Models.Navigations;

/// <summary>
/// One segment of the remote path bar. Plain data: clicking it runs the view model's single
/// <c>NavigateToPathCommand</c> with <see cref="Path"/> as the parameter.
/// </summary>
public sealed record BreadcrumbItem(string Path, string Display);
