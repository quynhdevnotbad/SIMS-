// SIMS.Web/Controllers/EnrollmentsController.cs
// Role-aware Enrollment controller: Strategy 3-rule breakdown + Student self-enrollment/drop with server-side ownership lock.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Application.Interfaces;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers;

[Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Student}")]
public class EnrollmentsController : Controller
{
    private readonly IEnrollmentService _enrollmentService;
    private readonly IEnrollmentDropService _enrollmentDropService;
    private readonly IStudentService _studentService;
    private readonly ICourseService _courseService;
    private readonly IEnrollmentReader _enrollmentReader;
    private readonly IEnumerable<IEnrollmentEligibilityRule> _rules;
    private readonly IAccountService _accountService;
    private readonly IEmailOutboxService _emailOutbox;
    private readonly IRegistrationPeriodService _registrationPeriodService;
    private readonly IAdminEnrollmentOverrideService _adminOverrideService;

    public EnrollmentsController(
        IEnrollmentService enrollmentService,
        IEnrollmentDropService enrollmentDropService,
        IStudentService studentService,
        ICourseService courseService,
        IEnrollmentReader enrollmentReader,
        IEnumerable<IEnrollmentEligibilityRule> rules,
        IAccountService accountService,
        IEmailOutboxService emailOutbox,
        IRegistrationPeriodService registrationPeriodService,
        IAdminEnrollmentOverrideService adminOverrideService)
    {
        _enrollmentService = enrollmentService;
        _enrollmentDropService = enrollmentDropService;
        _studentService = studentService;
        _courseService = courseService;
        _enrollmentReader = enrollmentReader;
        _rules = rules;
        _accountService = accountService;
        _emailOutbox = emailOutbox;
        _registrationPeriodService = registrationPeriodService;
        _adminOverrideService = adminOverrideService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? studentId, string? courseCode)
    {
        var vm = await BuildPageViewModelAsync(studentId, courseCode);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Enroll(
        string? selectedStudentId,
        string? selectedCourseCode,
        bool allowOverride = false,
        string? overrideReason = null)
    {
        var isAdmin = User.IsInRole(SimsRoles.Admin);
        string targetStudentId;

        if (isAdmin)
        {
            targetStudentId = selectedStudentId?.Trim() ?? string.Empty;
        }
        else
        {
            // Never trust StudentId from the submitted form for Student role
            var ctx = await _accountService.GetCurrentUserContextAsync(User);
            if (string.IsNullOrWhiteSpace(ctx?.LinkedStudentId))
                return Forbid();
            targetStudentId = ctx.LinkedStudentId;
        }

        var targetCourseCode = selectedCourseCode?.Trim() ?? string.Empty;
        var vm = await BuildPageViewModelAsync(targetStudentId, targetCourseCode);

        // Enforce active registration window for Students (server-side)
        if (!isAdmin)
        {
            if (vm.RegistrationWindow == null || !vm.RegistrationWindow.IsOpen)
            {
                vm.ResultSuccess = false;
                vm.ResultMessage = "Hiện chưa trong đợt đăng ký khóa học.";
                return View("Index", vm);
            }
        }

        if (string.IsNullOrWhiteSpace(targetStudentId) || string.IsNullOrWhiteSpace(targetCourseCode))
        {
            vm.ResultSuccess = false;
            vm.ResultMessage = "Vui lòng chọn cả sinh viên và khóa học.";
            return View("Index", vm);
        }

        // Evaluate eligibility conditions individually for transparent display
        var studentRes = await _studentService.GetStudentByIdAsync(targetStudentId);
        var courseRes = await _courseService.GetCourseByCodeAsync(targetCourseCode);
        if (studentRes.Success && studentRes.Data != null && courseRes.Success && courseRes.Data != null)
        {
            vm.RuleEvaluations = _rules.Select(rule =>
            {
                var eval = rule.Evaluate(studentRes.Data, courseRes.Data);
                return new StrategyRuleCheckViewModel
                {
                    RuleName = MapFriendlyRuleName(rule.RuleName),
                    IsEligible = eval.IsEligible,
                    Reason = MapFriendlyRuleReason(rule.RuleName, eval.IsEligible, eval.Reason, studentRes.Data, courseRes.Data)
                };
            }).ToList();
        }

        if (isAdmin && allowOverride)
        {
            if (string.IsNullOrWhiteSpace(overrideReason))
            {
                vm.AllowOverride = true;
                vm.OverrideReason = overrideReason;
                vm.ResultSuccess = false;
                vm.ResultMessage = "Vui lòng nhập lý do ghi đè điều kiện đăng ký (bắt buộc lưu vào Nhật ký hoạt động).";
                return View("Index", vm);
            }

            var adminEmail = User.Identity?.Name ?? "admin";
            var overrideRes = await _adminOverrideService.EnrollWithOverrideAsync(
                targetStudentId,
                targetCourseCode,
                overrideReason,
                adminEmail);

            vm = await BuildPageViewModelAsync(targetStudentId, targetCourseCode, vm.RuleEvaluations);
            vm.ResultSuccess = overrideRes.Success;
            vm.ResultMessage = overrideRes.Message;
            if (!overrideRes.Success)
            {
                vm.AllowOverride = true;
                vm.OverrideReason = overrideReason;
            }
            return View("Index", vm);
        }

        var result = await _enrollmentService.EnrollStudentInCourseAsync(targetStudentId, targetCourseCode);

        vm = await BuildPageViewModelAsync(targetStudentId, targetCourseCode, vm.RuleEvaluations);
        vm.ResultSuccess = result.Success;
        vm.ResultMessage = result.Success
            ? $"Đã đăng ký khóa học {targetCourseCode} cho sinh viên {targetStudentId}. Email xác nhận đã được đưa vào hàng đợi gửi tới hộp thư của sinh viên."
            : string.Join("; ", result.Errors);

        return View("Index", vm);
    }

    private static string MapFriendlyRuleName(string internalName)
    {
        if (internalName.Contains("Department", StringComparison.OrdinalIgnoreCase))
            return "DepartmentMatch";
        if (internalName.Contains("Capacity", StringComparison.OrdinalIgnoreCase))
            return "SeatAvailability";
        if (internalName.Contains("GPA", StringComparison.OrdinalIgnoreCase))
            return "MinimumGpa";
        return internalName;
    }

    private static string MapFriendlyRuleReason(string internalName, bool isEligible, string? rawReason, Student student, Course course)
    {
        if (isEligible)
        {
            if (internalName.Contains("Department", StringComparison.OrdinalIgnoreCase))
                return $"{student.DepartmentId} = {course.DepartmentId}";
            if (internalName.Contains("Capacity", StringComparison.OrdinalIgnoreCase))
                return $"{course.CurrentEnrollment}/{course.MaxCapacity}";
            if (internalName.Contains("GPA", StringComparison.OrdinalIgnoreCase))
                return $"GPA {student.Gpa:F2} >= 2.00";
            return "Eligible";
        }
        return rawReason ?? "Does not meet requirement";
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Drop(string? studentId, string courseCode)
    {
        var isAdmin = User.IsInRole(SimsRoles.Admin);
        string targetStudentId;

        if (isAdmin)
        {
            targetStudentId = studentId?.Trim() ?? string.Empty;
        }
        else
        {
            var ctx = await _accountService.GetCurrentUserContextAsync(User);
            if (string.IsNullOrWhiteSpace(ctx?.LinkedStudentId))
                return Forbid();
            // Reject attempts to drop another student's enrollment
            if (!string.IsNullOrWhiteSpace(studentId) &&
                !string.Equals(studentId.Trim(), ctx.LinkedStudentId, StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }
            targetStudentId = ctx.LinkedStudentId;

            // Enforce active registration window for Students (server-side)
            var selfRes = await _studentService.GetStudentByIdAsync(targetStudentId);
            var regWindow = await _registrationPeriodService.GetStatusForStudentAsync(selfRes.Data?.DepartmentId);
            if (!regWindow.IsOpen)
            {
                TempData["ErrorMessage"] = "Hiện chưa trong đợt đăng ký khóa học; không thể hủy đăng ký ngoài đợt.";
                return RedirectToAction(nameof(Index));
            }
        }

        var res = await _enrollmentDropService.DropEnrollmentAsync(targetStudentId, courseCode);
        if (res.Success)
        {
            var stuRes = await _studentService.GetStudentByIdAsync(targetStudentId);
            var crsRes = await _courseService.GetCourseByCodeAsync(courseCode);
            if (stuRes.Success && stuRes.Data != null && !string.IsNullOrWhiteSpace(stuRes.Data.Email))
            {
                var droppedEmail = EmailTemplates.EnrollmentDropped(
                    stuRes.Data.FullName,
                    stuRes.Data.StudentId,
                    courseCode,
                    crsRes.Data?.Title ?? courseCode);
                await _emailOutbox.EnqueueAsync(
                    stuRes.Data.Email,
                    stuRes.Data.FullName,
                    droppedEmail,
                    User.Identity?.Name ?? "system");
            }

            TempData["SuccessMessage"] = res.Message;
        }
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction(nameof(Index));
    }

    private async Task<EnrollmentPageViewModel> BuildPageViewModelAsync(
        string? studentId,
        string? courseCode,
        List<StrategyRuleCheckViewModel>? ruleChecks = null)
    {
        var isAdmin = User.IsInRole(SimsRoles.Admin);
        var ctx = await _accountService.GetCurrentUserContextAsync(User);

        var courses = new List<Course>();
        await foreach (var c in _courseService.GetAllCoursesStreamAsync())
            courses.Add(c);

        var courseTitles = courses.ToDictionary(c => c.CourseCode, c => c.Title, StringComparer.OrdinalIgnoreCase);

        if (!isAdmin)
        {
            var sid = ctx?.LinkedStudentId ?? string.Empty;
            Student? self = null;
            if (!string.IsNullOrWhiteSpace(sid))
            {
                var selfRes = await _studentService.GetStudentByIdAsync(sid);
                self = selfRes.Success ? selfRes.Data : null;
            }

            var ownEnrollments = new List<Enrollment>();
            if (!string.IsNullOrWhiteSpace(sid))
            {
                await foreach (var e in _enrollmentReader.GetByStudentStreamAsync(sid))
                    ownEnrollments.Add(e);
            }

            var regWindow = await _registrationPeriodService.GetStatusForStudentAsync(self?.DepartmentId);

            return new EnrollmentPageViewModel
            {
                IsStudentMode = true,
                LockedStudentId = sid,
                LockedStudentLabel = self != null
                    ? $"{self.StudentId} - {self.FullName} ({self.DepartmentId}, GPA {self.Gpa:F2})"
                    : sid,
                SelectedStudentId = sid,
                SelectedCourseCode = courseCode ?? courses.FirstOrDefault()?.CourseCode ?? string.Empty,
                Students = self != null ? [self] : [],
                Courses = courses,
                CourseTitles = courseTitles,
                Enrollments = ownEnrollments,
                RuleEvaluations = ruleChecks ?? new List<StrategyRuleCheckViewModel>(),
                RegistrationWindow = regWindow
            };
        }

        var students = new List<Student>();
        await foreach (var s in _studentService.GetAllStudentsStreamAsync())
            students.Add(s);

        var enrollments = new List<Enrollment>();
        await foreach (var e in _enrollmentReader.GetAllStreamAsync())
            enrollments.Add(e);

        return new EnrollmentPageViewModel
        {
            IsStudentMode = false,
            SelectedStudentId = studentId ?? students.FirstOrDefault()?.StudentId ?? string.Empty,
            SelectedCourseCode = courseCode ?? courses.FirstOrDefault()?.CourseCode ?? string.Empty,
            Students = students,
            Courses = courses,
            CourseTitles = courseTitles,
            Enrollments = enrollments,
            RuleEvaluations = ruleChecks ?? new List<StrategyRuleCheckViewModel>()
        };
    }
}
