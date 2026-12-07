// SIMS.Web/Controllers/DashboardController.cs
// Role-branched Dashboard: Admin | Teacher | Student (zero direct DbContext usage).

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Application.Interfaces;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly IAccountService _accountService;
    private readonly IStudentService _studentService;
    private readonly IStudentQueryService _studentQueryService;
    private readonly ICourseService _courseService;
    private readonly IEnrollmentReader _enrollmentReader;
    private readonly ITeacherService _teacherService;
    private readonly IGradeService _gradeService;
    private readonly IAuditLogService _auditLogService;
    private readonly IRegistrationPeriodService _registrationPeriodService;
    private readonly IConfiguration _config;

    public DashboardController(
        IAccountService accountService,
        IStudentService studentService,
        IStudentQueryService studentQueryService,
        ICourseService courseService,
        IEnrollmentReader enrollmentReader,
        ITeacherService teacherService,
        IGradeService gradeService,
        IAuditLogService auditLogService,
        IRegistrationPeriodService registrationPeriodService,
        IConfiguration config)
    {
        _accountService = accountService;
        _studentService = studentService;
        _studentQueryService = studentQueryService;
        _courseService = courseService;
        _enrollmentReader = enrollmentReader;
        _teacherService = teacherService;
        _gradeService = gradeService;
        _auditLogService = auditLogService;
        _registrationPeriodService = registrationPeriodService;
        _config = config;
    }

    [HttpGet("/Dashboard")]
    public async Task<IActionResult> Index()
    {
        var userCtx = await _accountService.GetCurrentUserContextAsync(User);
        if (userCtx == null)
        {
            return RedirectToAction("Login", "Account");
        }

        if (User.IsInRole(SimsRoles.Admin))
        {
            return await BuildAdminDashboardAsync();
        }

        if (User.IsInRole(SimsRoles.Teacher))
        {
            return await BuildTeacherDashboardAsync(userCtx);
        }

        return await BuildStudentDashboardAsync(userCtx);
    }

    private async Task<IActionResult> BuildAdminDashboardAsync()
    {
        var studentsByDept = await _studentQueryService.GetCountByDepartmentAsync();
        var studentCount = studentsByDept.Values.Sum();

        var courses = new List<Course>();
        await foreach (var c in _courseService.GetAllCoursesStreamAsync())
            courses.Add(c);

        var enrollments = new List<Enrollment>();
        await foreach (var e in _enrollmentReader.GetAllStreamAsync())
            enrollments.Add(e);

        var vm = new DashboardViewModel
        {
            StudentCount = studentCount,
            CourseCount = courses.Count,
            TeacherCount = await _teacherService.CountAsync(),
            UserCount = await _accountService.CountUsersAsync(),
            EnrollmentCount = enrollments.Count,
            AuditLogCount = await _auditLogService.CountAsync(),
            DatabaseProvider = _config["Database:Provider"] ?? "Sqlite",
            Courses = courses,
            RecentAudits = await _auditLogService.GetRecentAsync(6),
            StudentsByDepartment = studentsByDept
        };

        return View("Admin", vm);
    }

    private async Task<IActionResult> BuildTeacherDashboardAsync(CurrentUserContext ctx)
    {
        var teacherId = ctx.LinkedTeacherId ?? string.Empty;
        var teacherRecord = string.IsNullOrWhiteSpace(teacherId)
            ? null
            : await _teacherService.GetByTeacherIdAsync(teacherId);

        var assignedCourses = string.IsNullOrWhiteSpace(teacherId)
            ? []
            : await _teacherService.GetCoursesByTeacherAsync(teacherId);

        var enrolledStudents = string.IsNullOrWhiteSpace(teacherId)
            ? []
            : await _teacherService.GetEnrolledStudentsForTeacherAsync(teacherId);

        var vm = new TeacherDashboardViewModel
        {
            TeacherId = teacherRecord?.TeacherId ?? teacherId,
            FullName = teacherRecord?.FullName ?? ctx.FullName,
            Email = teacherRecord?.Email ?? ctx.Email,
            DepartmentId = teacherRecord?.DepartmentId ?? "DEP-CS",
            AssignedCourses = assignedCourses,
            EnrolledStudents = enrolledStudents
        };

        return View("Teacher", vm);
    }

    private async Task<IActionResult> BuildStudentDashboardAsync(CurrentUserContext ctx)
    {
        Student? profile = null;
        var enrolledItems = new List<StudentEnrollmentDetailItem>();
        var grades = new List<GradeRecordDto>();

        var allCourses = new Dictionary<string, Course>(StringComparer.OrdinalIgnoreCase);
        await foreach (var c in _courseService.GetAllCoursesStreamAsync())
            allCourses[c.CourseCode] = c;

        if (!string.IsNullOrWhiteSpace(ctx.LinkedStudentId))
        {
            var res = await _studentService.GetStudentByIdAsync(ctx.LinkedStudentId);
            if (res.Success)
                profile = res.Data;

            await foreach (var e in _enrollmentReader.GetByStudentStreamAsync(ctx.LinkedStudentId))
            {
                allCourses.TryGetValue(e.CourseCode, out var course);
                enrolledItems.Add(new StudentEnrollmentDetailItem(
                    e.CourseCode,
                    course?.Title ?? e.CourseCode,
                    course?.Credits ?? 0,
                    course?.DepartmentId ?? "-",
                    e.EnrolledAt,
                    e.Status));
            }

            var transcript = await _gradeService.GetTranscriptAsync(ctx.LinkedStudentId);
            if (transcript != null)
            {
                grades = transcript.Grades;
            }
        }

        var regWindow = await _registrationPeriodService.GetStatusForStudentAsync(profile?.DepartmentId);

        var vm = new StudentDashboardViewModel
        {
            Profile = profile,
            AccountEmail = ctx.Email,
            AccountFullName = ctx.FullName,
            TotalCoursesAvailable = allCourses.Count,
            Enrollments = enrolledItems,
            Grades = grades,
            RegistrationWindow = regWindow
        };

        return View("Student", vm);
    }
}
