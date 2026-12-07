// SIMS.Infrastructure/Services/ITeacherService.cs
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public record TeacherCourseEnrollmentDto(
    string StudentId,
    string StudentName,
    string StudentEmail,
    string DepartmentId,
    double Gpa,
    string CourseCode,
    string CourseTitle,
    DateTime EnrolledAt);

public interface ITeacherService
{
    Task<List<TeacherRecord>> GetAllAsync();
    Task<TeacherRecord?> GetByTeacherIdAsync(string teacherId);
    Task<int> CountAsync();
    Task<(bool Success, string? Error, TeacherRecord? Teacher)> CreateAsync(
        string? teacherId,
        string fullName,
        string email,
        string departmentId);
    Task<(bool Success, string? Error)> UpdateAsync(
        string teacherId,
        string fullName,
        string email,
        string departmentId);
    Task<(bool Success, string? Error)> DeleteAsync(string teacherId);

    Task<List<CourseRecord>> GetCoursesByTeacherAsync(string teacherId);
    Task<Dictionary<string, TeacherRecord>> GetCourseTeacherMapAsync();
    Task<bool> AssignTeacherToCourseAsync(string courseCode, string? teacherId);
    Task<bool> TeachesCourseAsync(string teacherId, string courseCode);

    Task<List<TeacherCourseEnrollmentDto>> GetEnrolledStudentsForTeacherAsync(string teacherId, string? courseCodeFilter = null);
    Task<List<TeacherCourseEnrollmentDto>> GetEnrolledStudentsForCourseAsync(string courseCode);
    Task<bool> IsStudentEnrolledWithTeacherAsync(string teacherId, string studentId);
    Task WriteCourseRosterCsvAsync(Stream output, string courseCode, CancellationToken cancellationToken = default);
}
