// SIMS.Infrastructure/Identity/UserDisplayHelper.cs
// Shared helpers for user display names, avatar initials, and role-placeholder guards.

using System.Globalization;

namespace SIMS.Infrastructure.Identity;

public static class SimsClaimTypes
{
    public const string FullName = "full_name";
    public const string MustChangePassword = "must_change_password";
    public const string AuthMethod = "sims_auth_method";
}

public static class UserDisplayHelper
{
    private static readonly HashSet<string> RolePlaceholders = new(StringComparer.OrdinalIgnoreCase)
    {
        SimsRoles.Admin,
        SimsRoles.Teacher,
        SimsRoles.Student,
        "Administrator",
        "Quản trị",
        "Giảng viên",
        "Sinh viên"
    };

    /// <summary>
    /// Returns true if the supplied value is empty or matches a role label instead of a person's name.
    /// </summary>
    public static bool IsRolePlaceholder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        return RolePlaceholders.Contains(value.Trim());
    }

    /// <summary>
    /// Resolves a safe display name. Never returns a role name as a fallback; when full name is missing,
    /// derives a capitalized label from the email prefix before '@'.
    /// </summary>
    public static string ResolveDisplayName(string? fullName, string? email)
    {
        if (!IsRolePlaceholder(fullName))
        {
            return fullName!.Trim();
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            var trimmed = email.Trim();
            var atIndex = trimmed.IndexOf('@');
            var localPart = atIndex > 0 ? trimmed[..atIndex] : trimmed;
            localPart = localPart.Trim();

            if (!string.IsNullOrEmpty(localPart))
            {
                return CapitalizeFirst(localPart);
            }
        }

        return "User";
    }

    /// <summary>
    /// Extracts 2-letter avatar initials from a full name: first letter of the first word and
    /// first letter of the last word (e.g. "Nguyen Minh Anh" -> "NA"). Single-word names use up to 2 letters.
    /// </summary>
    public static string GetInitials(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return "U";

        var words = displayName
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ExtractAlphanumeric)
            .Where(w => w.Length > 0)
            .ToList();

        if (words.Count == 0)
            return "U";

        if (words.Count == 1)
        {
            var single = words[0];
            return single.Length >= 2
                ? single[..2].ToUpper(CultureInfo.InvariantCulture)
                : single.ToUpper(CultureInfo.InvariantCulture);
        }

        var first = char.ToUpper(words[0][0], CultureInfo.InvariantCulture);
        var last = char.ToUpper(words[^1][0], CultureInfo.InvariantCulture);
        return $"{first}{last}";
    }

    private static string CapitalizeFirst(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;

        return char.ToUpper(input[0], CultureInfo.InvariantCulture) + input[1..];
    }

    private static string ExtractAlphanumeric(string token)
    {
        Span<char> buffer = stackalloc char[token.Length];
        var len = 0;
        foreach (var ch in token)
        {
            if (char.IsLetterOrDigit(ch))
            {
                buffer[len++] = ch;
            }
        }
        return new string(buffer[..len]);
    }
}
