// SIMS.Infrastructure/Services/IDepartmentService.cs
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public record DepartmentSummaryDto(
    string DepartmentId,
    string Name,
    string? Description,
    int StudentCount,
    int CourseCount,
    int TeacherCount);

public interface IDepartmentService
{
    Task<List<DepartmentRecord>> GetAllAsync();
    Task<List<DepartmentSummaryDto>> GetAllSummariesAsync();
    Task<DepartmentRecord?> GetByIdAsync(string departmentId);
    Task<bool> ExistsAsync(string departmentId);
    Task<(bool Success, string Message)> CreateAsync(string departmentId, string name, string? description);
    Task<(bool Success, string Message)> UpdateAsync(string departmentId, string name, string? description);
    Task<(bool Success, string Message)> DeleteAsync(string departmentId);
}
