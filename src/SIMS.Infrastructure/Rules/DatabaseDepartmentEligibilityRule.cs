// SIMS.Infrastructure/Rules/DatabaseDepartmentEligibilityRule.cs
// GoF Strategy implementation reading active Departments from EF Core DB without modifying SIMS.Domain or SIMS.Application.

using Microsoft.EntityFrameworkCore;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Domain.ValueObjects;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Rules;

public class DatabaseDepartmentEligibilityRule : IEnrollmentEligibilityRule
{
    private readonly SimsDbContext _db;

    public DatabaseDepartmentEligibilityRule(SimsDbContext db)
    {
        _db = db;
    }

    public string RuleName => "Department Match Rule (DB-backed)";

    public RuleResult Evaluate(Student student, Course course)
    {
        var activeDepartments = _db.Departments
            .AsNoTracking()
            .Select(d => new { d.DepartmentId, d.Name })
            .ToList();

        var studentDept = activeDepartments.FirstOrDefault(
            d => string.Equals(d.DepartmentId, student.DepartmentId, StringComparison.OrdinalIgnoreCase));
        if (studentDept == null)
        {
            return RuleResult.Failed(
                $"Student department '{student.DepartmentId}' is not registered in the active Departments catalog.");
        }

        var courseDept = activeDepartments.FirstOrDefault(
            d => string.Equals(d.DepartmentId, course.DepartmentId, StringComparison.OrdinalIgnoreCase));
        if (courseDept == null)
        {
            return RuleResult.Failed(
                $"Course department '{course.DepartmentId}' is not registered in the active Departments catalog.");
        }

        if (!string.Equals(studentDept.DepartmentId, courseDept.DepartmentId, StringComparison.OrdinalIgnoreCase))
        {
            return RuleResult.Failed(
                $"Department mismatch: Student is in '{studentDept.DepartmentId} ({studentDept.Name})', " +
                $"but course '{course.CourseCode}' belongs to '{courseDept.DepartmentId} ({courseDept.Name})'.");
        }

        return RuleResult.Success();
    }
}
