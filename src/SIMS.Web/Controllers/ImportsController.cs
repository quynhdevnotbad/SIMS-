// SIMS.Web/Controllers/ImportsController.cs
// Admin-only MVC Page + REST API for O(1) memory streaming CSV upload, 10k sample generator, and import performance telemetry.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Domain.Abstractions;
using SIMS.Infrastructure.Identity;
using SIMS.Web.Models;

namespace SIMS.Web.Controllers;

[Authorize(Roles = SimsRoles.Admin)]
public class ImportsController : Controller
{
    private static readonly string[] SampleDepartments = ["DEP-CS", "DEP-BUS", "DEP-DES"];
    private static readonly string[] SampleFirstNames = ["An", "Binh", "Chi", "Dung", "Giang", "Hai", "Khanh", "Linh", "Minh", "Nam", "Phuc", "Trang"];
    private static readonly string[] SampleLastNames = ["Nguyen", "Tran", "Le", "Pham", "Hoang", "Vu", "Do", "Bui", "Dang", "Ngo"];

    private readonly ICsvImportService _csvImportService;
    private readonly IStudentReader _studentReader;
    private readonly ILogger<ImportsController> _logger;

    public ImportsController(
        ICsvImportService csvImportService,
        IStudentReader studentReader,
        ILogger<ImportsController> logger)
    {
        _csvImportService = csvImportService;
        _studentReader = studentReader;
        _logger = logger;
    }

    [HttpGet("/Imports")]
    public async Task<IActionResult> Index()
    {
        var vm = new ImportPageViewModel
        {
            CurrentStudentCount = await _studentReader.CountAsync()
        };
        return View(vm);
    }

    [HttpGet("/Imports/DownloadSampleCsv")]
    public async Task<IActionResult> DownloadSampleCsv([FromQuery] int rows = 5, CancellationToken cancellationToken = default)
    {
        var count = Math.Clamp(rows, 1, 50000);
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = $"attachment; filename=\"sims-sample-{count}.csv\"";

        await WriteSampleCsvAsync(Response.Body, count, cancellationToken);
        return new EmptyResult();
    }

    [HttpPost("/Imports/Upload")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(IFormFile? csvFile, CancellationToken cancellationToken)
    {
        var vm = new ImportPageViewModel();
        if (csvFile == null || csvFile.Length == 0)
        {
            vm.ErrorMessage = "Please choose a valid non-empty CSV file to upload.";
            vm.CurrentStudentCount = await _studentReader.CountAsync();
            return View("Index", vm);
        }

        await using var stream = csvFile.OpenReadStream();
        await ExecuteMeasuredImportAsync(vm, stream, csvFile.FileName, cancellationToken);
        return View("Index", vm);
    }

    [HttpPost("/Imports/RunSample10k")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RunSample10k(CancellationToken cancellationToken)
    {
        var vm = new ImportPageViewModel();
        await using var ms = new MemoryStream();
        await WriteSampleCsvAsync(ms, 10000, cancellationToken);
        ms.Position = 0;

        await ExecuteMeasuredImportAsync(vm, ms, "sims-sample-10000.csv (generated)", cancellationToken);
        return View("Index", vm);
    }

    /// <summary>
    /// REST API endpoint: POST /api/imports/students (multipart/form-data file upload)
    /// </summary>
    [HttpPost("/api/imports/students")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(CsvImportSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ApiImportStudents(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { error = "A non-empty CSV file is required in form field 'file'." });
        }

        await using var stream = file.OpenReadStream();
        var summary = await _csvImportService.ImportStudentsFromCsvAsync(stream, cancellationToken);
        return Ok(summary);
    }

    private async Task ExecuteMeasuredImportAsync(
        ImportPageViewModel vm,
        Stream stream,
        string fileName,
        CancellationToken cancellationToken)
    {
        var memBefore = GC.GetTotalMemory(forceFullCollection: false);
        var sw = Stopwatch.StartNew();

        vm.Summary = await _csvImportService.ImportStudentsFromCsvAsync(stream, cancellationToken);

        sw.Stop();
        var memAfter = GC.GetTotalMemory(forceFullCollection: false);

        vm.ProcessedFileName = fileName;
        vm.ElapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
        vm.RowsPerSecond = sw.Elapsed.TotalSeconds > 0
            ? Math.Round(vm.Summary.TotalRead / sw.Elapsed.TotalSeconds, 0)
            : vm.Summary.TotalRead;
        vm.PeakMemoryDeltaMb = Math.Round(Math.Max(0, memAfter - memBefore) / (1024.0 * 1024.0), 2);
        vm.CurrentStudentCount = await _studentReader.CountAsync();

        _logger.LogInformation(
            "CSV import '{FileName}' completed: Read={Read}, Imported={Imported}, ElapsedMs={ElapsedMs}, RowsPerSec={Rps}, MemDeltaMb={MemMb}",
            fileName, vm.Summary.TotalRead, vm.Summary.ImportedCount, vm.ElapsedMs, vm.RowsPerSecond, vm.PeakMemoryDeltaMb);
    }

    private static async Task WriteSampleCsvAsync(Stream output, int rowCount, CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(output, new UTF8Encoding(false), 8192, leaveOpen: true);
        await writer.WriteLineAsync("StudentId,FullName,Email,Gpa,DepartmentId,EnrollmentDate");

        for (int i = 1; i <= rowCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = $"SV2026{1000 + i:D4}";
            var last = SampleLastNames[i % SampleLastNames.Length];
            var first = SampleFirstNames[(i / 7) % SampleFirstNames.Length];
            var dept = SampleDepartments[i % SampleDepartments.Length];
            var gpa = (2.0 + ((i * 17) % 201) / 100.0).ToString("F2", CultureInfo.InvariantCulture);
            var line = $"{id},{last} {first} {i:D5},student{50000 + i}@sims.edu.vn,{gpa},{dept},2026-09-01";
            await writer.WriteLineAsync(line);
        }

        await writer.FlushAsync(cancellationToken);
    }
}
