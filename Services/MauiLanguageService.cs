using System.Globalization;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.Services;

/// <summary>
/// MAUI implementation of <see cref="ILanguageService"/>. Persists the chosen
/// language in <c>Preferences</c> and applies it as the thread's UI culture so
/// any resource-based localization (e.g. .resx files) picks it up immediately.
/// </summary>
public sealed class MauiLanguageService : ILanguageService
{
    private const string Key = "app.language";

    public AppLanguage Current { get; private set; }

    public event Action? Changed;

    public MauiLanguageService()
    {
        var saved = Preferences.Default.Get(Key, AppLanguage.English.ToCultureCode());
        Current = AppLanguageExtensions.FromCultureCode(saved);
        Apply(Current);
        Translations.CurrentLanguage = Current;
    }

    public Task SetAsync(AppLanguage language)
    {
        Current = language;
        Preferences.Default.Set(Key, language.ToCultureCode());
        Apply(language);
        Translations.CurrentLanguage = language;
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    private static void Apply(AppLanguage language)
    {
        try
        {
            var culture = new CultureInfo(language.ToCultureCode());
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
        }
        catch { /* best-effort */ }
    }
}
