// SIMS.Application/Services/StudentService.cs
// Demonstrates SRP, DIP, and ISP: Coordinates student registration and retrieval.

using Microsoft.Extensions.Logging;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Application.Validators;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Application.Services;

public class StudentService : IStudentService
{
    private readonly IStudentReader _studentReader;
    private readonly IStudentWriter _studentWriter;
    private readonly IValidator<StudentDto> _validator;
    private readonly ILogger<StudentService> _logger;

    public StudentService(
        IStudentReader studentReader,
        IStudentWriter studentWriter,
        IValidator<StudentDto> validator,
        ILogger<StudentService> logger)
    {
        _studentReader = studentReader ?? throw new ArgumentNullException(nameof(studentReader));
        _studentWriter = studentWriter ?? throw new ArgumentNullException(nameof(studentWriter));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ServiceResult<Student>> RegisterStudentAsync(StudentDto dto)
    {
        var validation = await _validator.ValidateAsync(dto);
        if (!validation.IsValid)
        {
            _logger.LogWarning("Student registration validation failed: {Errors}", string.Join(", ", validation.Errors));
            return ServiceResult<Student>.Fail(validation.Errors);
        }

        var existing = await _studentReader.GetByIdAsync(dto.StudentId);
        if (existing != null)
        {
            _logger.LogWarning("Registration rejected: Student ID '{StudentId}' already exists.", dto.StudentId);
            return ServiceResult<Student>.Fail($"Student with ID '{dto.StudentId}' already exists.");
        }

        var student = new Student(
            dto.StudentId,
            dto.FullName,
            dto.Email,
            dto.Gpa,
            dto.DepartmentId,
            dto.EnrollmentDate ?? DateTime.UtcNow);

        var saved = await _studentWriter.AddAsync(student);
        if (!saved)
        {
            return ServiceResult<Student>.Fail("Failed to persist student record to repository.");
        }

        _logger.LogInformation("Successfully registered student {StudentId} ({FullName}).", student.StudentId, student.FullName);
        return ServiceResult<Student>.Ok(student);
    }

    public async Task<ServiceResult<Student>> GetStudentByIdAsync(string studentId)
    {
        if (string.IsNullOrWhiteSpace(studentId))
            return ServiceResult<Student>.Fail("Student ID cannot be empty.");

        var student = await _studentReader.GetByIdAsync(studentId.Trim().ToUpperInvariant());
        if (student == null)
            return ServiceResult<Student>.Fail($"Student with ID '{studentId}' was not found.");

        return ServiceResult<Student>.Ok(student);
    }

    public IAsyncEnumerable<Student> GetAllStudentsStreamAsync()
    {
        return _studentReader.GetAllStreamAsync();
    }

    public async Task<ServiceResult<bool>> UpdateStudentProfileAsync(string studentId, string fullName, string email)
    {
        var student = await _studentReader.GetByIdAsync(studentId);
        if (student == null)
            return ServiceResult<bool>.Fail($"Student '{studentId}' not found.");

        try
        {
            student.UpdateProfile(fullName, email);
            var updated = await _studentWriter.UpdateAsync(student);
            return updated ? ServiceResult<bool>.Ok(true) : ServiceResult<bool>.Fail("Failed to update student.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update profile for student {StudentId}", studentId);
            return ServiceResult<bool>.Fail(ex.Message);
        }
    }

    public async Task<ServiceResult<bool>> UpdateStudentGpaAsync(string studentId, double newGpa)
    {
        var student = await _studentReader.GetByIdAsync(studentId);
        if (student == null)
            return ServiceResult<bool>.Fail($"Student '{studentId}' not found.");

        try
        {
            student.UpdateGpa(newGpa);
            var updated = await _studentWriter.UpdateAsync(student);
            return updated ? ServiceResult<bool>.Ok(true) : ServiceResult<bool>.Fail("Failed to update GPA.");
        }
        catch (Exception ex)
        {
            return ServiceResult<bool>.Fail(ex.Message);
        }
    }

    public async Task<ServiceResult<bool>> DeleteStudentAsync(string studentId)
    {
        var existing = await _studentReader.GetByIdAsync(studentId);
        if (existing == null)
            return ServiceResult<bool>.Fail($"Student '{studentId}' not found.");

        var deleted = await _studentWriter.DeleteAsync(studentId);
        return deleted ? ServiceResult<bool>.Ok(true) : ServiceResult<bool>.Fail("Failed to delete student.");
    }
}
