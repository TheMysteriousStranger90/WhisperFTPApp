using System.Globalization;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Tests;

/// <summary>
/// Records language switches instead of changing the process culture, which would leak into tests running
/// in parallel. Strings come back as their keys.
/// </summary>
internal sealed class FakeLocalizer : ILocalizer
{
    public List<string> LanguagesSet { get; } = [];

    public CultureInfo CurrentCulture { get; private set; } = new("en");

    public string GetString(string key) => key;

    public string Format(string key, params object?[] args) =>
        $"{key}({string.Join(", ", args)})";

    public void SetLanguage(string cultureName)
    {
        LanguagesSet.Add(cultureName);
        CurrentCulture = new CultureInfo(cultureName);
    }
}
