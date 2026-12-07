// SIMS.Web/Controllers/AnnouncementsController.cs
// Admin-only school-wide announcement composer with target group selection, Preview step, and Confirm & Send into EmailOutbox.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Application.Interfaces;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class AnnouncementsController : Controller
{
    private readonly IAnnouncementService _announcementService;
    private readonly IDepartmentService _departmentService;
    private readonly ICourseService _courseService;
    private readonly IStudentService _studentService;
    private readonly IRegistrationPeriodService _periodService;

    public AnnouncementsController(
        IAnnouncementService announcementService,
        IDepartmentService departmentService,
        ICourseService courseService,
        IStudentService studentService,
        IRegistrationPeriodService periodService)
    {
        _announcementService = announcementService;
        _departmentService = departmentService;
        _courseService = courseService;
        _studentService = studentService;
        _periodService = periodService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        string? studentId = null,
        int? periodId = null,
        CancellationToken cancellationToken = default)
    {
        var vm = new AnnouncementComposeViewModel();
        if (!string.IsNullOrWhiteSpace(studentId))
        {
            vm.TargetType = AnnouncementTargetTypes.SingleStudent;
            vm.StudentId = studentId.Trim();
        }
        else if (periodId.HasValue)
        {
            var period = await _periodService.GetByIdAsync(periodId.Value, cancellationToken);
            if (period != null)
            {
                if (!string.IsNullOrWhiteSpace(period.DepartmentId))
                {
                    vm.TargetType = AnnouncementTargetTypes.Department;
                    vm.DepartmentId = period.DepartmentId;
                }
                else
                {
                    vm.TargetType = AnnouncementTargetTypes.AllStudents;
                }

                vm.Subject = $"Thông báo mở đợt đăng ký khóa học: {period.Name}";
                vm.Body =
                    $"Phòng Đào tạo thông báo đợt đăng ký khóa học \"{period.Name}\" mở từ ngày {period.StartDate:dd/MM/yyyy} đến hết ngày {period.EndDate:dd/MM/yyyy} (giờ Việt Nam).\n\n" +
                    "Sinh viên vui lòng đăng nhập hệ thống SIMS, vào mục Đăng ký khóa học để chọn học phần phù hợp trong thời gian quy định. " +
                    "Sau thời hạn trên, hệ thống sẽ đóng đăng ký và chuyển sang chế độ chỉ xem.";
            }
        }
        await PopulateLookupsAsync(vm);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Preview(AnnouncementComposeViewModel model, CancellationToken cancellationToken = default)
    {
        await PopulateLookupsAsync(model);
        if (!ModelState.IsValid)
            return View("Index", model);

        var targetValue = ResolveTargetValue(model);
        var preview = await _announcementService.PreviewAsync(model.TargetType, targetValue, cancellationToken);
        if (!preview.Success)
        {
            ModelState.AddModelError(string.Empty, preview.Error ?? "Failed to resolve recipient group.");
            return View("Index", model);
        }

        model.Preview = preview;
        return View("Index", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(AnnouncementComposeViewModel model, CancellationToken cancellationToken = default)
    {
        await PopulateLookupsAsync(model);
        if (!ModelState.IsValid)
            return View("Index", model);

        var adminEmail = User.Identity?.Name ?? "admin";
        var targetValue = ResolveTargetValue(model);
        var res = await _announcementService.SendAsync(
            model.TargetType,
            targetValue,
            model.Subject,
            model.Body,
            adminEmail,
            cancellationToken);

        if (!res.Success)
        {
            ModelState.AddModelError(string.Empty, res.Error ?? "Failed to queue announcement.");
            return View("Index", model);
        }

        TempData["SuccessMessage"] =
            $"Queued announcement '{model.Subject}' for {res.QueuedCount} recipient(s) ({res.TargetLabel}).";
        return RedirectToAction("Index", "Emails");
    }

    private static string? ResolveTargetValue(AnnouncementComposeViewModel model) =>
        model.TargetType switch
        {
            AnnouncementTargetTypes.Department => model.DepartmentId,
            AnnouncementTargetTypes.Course => model.CourseCode,
            AnnouncementTargetTypes.SingleStudent => model.StudentId,
            _ => null
        };

    private async Task PopulateLookupsAsync(AnnouncementComposeViewModel vm)
    {
        var depts = await _departmentService.GetAllAsync();
        vm.Departments = depts.Select(d => (d.DepartmentId, d.Name)).ToList();
        var courses = new List<(string CourseCode, string Title)>();
        await foreach (var c in _courseService.GetAllCoursesStreamAsync())
        {
            courses.Add((c.CourseCode, c.Title));
        }
        vm.Courses = courses.OrderBy(c => c.CourseCode, StringComparer.OrdinalIgnoreCase).ToList();

        var students = new List<(string StudentId, string FullName, string Email)>();
        await foreach (var s in _studentService.GetAllStudentsStreamAsync())
        {
            students.Add((s.StudentId, s.FullName, s.Email));
        }
        vm.Students = students.OrderBy(s => s.StudentId, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
