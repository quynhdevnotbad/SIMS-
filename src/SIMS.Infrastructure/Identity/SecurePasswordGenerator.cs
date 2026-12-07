// SIMS.Infrastructure/Identity/SecurePasswordGenerator.cs
// Generates cryptographically secure temporary passwords via RandomNumberGenerator (>= 12 chars, satisfies Identity policy).

using System.Security.Cryptography;

namespace SIMS.Infrastructure.Identity;

public static class SecurePasswordGenerator
{
    private const string Uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lowercase = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%&*";
    private const string AllAllowed = Uppercase + Lowercase + Digits + Symbols;

    public static string Generate(int length = 14)
    {
        var targetLength = Math.Max(length, 12);
        var chars = new char[targetLength];

        // Guarantee at least one character from each required class
        chars[0] = PickChar(Uppercase);
        chars[1] = PickChar(Lowercase);
        chars[2] = PickChar(Digits);
        chars[3] = PickChar(Symbols);

        for (int i = 4; i < targetLength; i++)
        {
            chars[i] = PickChar(AllAllowed);
        }

        // Fisher-Yates shuffle with cryptographic randomness
        for (int i = chars.Length - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

    private static char PickChar(string alphabet) =>
        alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
}
