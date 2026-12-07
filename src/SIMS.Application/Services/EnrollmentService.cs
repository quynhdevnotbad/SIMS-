// SIMS.Application/Services/EnrollmentService.cs
// Demonstrates OCP via Strategy pattern (IEnrollmentEligibilityRule)
// and SRP via Observer pattern (IEnrollmentEventPublisher).

using Microsoft.Extensions.Logging;
using SIMS.Application.DTOs;
using SIMS.Application.Interfaces;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Domain.Events;

namespace SIMS.Application.Services;

public class EnrollmentService : IEnrollmentService
{
    private readonly IStudentReader _studentReader;
    private readonly ICourseRepository _courseRepository;
    private readonly IEnrollmentRepository _enrollmentRepository;
    private readonly IEnumerable<IEnrollmentEligibilityRule> _rules;
    private readonly IEnrollmentEventPublisher _eventPublisher;
    private readonly ILogger<EnrollmentService> _logger;

    public EnrollmentService(
        IStudentReader studentReader,
        ICourseRepository courseRepository,
        IEnrollmentRepository enrollmentRepository,
        IEnumerable<IEnrollmentEligibilityRule> rules,
        IEnrollmentEventPublisher eventPublisher,
        ILogger<EnrollmentService> logger)
    {
        _studentReader = studentReader ?? throw new ArgumentNullException(nameof(studentReader));
        _courseRepository = courseRepository ?? throw new ArgumentNullException(nameof(courseRepository));
        _enrollmentRepository = enrollmentRepository ?? throw new ArgumentNullException(nameof(enrollmentRepository));
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _eventPublisher = eventPublisher ?? throw new ArgumentNullException(nameof(eventPublisher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ServiceResult<Enrollment>> EnrollStudentInCourseAsync(string studentId, string courseCode)
    {
        if (string.IsNullOrWhiteSpace(studentId) || string.IsNullOrWhiteSpace(courseCode))
            return ServiceResult<Enrollment>.Fail("Student ID and Course code are required.");

        var cleanStudentId = studentId.Trim().ToUpperInvariant();
        var cleanCourseCode = courseCode.Trim().ToUpperInvariant();

        // 1. Verify Student exists
        var student = await _studentReader.GetByIdAsync(cleanStudentId);
        if (student == null)
            return ServiceResult<Enrollment>.Fail($"Student '{cleanStudentId}' does not exist.");

        // 2. Verify Course exists
        var course = await _courseRepository.GetByCodeAsync(cleanCourseCode);
        if (course == null)
            return ServiceResult<Enrollment>.Fail($"Course '{cleanCourseCode}' does not exist.");

        // 3. Verify not already enrolled
        var existingEnrollment = await _enrollmentRepository.GetAsync(cleanStudentId, cleanCourseCode);
        if (existingEnrollment != null)
            return ServiceResult<Enrollment>.Fail($"Student '{cleanStudentId}' is already enrolled in course '{cleanCourseCode}'.");

        // 4. Strategy Pattern: Evaluate all eligibility rules
        foreach (var rule in _rules)
        {
            var evaluation = rule.Evaluate(student, course);
            if (!evaluation.IsEligible)
            {
                _logger.LogWarning("Enrollment rejected by rule '{RuleName}': {Reason}", rule.RuleName, evaluation.Reason);
                return ServiceResult<Enrollment>.Fail($"Enrollment rejected ({rule.RuleName}): {evaluation.Reason}");
            }
        }

        // 5. Update course capacity
        course.IncrementEnrollment();
        await _courseRepository.UpdateAsync(course);

        // 6. Create enrollment record
        var enrollment = new Enrollment(cleanStudentId, cleanCourseCode);
        var added = await _enrollmentRepository.AddAsync(enrollment);
        if (!added)
            return ServiceResult<Enrollment>.Fail("Failed to persist enrollment record.");

        _logger.LogInformation("Successfully enrolled student '{StudentId}' in '{CourseCode}'.", cleanStudentId, cleanCourseCode);

        // 7. Observer Pattern: Publish domain event to subscribers (Email, Audit, etc.)
        var enrolledEvent = new StudentEnrolledEvent(
            student.StudentId,
            student.FullName,
            student.Email,
            course.CourseCode,
            course.Title,
            DateTime.UtcNow);

        await _eventPublisher.PublishAsync(enrolledEvent);

        return ServiceResult<Enrollment>.Ok(enrollment);
    }

    public IAsyncEnumerable<Enrollment> GetStudentEnrollmentsStreamAsync(string studentId)
    {
        return _enrollmentRepository.GetByStudentStreamAsync(studentId.Trim().ToUpperInvariant());
    }

    public IAsyncEnumerable<Enrollment> GetCourseEnrollmentsStreamAsync(string courseCode)
    {
        return _enrollmentRepository.GetByCourseStreamAsync(courseCode.Trim().ToUpperInvariant());
    }
}
