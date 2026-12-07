// SIMS.Domain/ValueObjects/RuleResult.cs
// Encapsulates outcome of Strategy business rule evaluations.

namespace SIMS.Domain.ValueObjects;

public sealed class RuleResult
{
    public bool IsEligible { get; }
    public string? Reason { get; }

    private RuleResult(bool isEligible, string? reason)
    {
        IsEligible = isEligible;
        Reason = reason;
    }

    public static RuleResult Success() => new(true, null);
    public static RuleResult Failed(string reason) => new(false, reason);

    public override string ToString() => IsEligible ? "Eligible" : $"Ineligible: {Reason}";
}
