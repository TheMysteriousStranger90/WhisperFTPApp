using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using WhisperFTPApp.Assets;

namespace WhisperFTPApp.Tests.Assets;

/// <summary>Resources.resx (English) and Resources.ru-RU.resx must stay in step.</summary>
public sealed partial class ResourcesTests
{
    private static readonly Dictionary<string, string> English = Read(CultureInfo.InvariantCulture);
    private static readonly Dictionary<string, string> Russian = Read(new CultureInfo("ru-RU"));

    [Fact]
    public void EveryEnglishString_HasARussianTranslation()
    {
        // Act
        var missing = English.Keys.Except(Russian.Keys).Order(StringComparer.Ordinal).ToList();

        // Assert: a missing key silently shows the English text in the Russian UI
        Assert.Empty(missing);
    }

    [Fact]
    public void Translations_UseTheSamePlaceholdersAsTheEnglishText()
    {
        // Act: string.Format throws on a {2} the caller does not pass, and silently drops a forgotten one
        var mismatched = English
            .Where(pair => Russian.TryGetValue(pair.Key, out var russian)
                           && !Placeholders(pair.Value).SetEquals(Placeholders(russian)))
            .Select(pair => pair.Key)
            .ToList();

        // Assert
        Assert.Empty(mismatched);
    }

    private static Dictionary<string, string> Read(CultureInfo culture)
    {
        var set = Resources.ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
                  ?? throw new InvalidOperationException($"No resources for {culture.Name}");
        return set.Cast<DictionaryEntry>()
            .Where(entry => entry.Value is string)
            .ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!, StringComparer.Ordinal);
    }

    private static HashSet<string> Placeholders(string text) =>
        [.. PlaceholderPattern().Matches(text).Select(match => match.Value)];

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderPattern();
}
