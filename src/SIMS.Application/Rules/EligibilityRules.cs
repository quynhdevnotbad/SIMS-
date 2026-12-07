// SIMS.Application/Rules/EligibilityRules.cs
// GoF Behavioural Pattern: Strategy.
// Encapsulates enrollment eligibility rules behind IEnrollmentEligibilityRule (OCP).

using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Domain.ValueObjects;

namespace SIMS.Application.Rules;

public class DepartmentEligibilityRule : IEnrollmentEligibilityRule
{
    public string RuleName => "Department / Program Alignment Rule";

    public RuleResult Evaluate(Student student, Course course)
    {
        ArgumentNullException.ThrowIfNull(student);
        ArgumentNullException.ThrowIfNull(course);

        if (!student.DepartmentId.Equals(course.DepartmentId, StringComparison.OrdinalIgnoreCase))
        {
            return RuleResult.Failed(
                $"Student department '{student.DepartmentId}' does not match course department '{course.DepartmentId}'.");
        }

        return RuleResult.Success();
    }
}

public class CourseCapacityRule : IEnrollmentEligibilityRule
{
    public string RuleName => "Course Capacity Availability Rule";

    public RuleResult Evaluate(Student student, Course course)
    {
        ArgumentNullException.ThrowIfNull(course);

        if (!course.HasCapacity)
        {
            return RuleResult.Failed(
                $"Course '{course.CourseCode}' is at full capacity ({course.CurrentEnrollment}/{course.MaxCapacity}).");
        }

        return RuleResult.Success();
    }
}

public class GpaEligibilityRule : IEnrollmentEligibilityRule
{
    private readonly double _minimumGpa;

    public string RuleName => $"Minimum GPA Requirement Rule (>= {_minimumGpa:F1})";

    public GpaEligibilityRule(double minimumGpa = 2.0)
    {
        _minimumGpa = minimumGpa;
    }

    public RuleResult Evaluate(Student student, Course course)
    {
        ArgumentNullException.ThrowIfNull(student);

        if (student.Gpa < _minimumGpa)
        {
            return RuleResult.Failed(
                $"Student GPA ({student.Gpa:F2}) is below required minimum threshold ({_minimumGpa:F2}).");
        }

        return RuleResult.Success();
    }
}
