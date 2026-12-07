// SIMS.Domain/Abstractions/IEnrollmentEligibilityRule.cs
// Strategy pattern interface for modular and extensible enrollment eligibility verification (OCP).

using SIMS.Domain.Entities;
using SIMS.Domain.ValueObjects;

namespace SIMS.Domain.Abstractions;

public interface IEnrollmentEligibilityRule
{
    string RuleName { get; }
    RuleResult Evaluate(Student student, Course course);
}
