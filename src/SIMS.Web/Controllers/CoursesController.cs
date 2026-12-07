// SIMS.Web/Controllers/CoursesController.cs
// Role-aware Course controller: Admin (CRUD + Teacher assignment), Teacher (assigned courses + roster), Student (catalog view).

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
public class CoursesController : Controller
{
    private readonly ICourseService _courseService;
    private readonly ICourseRepository _courseRepository;
    private readonly IEnrollmentReader _enrollmentReader;
    private readonly ITeacherService _teacherService;
    private readonly IGradeService _gradeService;
    private readonly IAccountService _accountService;
    private readonly IEmailOutboxService _emailOutbox;
    private readonly IStudentService _studentService;
    private readonly IRegistrationPeriodService _registrationPeriodService;

    public CoursesController(
        ICourseService courseService,
        ICourseRepository courseRepository,
        IEnrollmentReader enrollmentReader,
        ITeacherService teacherService,
        IGradeService gradeService,
        IAccountService accountService,
        IEmailOutboxService emailOutbox,
        IStudentService studentService,
        IRegistrationPeriodService registrationPeriodService)
    {
        _courseService = courseService;
        _courseRepository = courseRepository;
        _enrollmentReader = enrollmentReader;
        _teacherService = teacherService;
        _gradeService = gradeService;
        _accountService = accountService;
        _emailOutbox = emailOutbox;
        _studentService = studentService;
        _registrationPeriodService = registrationPeriodService;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var isAdmin = User.IsInRole(SimsRoles.Admin);
        var isTeacher = User.IsInRole(SimsRoles.Teacher) && !isAdmin;
        var isStudent = User.IsInRole(SimsRoles.Student) && !isAdmin;
        var ctx = await _accountService.GetCurrentUserContextAsync(User);

        var courses = new List<Course>();
        if (isTeacher && !string.IsNullOrWhiteSpace(ctx?.LinkedTeacherId))
        {
            var assigned = await _teacherService.GetCoursesByTeacherAsync(ctx.LinkedTeacherId);
            foreach (var r in assigned)
            {
                var c = new Course(r.CourseCode, r.Title, r.Credits, r.DepartmentId, r.MaxCapacity);
                for (int i = 0; i < r.CurrentEnrollment && c.HasCapacity; i++)
                    c.IncrementEnrollment();
                courses.Add(c);
            }
        }
        else
        {
            await foreach (var c in _courseService.GetAllCoursesStreamAsync())
                courses.Add(c);
        }

        var enrolledSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var isRegistrationOpen = false;
        if (isStudent && !string.IsNullOrWhiteSpace(ctx?.LinkedStudentId))
        {
            await foreach (var e in _enrollmentReader.GetByStudentStreamAsync(ctx.LinkedStudentId))
                enrolledSet.Add(e.CourseCode);

            var selfRes = await _studentService.GetStudentByIdAsync(ctx.LinkedStudentId);
            var regWindow = await _registrationPeriodService.GetStatusForStudentAsync(selfRes.Data?.DepartmentId);
            isRegistrationOpen = regWindow.IsOpen;
        }

        var vm = new CourseListViewModel
        {
            Courses = courses,
            CourseTeachers = await _teacherService.GetCourseTeacherMapAsync(),
            EnrolledCourseCodes = enrolledSet,
            IsAdmin = isAdmin,
            IsTeacher = isTeacher,
            IsStudent = isStudent,
            IsRegistrationOpen = isRegistrationOpen
        };

        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Teacher}")]
    public async Task<IActionResult> Roster(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return NotFound();

        if (!User.IsInRole(SimsRoles.Admin))
        {
            var ctx = await _accountService.GetCurrentUserContextAsync(User);
            var teaches = !string.IsNullOrWhiteSpace(ctx?.LinkedTeacherId) &&
                          await _teacherService.TeachesCourseAsync(ctx.LinkedTeacherId, id);
            if (!teaches)
            {
                return Forbid();
            }
        }

        var courseRes = await _courseService.GetCourseByCodeAsync(id);
        if (!courseRes.Success || courseRes.Data == null)
            return NotFound();

        var teacherMap = await _teacherService.GetCourseTeacherMapAsync();
        teacherMap.TryGetValue(courseRes.Data.CourseCode, out var teacher);

        var students = await _teacherService.GetEnrolledStudentsForCourseAsync(courseRes.Data.CourseCode);
        var grades = await _gradeService.GetGradesForCourseAsync(courseRes.Data.CourseCode);
        var latestGrades = grades
            .GroupBy(g => g.StudentId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAtUtc).First(), StringComparer.OrdinalIgnoreCase);

