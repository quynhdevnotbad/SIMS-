// SIMS.Web/Services/UiLocalizer.cs
// Cookie-backed bilingual UI localizer (en / vi) keeping numeric/date RequestLocalization stable at en-US.

namespace SIMS.Web.Services;

public class UiLocalizer : IUiLocalizer
{
    public const string CookieName = "SIMS.Lang";
    public const string DefaultLanguage = "en";
    public static readonly string[] SupportedLanguages = ["en", "vi"];

    private readonly IHttpContextAccessor _httpContextAccessor;

    public UiLocalizer(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public string CurrentLanguage
    {
        get
        {
            var raw = _httpContextAccessor.HttpContext?.Request.Cookies[CookieName];
            return Normalize(raw);
        }
    }

    public bool IsVietnamese => string.Equals(CurrentLanguage, "vi", StringComparison.OrdinalIgnoreCase);

    public string Pick(string en, string vi) => IsVietnamese ? vi : en;

    public string Format(string enFormat, string viFormat, params object[] args)
        => string.Format(IsVietnamese ? viFormat : enFormat, args);

    public static string Normalize(string? lang)
    {
        if (string.Equals(lang?.Trim(), "vi", StringComparison.OrdinalIgnoreCase))
            return "vi";
        return DefaultLanguage;
    }
}
