using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using WhisperFTPApp.ViewModels;
using WhisperFTPApp.Views;

namespace WhisperFTPApp;

/// <summary>
/// Turns a page view model into its view. Only the pages listed here match, so other view models and models
/// (a <c>FileSystemItem</c> in a <c>ContentControl</c>, say) keep their own templates instead of
/// becoming "Not Found" text.
/// </summary>
internal sealed class ViewLocator : IDataTemplate
{
    internal static readonly FrozenDictionary<Type, Func<Control>> Pages = new Dictionary<Type, Func<Control>>
    {
        [typeof(FileManagerViewModel)] = () => new MainView(),
        [typeof(ScanWindowViewModel)] = () => new ScanView(),
        [typeof(SettingsWindowViewModel)] = () => new SettingsView(),
    }.ToFrozenDictionary();

    // One view per page view model, kept while the view model lives: switching pages keeps scroll positions,
    // column widths and selections, as the views did when the window view model held them.
    private readonly ConditionalWeakTable<object, Control> _views = [];

    public Control? Build(object? param) =>
        param is not null && Pages.TryGetValue(param.GetType(), out var create)
            ? _views.GetValue(param, _ => create())
            : null;

    public bool Match(object? data) => data is not null && Pages.ContainsKey(data.GetType());
}
