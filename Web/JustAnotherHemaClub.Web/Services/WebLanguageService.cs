using System.Globalization;
using JustAnotherHemaClub.Services;
using Microsoft.AspNetCore.Localization;

namespace JustAnotherHemaClub.Web.Services;

/// <summary>
/// Web implementation of <see cref="ILanguageService"/>. The chosen language is
/// persisted in a long-lived cookie (via <see cref="CookieRequestCultureProvider"/>'s
/// format) so it survives across requests/circuits without requiring a signed-in
/// account, mirroring how <see cref="WebCredentialStore"/> keeps MAUI's
/// ICredentialStore seam working on the web.
/// </summary>
public sealed class WebLanguageService : ILanguageService
{
    private static readonly string CookieName = CookieRequestCultureProvider.DefaultCookieName;

    private readonly IHttpContextAccessor _httpContextAccessor;

    public AppLanguage Current { get; private set; }

    public event Action? Changed;

    public WebLanguageService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;

        var cookie = _httpContextAccessor.HttpContext?.Request.Cookies[CookieName];
        var code = ParseCookie(cookie) ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        Current = AppLanguageExtensions.FromCultureCode(code);
        // Keep the static Translations.CurrentLanguage in sync so code that
        // calls Translations.T(key) without an explicit language (e.g. the
        // shared DuesCalculator used by both MAUI and this Blazor Server app)
        // resolves to the right language instead of silently falling back to
        // English. Mirrors what MauiLanguageService does for the MAUI app.
        Translations.CurrentLanguage = Current;
    }

    public Task SetAsync(AppLanguage language)
    {
        Current = language;
        Translations.CurrentLanguage = language;

        var http = _httpContextAccessor.HttpContext;
        if (http is not null)
        {
            var culture = language.ToCultureCode();
            http.Response.Cookies.Append(
                CookieName,
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
                new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(1),
                    IsEssential = true,
                    SameSite = SameSiteMode.Lax,
                });
        }

        Changed?.Invoke();
        return Task.CompletedTask;
    }

    private static string? ParseCookie(string? cookieValue)
    {
        if (string.IsNullOrWhiteSpace(cookieValue)) return null;
        var parsed = CookieRequestCultureProvider.ParseCookieValue(cookieValue);
        return parsed?.Cultures.Count > 0 ? parsed.Cultures[0].Value : null;
    }
}
