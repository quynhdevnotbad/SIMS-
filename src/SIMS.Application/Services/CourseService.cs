// SIMS.Application/Services/CourseService.cs
using Microsoft.Extensions.Logging;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Application.Validators;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;

namespace SIMS.Application.Services;

public class CourseService : ICourseService
{
    private readonly ICourseRepository _repository;
    private readonly IValidator<CourseDto> _validator;
    private readonly ILogger<CourseService> _logger;

    public CourseService(
        ICourseRepository repository,
        IValidator<CourseDto> validator,
        ILogger<CourseService> logger)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ServiceResult<Course>> CreateCourseAsync(CourseDto dto)
    {
        var validation = await _validator.ValidateAsync(dto);
        if (!validation.IsValid)
        {
            _logger.LogWarning("Course validation failed: {Errors}", string.Join(", ", validation.Errors));
            return ServiceResult<Course>.Fail(validation.Errors);
        }

        var existing = await _repository.GetByCodeAsync(dto.CourseCode);
        if (existing != null)
        {
            return ServiceResult<Course>.Fail($"Course code '{dto.CourseCode}' already exists.");
        }

        var course = new Course(
            dto.CourseCode,
            dto.Title,
            dto.Credits,
            dto.DepartmentId,
            dto.MaxCapacity);

        var saved = await _repository.AddAsync(course);
        if (!saved)
            return ServiceResult<Course>.Fail("Failed to persist course to repository.");

        _logger.LogInformation("Successfully created course {CourseCode}: {Title}", course.CourseCode, course.Title);
        return ServiceResult<Course>.Ok(course);
    }

    public async Task<ServiceResult<Course>> GetCourseByCodeAsync(string courseCode)
    {
        if (string.IsNullOrWhiteSpace(courseCode))
            return ServiceResult<Course>.Fail("Course code cannot be empty.");

        var course = await _repository.GetByCodeAsync(courseCode.Trim().ToUpperInvariant());
        if (course == null)
            return ServiceResult<Course>.Fail($"Course with code '{courseCode}' was not found.");

        return ServiceResult<Course>.Ok(course);
    }

    public IAsyncEnumerable<Course> GetAllCoursesStreamAsync()
    {
        return _repository.GetAllStreamAsync();
    }
}
