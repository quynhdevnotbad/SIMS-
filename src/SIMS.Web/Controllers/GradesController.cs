// SIMS.Web/Controllers/GradesController.cs
// Academic Records / Grades controller: Admin overview + CSV export, Teacher/Admin grading, Student personal Transcript.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Application.Interfaces;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers;

[Authorize]
public class GradesController : Controller
{
    private readonly IGradeService _gradeService;
    private readonly ICourseService _courseService;
    private readonly ITeacherService _teacherService;
    private readonly IAccountService _accountService;

    public GradesController(
        IGradeService gradeService,
        ICourseService courseService,
        ITeacherService teacherService,
        IAccountService accountService)
    {
        _gradeService = gradeService;
        _courseService = courseService;
        _teacherService = teacherService;
        _accountService = accountService;
    }

    [HttpGet("/Grades")]
    [Authorize(Roles = SimsRoles.Admin)]
    public async Task<IActionResult> Index(string? semester, string? courseCode)
    {
        var courses = new List<Course>();
        await foreach (var c in _courseService.GetAllCoursesStreamAsync())
            courses.Add(c);

        var vm = new AdminGradesViewModel
        {
            Semester = semester,
            CourseCode = courseCode,
            AvailableSemesters = await _gradeService.GetSemestersAsync(),
            AvailableCourses = courses,
            Grades = await _gradeService.GetAllGradesAsync(semester, courseCode)
        };
        return View(vm);
    }

    [HttpGet("/Grades/ExportCsv")]
    [Authorize(Roles = SimsRoles.Admin)]
    public async Task<IActionResult> ExportCsv(string? semester, string? courseCode, CancellationToken cancellationToken)
    {
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = "attachment; filename=\"sims-grades.csv\"";
        await _gradeService.WriteGradesCsvAsync(Response.Body, semester, courseCode, cancellationToken);
        return new EmptyResult();
    }

    [HttpGet("/Grades/Transcript/{studentId?}")]
    public async Task<IActionResult> Transcript(string? studentId)
    {
        var ctx = await _accountService.GetCurrentUserContextAsync(User);
        if (ctx == null)
            return Challenge();

        var isAdmin = User.IsInRole(SimsRoles.Admin);
        var isTeacher = User.IsInRole(SimsRoles.Teacher) && !isAdmin;
        var isStudent = User.IsInRole(SimsRoles.Student) && !isAdmin;

        string targetStudentId;
        if (isStudent)
        {
            if (string.IsNullOrWhiteSpace(ctx.LinkedStudentId))
                return Forbid();

            // Strict ownership check: Student cannot inspect another student's transcript
            if (!string.IsNullOrWhiteSpace(studentId) &&
                !string.Equals(studentId.Trim(), ctx.LinkedStudentId, StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }
            targetStudentId = ctx.LinkedStudentId;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(studentId))
                return RedirectToAction("Index", "Dashboard");

            targetStudentId = studentId.Trim().ToUpperInvariant();
            if (isTeacher)
            {
                var allowed = !string.IsNullOrWhiteSpace(ctx.LinkedTeacherId) &&
                              await _teacherService.IsStudentEnrolledWithTeacherAsync(ctx.LinkedTeacherId, targetStudentId);
                if (!allowed)
                    return Forbid();
            }
        }

        var transcript = await _gradeService.GetTranscriptAsync(targetStudentId);
        if (transcript == null)
            return NotFound();

        return View(transcript);
    }

    [HttpPost("/Grades/Record")]
    [Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Teacher}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Record(RecordGradeInputModel input)
    {
        var courseCode = input.CourseCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!ModelState.IsValid)
        {
            var errMsg = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            TempData["ErrorMessage"] = string.IsNullOrWhiteSpace(errMsg) ? "Invalid grade input." : errMsg;
            return RedirectToAction("Roster", "Courses", new { id = courseCode });
        }

        var isAdmin = User.IsInRole(SimsRoles.Admin);
        var ctx = await _accountService.GetCurrentUserContextAsync(User);

        var res = await _gradeService.UpsertGradeAsync(new GradeUpsertRequest(
            input.StudentId,
            courseCode,
            input.Semester,
            input.NumericScore,
            input.Remarks,
            ctx?.LinkedTeacherId,
            isAdmin));

        if (res.Forbidden)
            return Forbid();

        if (res.Success)
            TempData["SuccessMessage"] = res.Message;
        else
            TempData["ErrorMessage"] = res.Message;

        return RedirectToAction("Roster", "Courses", new { id = courseCode });
    }
}
