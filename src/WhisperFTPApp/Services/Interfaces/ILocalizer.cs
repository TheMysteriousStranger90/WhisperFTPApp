using System.Globalization;

namespace WhisperFTPApp.Services.Interfaces;

/// <summary>
/// The UI language: localized strings for view models, and the resources the views bind with DynamicResource.
/// </summary>
public interface ILocalizer
{
    CultureInfo CurrentCulture { get; }

    /// <summary>The string for <paramref name="key"/> in the current language (English when not translated).</summary>
    string GetString(string key);

    /// <summary>The string for <paramref name="key"/> with its {0}, {1}... placeholders filled in.</summary>
    string Format(string key, params object?[] args);

    /// <summary>Switches the language of the strings, the views and of number and date formatting.</summary>
    void SetLanguage(string cultureName);
}
