namespace JustAnotherHemaClub.Services;

/// <summary>
/// The app's supported UI languages. Keep this list in sync with the resource
/// files under Resources/Strings (MAUI) and the Web app's translation
/// dictionary.
/// </summary>
public enum AppLanguage
{
    English,
    Hungarian,
}

/// <summary>
/// Platform-agnostic seam for reading/persisting the user's selected UI
/// language, mirroring the <see cref="ICredentialStore"/> pattern: a MAUI
/// implementation backed by <c>Preferences</c>, and a Web implementation
/// backed by a cookie (so the choice survives across requests/circuits
/// without requiring a signed-in account).
/// </summary>
public interface ILanguageService
{
    /// <summary>The currently active language.</summary>
    AppLanguage Current { get; }

    /// <summary>Raised after <see cref="SetAsync"/> changes the active language.</summary>
    event Action? Changed;

    /// <summary>Persists and applies the given language.</summary>
    Task SetAsync(AppLanguage language);
}

public static class AppLanguageExtensions
{
    public static string ToCultureCode(this AppLanguage language) => language switch
    {
        AppLanguage.Hungarian => "hu",
        _ => "en",
    };

    public static string DisplayName(this AppLanguage language) => language switch
    {
        AppLanguage.Hungarian => "Magyar",
        _ => "English",
    };

    public static AppLanguage FromCultureCode(string? code) =>
        string.Equals(code, "hu", StringComparison.OrdinalIgnoreCase)
            ? AppLanguage.Hungarian
            : AppLanguage.English;
}
