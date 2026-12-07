// SIMS.Web/Controllers/BenchmarkController.cs
// MVC Page + REST API endpoint benchmarking GoF Decorator CachingStudentRepository vs direct EF Core DB read.

using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using SIMS.Application.Interfaces;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class BenchmarkController : Controller
{
    private readonly IStudentService _studentService;
    private readonly IStudentReader _cachedReader;
    private readonly EfStudentRepository _directDbReader;
    private readonly IMemoryCache _cache;

    public BenchmarkController(
        IStudentService studentService,
        IStudentReader cachedReader,
        EfStudentRepository directDbReader,
        IMemoryCache cache)
    {
        _studentService = studentService;
        _cachedReader = cachedReader;
        _directDbReader = directDbReader;
        _cache = cache;
    }

    [HttpGet("/Benchmark")]
    public async Task<IActionResult> Index()
    {
        var vm = await BuildBaseModelAsync();
        return View(vm);
    }

    [HttpPost("/Benchmark/Run")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Run(string targetStudentId, int iterations = 200)
    {
        var vm = await ExecuteBenchmarkAsync(targetStudentId, iterations);
        return View("Index", vm);
    }

    /// <summary>
    /// REST API endpoint: GET /api/benchmark/cache?studentId=SV2026001&iterations=200
    /// </summary>
    [HttpGet("/api/benchmark/cache")]
    [ProducesResponseType(typeof(BenchmarkResultViewModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ApiRunBenchmark([FromQuery] string studentId = "SV2026001", [FromQuery] int iterations = 200)
    {
        var vm = await ExecuteBenchmarkAsync(studentId, iterations);
        if (!vm.HasRun)
            return NotFound(new { error = vm.ErrorMessage });

        return Ok(new
        {
            vm.TargetStudentId,
            vm.StudentName,
            vm.Iterations,
            vm.ColdDbReadMs,
            vm.WarmCacheReadMs,
            vm.AvgDbReadMs,
            vm.AvgCacheReadMs,
            vm.SpeedupFactor
        });
    }

    private async Task<BenchmarkResultViewModel> BuildBaseModelAsync()
    {
        var students = new List<Student>();
        await foreach (var s in _studentService.GetAllStudentsStreamAsync())
            students.Add(s);

        return new BenchmarkResultViewModel
        {
            TargetStudentId = students.FirstOrDefault()?.StudentId ?? "SV2026001",
            AvailableStudents = students.Take(50).ToList()
        };
    }

    private async Task<BenchmarkResultViewModel> ExecuteBenchmarkAsync(string targetStudentId, int iterations)
    {
        var vm = await BuildBaseModelAsync();
        vm.Iterations = Math.Clamp(iterations, 10, 2000);
        vm.TargetStudentId = string.IsNullOrWhiteSpace(targetStudentId) ? vm.TargetStudentId : targetStudentId.Trim().ToUpperInvariant();

        var cacheKey = $"student_cache_{vm.TargetStudentId}";
        _cache.Remove(cacheKey);

        // 1. Cold read through Decorator (populates cache on miss)
        var swCold = Stopwatch.StartNew();
        var student = await _cachedReader.GetByIdAsync(vm.TargetStudentId);
        swCold.Stop();

        if (student == null)
        {
            vm.ErrorMessage = $"Student '{vm.TargetStudentId}' not found in database.";
            return vm;
        }

        vm.StudentName = student.FullName;
        vm.ColdDbReadMs = Math.Round(swCold.Elapsed.TotalMilliseconds, 4);

        // 2. Single warm cache hit
        var swWarm = Stopwatch.StartNew();
        _ = await _cachedReader.GetByIdAsync(vm.TargetStudentId);
        swWarm.Stop();
        vm.WarmCacheReadMs = Math.Round(swWarm.Elapsed.TotalMilliseconds, 4);

        // 3. Repeated direct DB reads vs repeated Decorator Cache hits
        var swDbLoop = Stopwatch.StartNew();
        for (int i = 0; i < vm.Iterations; i++)
        {
            _ = await _directDbReader.GetByIdAsync(vm.TargetStudentId);
        }
        swDbLoop.Stop();

        var swCacheLoop = Stopwatch.StartNew();
        for (int i = 0; i < vm.Iterations; i++)
        {
            _ = await _cachedReader.GetByIdAsync(vm.TargetStudentId);
        }
        swCacheLoop.Stop();

        vm.AvgDbReadMs = Math.Round(swDbLoop.Elapsed.TotalMilliseconds / vm.Iterations, 4);
        vm.AvgCacheReadMs = Math.Round(swCacheLoop.Elapsed.TotalMilliseconds / vm.Iterations, 5);
        vm.SpeedupFactor = vm.AvgCacheReadMs > 0
            ? Math.Round(vm.AvgDbReadMs / vm.AvgCacheReadMs, 1)
            : 0;
        vm.HasRun = true;

        return vm;
    }
}
