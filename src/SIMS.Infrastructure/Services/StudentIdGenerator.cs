// SIMS.Infrastructure/Services/StudentIdGenerator.cs
// Unified Student ID generator (SV + 4-digit year + sequential number, e.g. SV2026001, SV2026006) shared across seed and provisioning.

namespace SIMS.Infrastructure.Services;

public static class StudentIdGenerator
{
    public const string Prefix = "SV";

    public static string FormatId(int year, int sequenceNumber) =>
        $"{Prefix}{year:D4}{sequenceNumber:D3}";

    public static string GenerateNext(IEnumerable<string> existingIds, int year)
    {
        var yearPrefix = $"{Prefix}{year:D4}";
        var existingSet = new HashSet<string>(existingIds, StringComparer.OrdinalIgnoreCase);

        var maxSeq = 0;
        foreach (var id in existingSet)
        {
            if (id.StartsWith(yearPrefix, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(id[yearPrefix.Length..], out var parsed) &&
                parsed > maxSeq)
            {
                maxSeq = parsed;
            }
        }

        var next = maxSeq + 1;
        string candidate;
        do
        {
            candidate = FormatId(year, next);
            next++;
        } while (existingSet.Contains(candidate));

        return candidate;
    }
}
