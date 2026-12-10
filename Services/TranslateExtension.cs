using System.ComponentModel;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.Services;

/// <summary>
/// XAML markup extension that resolves a <see cref="Translations"/> key to the
/// current language's text, and keeps it live-updated when the user switches
/// language via <see cref="ILanguageService"/>.
///
/// Usage in XAML:
///   xmlns:loc="clr-namespace:JustAnotherHemaClub.Services"
///   Text="{loc:Translate Home_NextLesson}"
///
/// Internally this binds through <see cref="LocalizationResourceManager"/>,
/// a singleton INotifyPropertyChanged "indexer" object that raises a
/// PropertyChanged("Item[]") whenever the language changes, which re-evaluates
/// every bound indexer expression — the same pattern used by community MAUI
/// localization samples.
/// </summary>
[ContentProperty(nameof(Key))]
[AcceptEmptyServiceProvider]
public sealed class TranslateExtension : IMarkupExtension<BindingBase>
{
    public string Key { get; set; } = string.Empty;

    public BindingBase ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding
        {
            Mode = BindingMode.OneWay,
            Path = $"[{Key}]",
            Source = LocalizationResourceManager.Instance,
        };
        return binding;
    }

    object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) =>
        ProvideValue(serviceProvider);
}

/// <summary>
/// Singleton indexer wrapper around <see cref="Translations.T(string)"/> that
/// notifies bindings (via <c>Item[]</c>) whenever the active language changes.
/// Call <see cref="Init"/> once at startup (and whenever the language changes)
/// from the app's composition root.
/// </summary>
public sealed class LocalizationResourceManager : INotifyPropertyChanged
{
    public static LocalizationResourceManager Instance { get; } = new();

    private LocalizationResourceManager() { }

    public string this[string key] => Translations.T(key);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Wires this manager to the given language service so every
    /// language switch re-evaluates all "Translate" bindings in the UI.</summary>
    public void Init(ILanguageService languageService)
    {
        languageService.Changed += () =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }
}