        return View(new CourseRosterViewModel
        {
            Course = courseRes.Data,
            TeacherLabel = teacher != null ? $"{teacher.TeacherId} - {teacher.FullName}" : "Unassigned",
            Students = students,
            LatestGradesByStudent = latestGrades
        });
    }

    [HttpGet]
    [Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Teacher}")]
    public async Task<IActionResult> ExportRosterCsv(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return NotFound();

        if (!User.IsInRole(SimsRoles.Admin))
        {
            var ctx = await _accountService.GetCurrentUserContextAsync(User);
            var teaches = !string.IsNullOrWhiteSpace(ctx?.LinkedTeacherId) &&
                          await _teacherService.TeachesCourseAsync(ctx.LinkedTeacherId, id);
            if (!teaches)
                return Forbid();
        }

        var courseRes = await _courseService.GetCourseByCodeAsync(id);
        if (!courseRes.Success || courseRes.Data == null)
            return NotFound();

        var code = courseRes.Data.CourseCode;
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = $"attachment; filename=\"roster-{code}.csv\"";
        await _teacherService.WriteCourseRosterCsvAsync(Response.Body, code, cancellationToken);
        return new EmptyResult();
    }

    [HttpGet]
    [Authorize(Roles = SimsRoles.Admin)]
    public async Task<IActionResult> Create()
    {
        return View(new CourseFormViewModel
        {
            AvailableTeachers = await _teacherService.GetAllAsync()
        });
    }

    [HttpPost]
    [Authorize(Roles = SimsRoles.Admin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CourseFormViewModel model)
    {
        model.AvailableTeachers = await _teacherService.GetAllAsync();
        if (!ModelState.IsValid)
            return View(model);

        var dto = new CourseDto
        {
            CourseCode = model.CourseCode,
            Title = model.Title,
            Credits = model.Credits,
            DepartmentId = model.DepartmentId,
            MaxCapacity = model.MaxCapacity
        };

        var result = await _courseService.CreateCourseAsync(dto);
        if (!result.Success)
        {
            foreach (var err in result.Errors)
                ModelState.AddModelError(string.Empty, err);
            return View(model);
        }

        if (!string.IsNullOrWhiteSpace(model.TeacherId))
        {
            var assigned = await _teacherService.AssignTeacherToCourseAsync(result.Data!.CourseCode, model.TeacherId);
            if (assigned)
            {
                await QueueTeacherAssignedEmailAsync(
                    model.TeacherId,
                    result.Data!.CourseCode,
                    result.Data.Title,
                    result.Data.Credits,
                    result.Data.DepartmentId,
                    result.Data.MaxCapacity);
            }
        }

        TempData["SuccessMessage"] = $"Created course {result.Data!.CourseCode} ({result.Data.Title}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    [Authorize(Roles = SimsRoles.Admin)]
    public async Task<IActionResult> Edit(string id)
    {
        var result = await _courseService.GetCourseByCodeAsync(id);
        if (!result.Success || result.Data == null)
        {
            TempData["ErrorMessage"] = $"Course '{id}' was not found.";
            return RedirectToAction(nameof(Index));
        }

        var c = result.Data;
        var teacherMap = await _teacherService.GetCourseTeacherMapAsync();
        teacherMap.TryGetValue(c.CourseCode, out var assignedTeacher);

        return View(new CourseFormViewModel
        {
            CourseCode = c.CourseCode,
            Title = c.Title,
            Credits = c.Credits,
            DepartmentId = c.DepartmentId,
            MaxCapacity = c.MaxCapacity,
            TeacherId = assignedTeacher?.TeacherId,
            AvailableTeachers = await _teacherService.GetAllAsync()
        });
    }

    [HttpPost]
    [Authorize(Roles = SimsRoles.Admin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CourseFormViewModel model)
    {
        model.AvailableTeachers = await _teacherService.GetAllAsync();
        if (!ModelState.IsValid)
            return View(model);

        var existingRes = await _courseService.GetCourseByCodeAsync(model.CourseCode);
        if (!existingRes.Success || existingRes.Data == null)
        {
            TempData["ErrorMessage"] = $"Course '{model.CourseCode}' was not found.";
            return RedirectToAction(nameof(Index));
        }

        var currentEnrollment = existingRes.Data.CurrentEnrollment;
        if (model.MaxCapacity < currentEnrollment)
        {
            ModelState.AddModelError(nameof(model.MaxCapacity),
                $"Max capacity ({model.MaxCapacity}) cannot be less than current enrollment ({currentEnrollment}).");
            return View(model);
        }

        try
        {
            var updated = new Course(model.CourseCode, model.Title, model.Credits, model.DepartmentId, model.MaxCapacity);
            for (int i = 0; i < currentEnrollment; i++)
                updated.IncrementEnrollment();

            var ok = await _courseRepository.UpdateAsync(updated);
            if (!ok)
            {
                ModelState.AddModelError(string.Empty, "Failed to save course changes.");
                return View(model);
            }

            var teacherMapBefore = await _teacherService.GetCourseTeacherMapAsync();
            teacherMapBefore.TryGetValue(updated.CourseCode, out var previousTeacher);

            var assignOk = await _teacherService.AssignTeacherToCourseAsync(updated.CourseCode, model.TeacherId);
            var trimmedTeacherId = model.TeacherId?.Trim();
            if (assignOk &&
                !string.IsNullOrWhiteSpace(trimmedTeacherId) &&
                !string.Equals(previousTeacher?.TeacherId, trimmedTeacherId, StringComparison.OrdinalIgnoreCase))
            {
                await QueueTeacherAssignedEmailAsync(
                    trimmedTeacherId,
                    updated.CourseCode,
                    updated.Title,
                    updated.Credits,
                    updated.DepartmentId,
                    updated.MaxCapacity);
            }

            TempData["SuccessMessage"] = $"Updated course {updated.CourseCode}.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(model);
        }
    }

    [HttpPost]
    [Authorize(Roles = SimsRoles.Admin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var enrolled = await _teacherService.GetEnrolledStudentsForCourseAsync(id);
        var grades = await _gradeService.GetGradesForCourseAsync(id);
        if (enrolled.Count > 0 || grades.Count > 0)
        {
            TempData["ErrorMessage"] =
                $"Cannot delete course '{id}' because it has {enrolled.Count} enrolled student(s) and {grades.Count} grade record(s).";
            return RedirectToAction(nameof(Index));
        }

        var ok = await _courseRepository.DeleteAsync(id);
        if (!ok)
            TempData["ErrorMessage"] = $"Course '{id}' could not be deleted.";
        else
            TempData["SuccessMessage"] = $"Deleted course {id}.";

        return RedirectToAction(nameof(Index));
    }

    private async Task QueueTeacherAssignedEmailAsync(
        string teacherId,
        string courseCode,
        string courseTitle,
        int credits,
        string departmentId,
        int maxCapacity)
    {
        var teacher = await _teacherService.GetByTeacherIdAsync(teacherId.Trim());
        if (teacher == null || string.IsNullOrWhiteSpace(teacher.Email))
            return;

        var email = EmailTemplates.TeacherCourseAssigned(
            teacher.FullName,
            teacher.TeacherId,
            courseCode,
            courseTitle,
            credits,
            departmentId,
            maxCapacity);

        await _emailOutbox.EnqueueAsync(
            teacher.Email,
            teacher.FullName,
            email,
            User.Identity?.Name ?? "admin");
    }
}
