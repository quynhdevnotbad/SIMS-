// SIMS.Web/Controllers/StudentsController.cs
// Role-aware Student controller: Admin (full CRUD), Teacher (only students in assigned courses), Student (own profile only).

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers;

[Authorize]
public class StudentsController : Controller
{
    private readonly IStudentService _studentService;
    private readonly IStudentQueryService _studentQueryService;
    private readonly ICourseService _courseService;
    private readonly IEnrollmentReader _enrollmentReader;
    private readonly ITeacherService _teacherService;
    private readonly IAccountService _accountService;
    private readonly IAdminProvisioningService _provisioningService;
    private readonly IEmailOutboxService _emailOutbox;
    private readonly ILogger<StudentsController> _logger;

    public StudentsController(
        IStudentService studentService,
        IStudentQueryService studentQueryService,
        ICourseService courseService,
        IEnrollmentReader enrollmentReader,
        ITeacherService teacherService,
        IAccountService accountService,
        IAdminProvisioningService provisioningService,
        IEmailOutboxService emailOutbox,
        ILogger<StudentsController> logger)
    {
        _studentService = studentService;
        _studentQueryService = studentQueryService;
        _courseService = courseService;
        _enrollmentReader = enrollmentReader;
        _teacherService = teacherService;
        _accountService = accountService;
        _provisioningService = provisioningService;
        _emailOutbox = emailOutbox;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Teacher}")]
    public async Task<IActionResult> Index(
        string? search,
        string? department,
        string sortBy = "studentId",
        string sortDir = "asc",
        int page = 1,
        int pageSize = 20)
    {
        if (User.IsInRole(SimsRoles.Teacher) && !User.IsInRole(SimsRoles.Admin))
        {
            var ctx = await _accountService.GetCurrentUserContextAsync(User);
            var rows = string.IsNullOrWhiteSpace(ctx?.LinkedTeacherId)
                ? new List<TeacherCourseEnrollmentDto>()
                : await _teacherService.GetEnrolledStudentsForTeacherAsync(ctx.LinkedTeacherId);

            var teacherDepts = rows
                .Select(r => r.DepartmentId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d)
                .ToList();

            IEnumerable<TeacherCourseEnrollmentDto> filteredRows = rows;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                filteredRows = filteredRows.Where(r =>
                    r.StudentId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    r.StudentName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    r.CourseCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    r.CourseTitle.Contains(q, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(department))
            {
                filteredRows = filteredRows.Where(r =>
                    r.DepartmentId.Equals(department.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            var rowList = filteredRows.ToList();
            return View(new StudentListViewModel
            {
                Search = search,
                Department = department,
                IsTeacher = true,
                TotalCount = rowList.Count,
                TeacherRows = rowList,
                Departments = teacherDepts
            });
        }

        // Server-side DB pagination (Skip/Take runs in SQL, never loads all rows into RAM)
        var paged = await _studentQueryService.GetPagedAsync(search, department, sortBy, sortDir, page, pageSize);
        var departments = await _studentQueryService.GetDepartmentsInUseAsync();
        var refCounts = await _studentQueryService.GetReferenceCountsByStudentsAsync(paged.Items.Select(s => s.StudentId));

        return View(new StudentListViewModel
        {
            Search = search,
            Department = department,
            SortBy = sortBy,
            SortDir = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc",
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount,
            TotalPages = paged.TotalPages,
            StartItem = paged.StartItem,
            EndItem = paged.EndItem,
            IsAdmin = true,
            Students = paged.Items,
            StudentReferences = refCounts,
            Departments = departments
        });
    }

    [HttpGet]
    [Authorize(Roles = SimsRoles.Admin)]
    public async Task<IActionResult> ExportCsv(string? search, string? department, CancellationToken cancellationToken)
    {
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = "attachment; filename=\"sims-students.csv\"";
        await _studentQueryService.WriteStudentsCsvAsync(Response.Body, search, department, cancellationToken);
        return new EmptyResult();
    }

    [HttpGet]
    [Authorize(Roles = SimsRoles.Student)]
    public async Task<IActionResult> MyProfile()
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        if (string.IsNullOrWhiteSpace(ctx?.LinkedStudentId))
        {
            TempData["ErrorMessage"] = "No student profile is linked to your account.";
            return RedirectToAction("Index", "Dashboard");
        }

        return RedirectToAction(nameof(Details), new { id = ctx.LinkedStudentId });
    }

    [HttpGet]
    public async Task<IActionResult> Details(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return NotFound();

        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        if (ctx == null)
            return Challenge();

        var isAdmin = User.IsInRole(SimsRoles.Admin);
        var isTeacher = User.IsInRole(SimsRoles.Teacher);
        var isStudent = User.IsInRole(SimsRoles.Student);

        // Strict server-side ownership enforcement
        if (!isAdmin)
        {
            if (isStudent && !string.Equals(ctx.LinkedStudentId, id.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }

            if (isTeacher)
            {
                var allowed = !string.IsNullOrWhiteSpace(ctx.LinkedTeacherId) &&
                              await _teacherService.IsStudentEnrolledWithTeacherAsync(ctx.LinkedTeacherId, id);
                if (!allowed)
                {
                    return Forbid();
                }
            }
        }

        var result = await _studentService.GetStudentByIdAsync(id);
        if (!result.Success || result.Data == null)
            return NotFound();

        var courses = new Dictionary<string, Course>(StringComparer.OrdinalIgnoreCase);
        await foreach (var c in _courseService.GetAllCoursesStreamAsync())
            courses[c.CourseCode] = c;

        var enrollments = new List<StudentEnrollmentDetailItem>();
        await foreach (var e in _enrollmentReader.GetByStudentStreamAsync(result.Data.StudentId))
        {
            courses.TryGetValue(e.CourseCode, out var course);
            enrollments.Add(new StudentEnrollmentDetailItem(
                e.CourseCode,
                course?.Title ?? e.CourseCode,
                course?.Credits ?? 0,
                course?.DepartmentId ?? "-",
                e.EnrolledAt,
                e.Status));
        }

        return View(new StudentDetailsViewModel
        {
            Student = result.Data,
            CanEditProfile = isAdmin || (isStudent && string.Equals(ctx.LinkedStudentId, result.Data.StudentId, StringComparison.OrdinalIgnoreCase)),
            CanEditGpa = isAdmin,
            Enrollments = enrollments
        });
    }

    [HttpGet]
    [Authorize(Roles = SimsRoles.Admin)]
    public IActionResult Create()
    {
        return View(new StudentFormViewModel());
    }

    [HttpPost]
    [Authorize(Roles = SimsRoles.Admin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StudentFormViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(model);

        var adminEmail = User.Identity?.Name ?? "admin";
        var result = await _provisioningService.CreateStudentWithAccountAsync(new AdminCreateStudentRequest(
            StudentId: model.StudentId,
            FullName: model.FullName,
            Email: model.Email,
            Gpa: model.Gpa,
            DepartmentId: model.DepartmentId,
            PasswordMode: model.PasswordMode,
            ManualPassword: model.ManualPassword,
            EmailDeliveryMode: model.EmailDeliveryMode,
            AdminEmail: adminEmail), cancellationToken);

        if (!result.Success)
        {
            foreach (var err in result.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        // Queue account provisioning email (TempPassword or 1-hour single-use SetPasswordLink)
        var loginUrl = Url.Action("Login", "Account", null, Request.Scheme) ?? "/Account/Login";
        RenderedEmail renderedEmail;
        if (string.Equals(result.EmailDeliveryMode, "SetPasswordLink", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(result.ResetToken))
        {
            var setupLink = Url.Action("ResetPassword", "Account", new { email = result.Email, token = result.ResetToken }, Request.Scheme)
                ?? $"/Account/ResetPassword?email={Uri.EscapeDataString(result.Email!)}&token={Uri.EscapeDataString(result.ResetToken)}";
            renderedEmail = EmailTemplates.AccountCreatedWithSetupLink(
                result.FullName!,
                result.Email!,
                "Sinh viên",
                result.RecordId!,
                model.DepartmentId,
                setupLink);
        }
        else
        {
            renderedEmail = EmailTemplates.AccountCreatedWithTempPassword(
                result.FullName!,
                result.Email!,
                "Sinh viên",
                result.RecordId!,
                model.DepartmentId,
                result.GeneratedPassword ?? string.Empty,
                loginUrl);
        }

        await _emailOutbox.EnqueueAsync(result.Email!, result.FullName, renderedEmail, adminEmail, cancellationToken);

        if (string.Equals(model.PasswordMode, "Auto", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(result.GeneratedPassword))
        {
            TempData["OneTimeCredentialNotice"] =
                $"Account created for {result.FullName} ({result.RecordId} / {result.Email}). Temporary password (shown once): {result.GeneratedPassword}";
        }
        else
        {
            TempData["SuccessMessage"] = $"Created student {result.RecordId} ({result.FullName}) and queued account email for {result.Email}.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    [Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Student}")]
    public async Task<IActionResult> Edit(string id)
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        var isAdmin = User.IsInRole(SimsRoles.Admin);

        // Server-side ownership check: Student may only edit their own linked profile
        if (!isAdmin)
        {
            if (ctx == null || !string.Equals(ctx.LinkedStudentId, id?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }
            id = ctx.LinkedStudentId!;
        }

        var result = await _studentService.GetStudentByIdAsync(id);
        if (!result.Success || result.Data == null)
        {
            TempData["ErrorMessage"] = $"Student '{id}' was not found.";
            return RedirectToAction(isAdmin ? nameof(Index) : "Index", isAdmin ? null : "Dashboard");
        }

        var s = result.Data;
        return View(new StudentFormViewModel
        {
            StudentId = s.StudentId,
            FullName = s.FullName,
            Email = s.Email,
            Gpa = s.Gpa,
            DepartmentId = s.DepartmentId,
            IsSelfServiceStudent = !isAdmin
        });
    }

    [HttpPost]
    [Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Student}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(StudentFormViewModel model)
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        var isAdmin = User.IsInRole(SimsRoles.Admin);

        if (!isAdmin)
        {
            if (ctx == null || string.IsNullOrWhiteSpace(ctx.LinkedStudentId))
            {
                return Forbid();
            }
            // Never trust StudentId from the submitted form for Student role
            if (!string.Equals(ctx.LinkedStudentId, model.StudentId?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }
            model.StudentId = ctx.LinkedStudentId;
            model.IsSelfServiceStudent = true;
        }

        if (!ModelState.IsValid)
            return View(model);

        var profileRes = await _studentService.UpdateStudentProfileAsync(model.StudentId, model.FullName, model.Email);
        if (!profileRes.Success)
        {
            foreach (var err in profileRes.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        if (isAdmin)
        {
            var gpaRes = await _studentService.UpdateStudentGpaAsync(model.StudentId, model.Gpa);
            if (!gpaRes.Success)
            {
                foreach (var err in gpaRes.Errors)
                    ModelState.AddModelError(string.Empty, err);
                return View(model);
            }
        }

        if (!isAdmin)
        {
            await _accountService.SyncSignedInUserFullNameAsync(User, model.FullName);
        }

        _logger.LogInformation("Updated student {StudentId} via MVC UI (isAdmin={IsAdmin}).", model.StudentId, isAdmin);
        TempData["SuccessMessage"] = $"Updated student {model.StudentId}.";
        return isAdmin
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Details), new { id = model.StudentId });
    }

    [HttpPost]
    [Authorize(Roles = SimsRoles.Admin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var refs = await _studentQueryService.GetReferenceCountsAsync(id);
        if (refs.EnrollmentCount > 0 || refs.GradeCount > 0)
        {
            TempData["ErrorMessage"] =
                $"Cannot delete student '{id}' because they have {refs.EnrollmentCount} active enrollment(s) and {refs.GradeCount} grade record(s). Remove enrollments and grades first.";
            return RedirectToAction(nameof(Index));
        }

        var res = await _studentService.DeleteStudentAsync(id);
        if (!res.Success)
        {
            TempData["ErrorMessage"] = string.Join("; ", res.Errors);
        }
        else
        {
            TempData["SuccessMessage"] = $"Deleted student {id}.";
        }

        return RedirectToAction(nameof(Index));
    }
}
