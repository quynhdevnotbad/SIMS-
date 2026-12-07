// SIMS.Web/Services/IUiLocalizer.cs
namespace SIMS.Web.Services;

public interface IUiLocalizer
{
    /// <summary>
    /// Active UI language code: "en" (default) or "vi".
    /// </summary>
    string CurrentLanguage { get; }

    bool IsVietnamese { get; }

    /// <summary>
    /// Returns the Vietnamese string when Vietnamese is active, otherwise the English string.
    /// </summary>
    string Pick(string en, string vi);

    /// <summary>
    /// Formats a localized template string using invariant-safe arguments.
    /// </summary>
    string Format(string enFormat, string viFormat, params object[] args);
}
