// SIMS.Application/Interfaces/ServiceInterfaces.cs
using SIMS.Application.DTOs;
using SIMS.Domain.Entities;

namespace SIMS.Application.Interfaces;

public interface IStudentService
{
    Task<ServiceResult<Student>> RegisterStudentAsync(StudentDto dto);
    Task<ServiceResult<Student>> GetStudentByIdAsync(string studentId);
    IAsyncEnumerable<Student> GetAllStudentsStreamAsync();
    Task<ServiceResult<bool>> UpdateStudentProfileAsync(string studentId, string fullName, string email);
    Task<ServiceResult<bool>> UpdateStudentGpaAsync(string studentId, double newGpa);
    Task<ServiceResult<bool>> DeleteStudentAsync(string studentId);
}

public interface ICourseService
{
    Task<ServiceResult<Course>> CreateCourseAsync(CourseDto dto);
    Task<ServiceResult<Course>> GetCourseByCodeAsync(string courseCode);
    IAsyncEnumerable<Course> GetAllCoursesStreamAsync();
}

public interface IEnrollmentService
{
    Task<ServiceResult<Enrollment>> EnrollStudentInCourseAsync(string studentId, string courseCode);
    IAsyncEnumerable<Enrollment> GetStudentEnrollmentsStreamAsync(string studentId);
    IAsyncEnumerable<Enrollment> GetCourseEnrollmentsStreamAsync(string courseCode);
}

public interface ICsvImportService
{
    Task<CsvImportSummaryDto> ImportStudentsFromCsvAsync(Stream csvStream, CancellationToken cancellationToken = default);
}
