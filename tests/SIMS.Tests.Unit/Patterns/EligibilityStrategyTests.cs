// SIMS.Tests.Unit/Patterns/EligibilityStrategyTests.cs
using FluentAssertions;
using SIMS.Application.Rules;
using SIMS.Domain.Entities;
using Xunit;

namespace SIMS.Tests.Unit.Patterns;

public class EligibilityStrategyTests
{
    [Fact]
    public void DepartmentRule_MatchingDepartment_ReturnsEligible()
    {
        var rule = new DepartmentEligibilityRule();
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.8, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 30);

        var result = rule.Evaluate(student, course);

        result.IsEligible.Should().BeTrue();
        result.Reason.Should().BeNull();
    }

    [Fact]
    public void DepartmentRule_MismatchedDepartment_ReturnsIneligible()
    {
        var rule = new DepartmentEligibilityRule();
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.8, "DEP_BUSINESS", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 30);

        var result = rule.Evaluate(student, course);

        result.IsEligible.Should().BeFalse();
        result.Reason.Should().Contain("does not match");
    }

    [Fact]
    public void GpaRule_SufficientGpa_ReturnsEligible()
    {
        var rule = new GpaEligibilityRule(2.0);
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.5, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 30);

        var result = rule.Evaluate(student, course);

        result.IsEligible.Should().BeTrue();
    }

    [Fact]
    public void GpaRule_InsufficientGpa_ReturnsIneligible()
    {
        var rule = new GpaEligibilityRule(2.0);
        var student = new Student("SV2026005", "Sinh Viên", "sv@btec.edu.vn", 1.5, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 30);

        var result = rule.Evaluate(student, course);

        result.IsEligible.Should().BeFalse();
        result.Reason.Should().Contain("below required minimum");
    }

    [Fact]
    public void CapacityRule_AvailableCapacity_ReturnsEligible()
    {
        var rule = new CourseCapacityRule();
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.5, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 10);

        var result = rule.Evaluate(student, course);

        result.IsEligible.Should().BeTrue();
    }

    [Fact]
    public void CapacityRule_CourseFull_ReturnsIneligible()
    {
        var rule = new CourseCapacityRule();
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.5, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 1);
        course.IncrementEnrollment(); // now at 1/1 full

        var result = rule.Evaluate(student, course);

        result.IsEligible.Should().BeFalse();
        result.Reason.Should().Contain("full capacity");
    }
}
