// SIMS.Web/Controllers/Api/StudentsApiController.cs
// Role-protected REST API controller exposing JSON endpoints with server-side ownership checks.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;
using SIMS.Web.Services;

namespace SIMS.Web.Controllers.Api;

[ApiController]
[Authorize]
[Route("api/students")]
public class StudentsApiController : ControllerBase
{
    private readonly IStudentService _studentService;
    private readonly ITeacherService _teacherService;
    private readonly IAccountService _accountService;

    public StudentsApiController(
        IStudentService studentService,
        ITeacherService teacherService,
        IAccountService accountService)
    {
        _studentService = studentService;
        _teacherService = teacherService;
        _accountService = accountService;
    }

    [HttpGet]
    [Authorize(Roles = $"{SimsRoles.Admin},{SimsRoles.Teacher}")]
    public async Task<ActionResult<List<Student>>> GetAll()
    {
        if (User.IsInRole(SimsRoles.Teacher) && !User.IsInRole(SimsRoles.Admin))
        {
            var ctx = await _accountService.GetCurrentUserContextAsync(User);
            if (string.IsNullOrWhiteSpace(ctx?.LinkedTeacherId))
                return Ok(new List<Student>());

            var allowedRows = await _teacherService.GetEnrolledStudentsForTeacherAsync(ctx.LinkedTeacherId);
            var allowedIds = allowedRows
                .Select(r => r.StudentId)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var scopedList = new List<Student>();
            foreach (var sid in allowedIds)
            {
                var r = await _studentService.GetStudentByIdAsync(sid);
                if (r.Success && r.Data != null)
                    scopedList.Add(r.Data);
            }
            return Ok(scopedList);
        }

        var list = new List<Student>();
        await foreach (var s in _studentService.GetAllStudentsStreamAsync())
            list.Add(s);
        return Ok(list);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<Student>> GetById(string id)
    {
        if (!User.IsInRole(SimsRoles.Admin))
        {
            var ctx = await _accountService.GetCurrentUserContextAsync(User);
            if (ctx == null)
                return Unauthorized();

            if (User.IsInRole(SimsRoles.Student) &&
                !string.Equals(ctx.LinkedStudentId, id.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Forbid();
            }

            if (User.IsInRole(SimsRoles.Teacher))
            {
                var allowed = !string.IsNullOrWhiteSpace(ctx.LinkedTeacherId) &&
                              await _teacherService.IsStudentEnrolledWithTeacherAsync(ctx.LinkedTeacherId, id);
                if (!allowed)
                    return Forbid();
            }
        }

        var res = await _studentService.GetStudentByIdAsync(id);
        if (!res.Success || res.Data == null)
            return NotFound(new { errors = res.Errors });
        return Ok(res.Data);
    }

    [HttpPost]
    [Authorize(Roles = SimsRoles.Admin)]
    public async Task<ActionResult<Student>> Create([FromBody] StudentDto dto)
    {
        var res = await _studentService.RegisterStudentAsync(dto);
        if (!res.Success || res.Data == null)
            return BadRequest(new { errors = res.Errors });
        return CreatedAtAction(nameof(GetById), new { id = res.Data.StudentId }, res.Data);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = SimsRoles.Admin)]
    public async Task<IActionResult> Delete(string id)
    {
        var res = await _studentService.DeleteStudentAsync(id);
        if (!res.Success)
            return NotFound(new { errors = res.Errors });
        return NoContent();
    }
}
