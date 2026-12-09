using System.Collections;
using System.Globalization;
using System.Resources;
using Avalonia;
using Avalonia.Controls;
using WhisperFTPApp.Assets;
using WhisperFTPApp.Constants;
using WhisperFTPApp.Logger;
using WhisperFTPApp.Services.Interfaces;

namespace WhisperFTPApp.Services;

/// <summary>Strings from <c>Assets/Resources*.resx</c>; registered once in DI as <see cref="ILocalizer"/>.</summary>
internal sealed class LocalizationService : ILocalizer
{
    private readonly ResourceManager _resourceManager = Resources.ResourceManager;

    // The dictionary this service put into Application.Resources; replaced, never anything else, on a switch.
    private ResourceDictionary? _appliedResources;

    public LocalizationService()
        : this(new CultureInfo(AppConstants.DefaultLanguage))
    {
    }

    /// <summary>Starts in <paramref name="culture"/> without touching the process cultures or the views (tests).</summary>
    internal LocalizationService(CultureInfo culture) => CurrentCulture = culture;

    public CultureInfo CurrentCulture { get; private set; }

    // ResourceManager already falls back to the neutral (English) text for keys the language lacks.
    public string GetString(string key) => _resourceManager.GetString(key, CurrentCulture) ?? key;

    public string Format(string key, params object?[] args) =>
        string.Format(CurrentCulture, GetString(key), args);

    public void SetLanguage(string cultureName)
    {
        CultureInfo culture;
        try
        {
            culture = new CultureInfo(cultureName);
        }
        catch (CultureNotFoundException ex)
        {
            StaticFileLogger.LogWarning($"Unknown language '{cultureName}': {ex.Message}");
            return;
        }

        CurrentCulture = culture;

        // The default cultures, not only this thread's: a culture set inside an async method (startup) is undone
        // when that method returns, and dates in the lists then fell back to the Windows format.
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;

        ApplyToViews(culture);
    }

    private void ApplyToViews(CultureInfo culture)
    {
        if (Application.Current?.Resources is not { } resources)
        {
            return;
        }

        var dictionary = new ResourceDictionary();

        // English first, then the translation on top: a key missing from the translation keeps its English text
        // instead of leaving an empty label.
        AddResourceSet(dictionary, CultureInfo.InvariantCulture);
        if (!culture.Equals(CultureInfo.InvariantCulture))
        {
            AddResourceSet(dictionary, culture);
        }

        if (_appliedResources is not null)
        {
            resources.MergedDictionaries.Remove(_appliedResources);
        }

        resources.MergedDictionaries.Add(dictionary);
        _appliedResources = dictionary;
    }

    private void AddResourceSet(ResourceDictionary dictionary, CultureInfo culture)
    {
        // tryParents: false, so each set holds only its own language's entries.
        var set = _resourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        if (set is null)
        {
            return;
        }

        foreach (DictionaryEntry entry in set)
        {
            if (entry is { Key: string key, Value: string value })
            {
                dictionary[key] = value;
            }
        }
    }
}
