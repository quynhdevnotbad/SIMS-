// SIMS.Infrastructure/Services/IGradeService.cs
namespace SIMS.Infrastructure.Services;

public record GradeRecordDto(
    int Id,
    string StudentId,
    string StudentName,
    string CourseCode,
    string CourseTitle,
    int Credits,
    double NumericScore,
    string LetterGrade,
    double GradePoints,
    string Semester,
    string? UpdatedByTeacherId,
    string? Remarks,
    DateTime UpdatedAtUtc);

public record StudentTranscriptDto(
    string StudentId,
    string FullName,
    string Email,
    string DepartmentId,
    double RecordedGpa,
    double CalculatedGpa,
    int TotalCredits,
    List<GradeRecordDto> Grades);

public record GradeUpsertRequest(
    string StudentId,
    string CourseCode,
    string Semester,
    double NumericScore,
    string? Remarks,
    string? ActorTeacherId,
    bool IsAdmin);

public record GradeUpsertResult(
    bool Success,
    bool Forbidden,
    string Message,
    GradeRecordDto? Grade = null);

public interface IGradeService
{
    Task<GradeUpsertResult> UpsertGradeAsync(GradeUpsertRequest request);
    Task<StudentTranscriptDto?> GetTranscriptAsync(string studentId);
    Task<List<GradeRecordDto>> GetGradesForCourseAsync(string courseCode);
    Task<List<GradeRecordDto>> GetAllGradesAsync(string? semester = null, string? courseCode = null);
    Task<List<string>> GetSemestersAsync();
    Task WriteGradesCsvAsync(Stream output, string? semester = null, string? courseCode = null, CancellationToken cancellationToken = default);
}
