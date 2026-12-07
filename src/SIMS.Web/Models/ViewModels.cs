// SIMS.Web/Models/ViewModels.cs
using System.ComponentModel.DataAnnotations;
using SIMS.Application.DTOs;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Infrastructure.Services;
using SIMS.Web.Services;

namespace SIMS.Web.Models;

public class DashboardViewModel
{
    public int StudentCount { get; set; }
    public int CourseCount { get; set; }
    public int TeacherCount { get; set; }
    public int UserCount { get; set; }
    public int EnrollmentCount { get; set; }
    public int AuditLogCount { get; set; }
    public string DatabaseProvider { get; set; } = "Sqlite";
    public List<Student> RecentStudents { get; set; } = new();
    public List<Course> Courses { get; set; } = new();
    public List<AuditLogRecord> RecentAudits { get; set; } = new();
    public Dictionary<string, int> StudentsByDepartment { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class TeacherDashboardViewModel
{
    public string TeacherId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DepartmentId { get; set; } = string.Empty;
    public List<CourseRecord> AssignedCourses { get; set; } = new();
    public List<TeacherCourseEnrollmentDto> EnrolledStudents { get; set; } = new();
}

public record StudentEnrollmentDetailItem(
    string CourseCode,
    string CourseTitle,
    int Credits,
    string DepartmentId,
    DateTime EnrolledAt,
    string Status);

public class StudentDashboardViewModel
{
    public Student? Profile { get; set; }
    public string AccountEmail { get; set; } = string.Empty;
    public string AccountFullName { get; set; } = string.Empty;
    public int TotalCoursesAvailable { get; set; }
    public List<StudentEnrollmentDetailItem> Enrollments { get; set; } = new();
    public List<GradeRecordDto> Grades { get; set; } = new();
    public StudentRegistrationWindowStatus? RegistrationWindow { get; set; }
}

public class StudentListViewModel
{
    public string? Search { get; set; }
    public string? Department { get; set; }
    public string SortBy { get; set; } = "studentId";
    public string SortDir { get; set; } = "asc";
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalCount { get; set; }
    public int TotalPages { get; set; } = 1;
    public int StartItem { get; set; }
    public int EndItem { get; set; }
    public bool IsAdmin { get; set; }
    public bool IsTeacher { get; set; }
    public List<Student> Students { get; set; } = new();
    public Dictionary<string, StudentReferenceCounts> StudentReferences { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<TeacherCourseEnrollmentDto> TeacherRows { get; set; } = new();
    public List<string> Departments { get; set; } = new();
}

public class AuditLogListViewModel
{
    public string? EventType { get; set; }
    public List<string> AvailableEventTypes { get; set; } = new();
    public PagedResult<AuditLogRecord> Paged { get; set; } = new([], 0, 1, 20);
}

public class StudentDetailsViewModel
{
    public Student Student { get; set; } = null!;
    public bool CanEditProfile { get; set; }
    public bool CanEditGpa { get; set; }
    public List<StudentEnrollmentDetailItem> Enrollments { get; set; } = new();
}

public class StudentFormViewModel
{
    [StringLength(32)]
    [Display(Name = "Student ID")]
    public string StudentId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(150)]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Valid email is required.")]
    [EmailAddress(ErrorMessage = "Invalid email address format.")]
    public string Email { get; set; } = string.Empty;

    [Range(0.0, 4.0, ErrorMessage = "GPA must be between 0.0 and 4.0.")]
    public double Gpa { get; set; } = 3.0;

    [Required(ErrorMessage = "Department is required.")]
    [Display(Name = "Department")]
    public string DepartmentId { get; set; } = "DEP-CS";

    public string PasswordMode { get; set; } = "Auto";

    [DataType(DataType.Password)]
    [StringLength(100)]
    public string? ManualPassword { get; set; }

    public string EmailDeliveryMode { get; set; } = "TempPassword";

    public bool IsSelfServiceStudent { get; set; }
}

public class CourseListViewModel
{
    public List<Course> Courses { get; set; } = new();
    public Dictionary<string, TeacherRecord> CourseTeachers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> EnrolledCourseCodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsAdmin { get; set; }
    public bool IsTeacher { get; set; }
    public bool IsStudent { get; set; }
    public bool IsRegistrationOpen { get; set; }
}

public class CourseRosterViewModel
{
    public Course Course { get; set; } = null!;
    public string TeacherLabel { get; set; } = "Unassigned";
    public List<TeacherCourseEnrollmentDto> Students { get; set; } = new();
    public Dictionary<string, GradeRecordDto> LatestGradesByStudent { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string DefaultSemester { get; set; } = "2026-S1";
}

public class AdminGradesViewModel
{
    public string? Semester { get; set; }
    public string? CourseCode { get; set; }
    public List<string> AvailableSemesters { get; set; } = new();
    public List<Course> AvailableCourses { get; set; } = new();
    public List<GradeRecordDto> Grades { get; set; } = new();
}

public class RecordGradeInputModel
{
    [Required]
    public string StudentId { get; set; } = string.Empty;

    [Required]
    public string CourseCode { get; set; } = string.Empty;

    [Required]
    [StringLength(32)]
    public string Semester { get; set; } = "2026-S1";

    [Range(0.0, 100.0, ErrorMessage = "Numeric score must be between 0 and 100.")]
    public double NumericScore { get; set; }

    [StringLength(500)]
    public string? Remarks { get; set; }
}

public class CourseFormViewModel
{
    [Required(ErrorMessage = "Course code is required.")]
    [StringLength(32)]
    [Display(Name = "Course Code")]
    public string CourseCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Course title is required.")]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [Range(1, 12, ErrorMessage = "Credits must be between 1 and 12.")]
    public int Credits { get; set; } = 4;

    [Required(ErrorMessage = "Department is required.")]
    [Display(Name = "Department ID")]
    public string DepartmentId { get; set; } = "DEP-CS";

    [Range(1, 500, ErrorMessage = "Max capacity must be between 1 and 500.")]
    [Display(Name = "Max Capacity")]
    public int MaxCapacity { get; set; } = 30;

    [Display(Name = "Assigned teacher")]
    public string? TeacherId { get; set; }

    public List<TeacherRecord> AvailableTeachers { get; set; } = new();
}

public class DepartmentFormViewModel
{
    [Required(ErrorMessage = "Department ID is required.")]
    [StringLength(32)]
    [Display(Name = "Department ID")]
    public string DepartmentId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Department name is required.")]
    [StringLength(150)]
    [Display(Name = "Department name")]
    public string Name { get; set; } = string.Empty;

    [StringLength(400)]
    public string? Description { get; set; }
}

public class TeacherFormViewModel
{
    [StringLength(32)]
    [Display(Name = "Teacher ID")]
    public string? TeacherId { get; set; }

    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(150)]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Valid email is required.")]
    [EmailAddress(ErrorMessage = "Invalid email address format.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Department is required.")]
    [Display(Name = "Department")]
    public string DepartmentId { get; set; } = "DEP-CS";

    public string PasswordMode { get; set; } = "Auto";

    [DataType(DataType.Password)]
    [StringLength(100)]
    public string? ManualPassword { get; set; }

    public string EmailDeliveryMode { get; set; } = "TempPassword";
}

public class UserManagementViewModel
{
    public string CurrentAdminUserId { get; set; } = string.Empty;
    public List<UserAccountSummaryDto> Users { get; set; } = new();
}

public class StrategyRuleCheckViewModel
{
    public string RuleName { get; set; } = string.Empty;
    public bool IsEligible { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class EnrollmentPageViewModel
{
    public bool IsStudentMode { get; set; }
    public string? LockedStudentId { get; set; }
    public string? LockedStudentLabel { get; set; }
    public string SelectedStudentId { get; set; } = string.Empty;
    public string SelectedCourseCode { get; set; } = string.Empty;
    public List<Student> Students { get; set; } = new();
    public List<Course> Courses { get; set; } = new();
    public Dictionary<string, string> CourseTitles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Enrollment> Enrollments { get; set; } = new();
    public List<StrategyRuleCheckViewModel> RuleEvaluations { get; set; } = new();
    public string? ResultMessage { get; set; }
    public bool? ResultSuccess { get; set; }
    public StudentRegistrationWindowStatus? RegistrationWindow { get; set; }
    public bool AllowOverride { get; set; }
    public string? OverrideReason { get; set; }
}

public class RegistrationPeriodIndexViewModel
{
    public DateOnly TodayVietnam { get; set; }
    public List<RegistrationPeriodDto> Periods { get; set; } = new();
    public Dictionary<string, string> DepartmentNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class RegistrationPeriodFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Period name is required.")]
    [StringLength(160)]
    [Display(Name = "Period Name")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Start date is required.")]
    [DataType(DataType.Date)]
    [Display(Name = "Start Date")]
    public DateOnly StartDate { get; set; }

    [Required(ErrorMessage = "End date is required.")]
    [DataType(DataType.Date)]
    [Display(Name = "End Date")]
    public DateOnly EndDate { get; set; }

    [Display(Name = "Enabled")]
    public bool IsEnabled { get; set; } = true;

    [Display(Name = "Department scope")]
    public string? DepartmentId { get; set; }

    public List<(string DepartmentId, string Name)> Departments { get; set; } = new();
}

public class ImportPageViewModel
{
    public CsvImportSummaryDto? Summary { get; set; }
    public string? ErrorMessage { get; set; }
    public int CurrentStudentCount { get; set; }
    public double ElapsedMs { get; set; }
    public double RowsPerSecond { get; set; }
    public double PeakMemoryDeltaMb { get; set; }
    public string? ProcessedFileName { get; set; }
}

public class BenchmarkResultViewModel
{
    public string TargetStudentId { get; set; } = "SV2026001";
    public string? StudentName { get; set; }
    public int Iterations { get; set; } = 200;
    public double ColdDbReadMs { get; set; }
    public double WarmCacheReadMs { get; set; }
    public double AvgDbReadMs { get; set; }
    public double AvgCacheReadMs { get; set; }
    public double SpeedupFactor { get; set; }
    public bool HasRun { get; set; }
    public string? ErrorMessage { get; set; }
    public List<Student> AvailableStudents { get; set; } = new();
}
