// SIMS.Infrastructure/Services/IStudentQueryService.cs
using SIMS.Domain.Entities;

namespace SIMS.Infrastructure.Services;

public record StudentReferenceCounts(int EnrollmentCount, int GradeCount);

public interface IStudentQueryService
{
    Task<PagedResult<Student>> GetPagedAsync(
        string? search,
        string? department,
        string? sortBy,
        string? sortDir,
        int page,
        int pageSize);

    Task<List<string>> GetDepartmentsInUseAsync();

    Task<Dictionary<string, int>> GetCountByDepartmentAsync();

    Task<Dictionary<string, StudentReferenceCounts>> GetReferenceCountsByStudentsAsync(IEnumerable<string> studentIds);

    Task<StudentReferenceCounts> GetReferenceCountsAsync(string studentId);

    Task WriteStudentsCsvAsync(
        Stream output,
        string? search,
        string? department,
        CancellationToken cancellationToken = default);
}
