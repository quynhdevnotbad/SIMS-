// SIMS.Tests.Unit/Services/EnrollmentServiceTests.cs
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SIMS.Application.Services;
using SIMS.Domain.Abstractions;
using SIMS.Domain.Entities;
using SIMS.Domain.Events;
using SIMS.Domain.ValueObjects;
using Xunit;

namespace SIMS.Tests.Unit.Services;

public class EnrollmentServiceTests
{
    private readonly Mock<IStudentReader> _mockStudentReader;
    private readonly Mock<ICourseRepository> _mockCourseRepo;
    private readonly Mock<IEnrollmentRepository> _mockEnrollmentRepo;
    private readonly Mock<IEnrollmentEventPublisher> _mockPublisher;
    private readonly Mock<ILogger<EnrollmentService>> _mockLogger;
    private readonly Mock<IEnrollmentEligibilityRule> _mockRule;
    private readonly EnrollmentService _sut;

    public EnrollmentServiceTests()
    {
        _mockStudentReader = new Mock<IStudentReader>();
        _mockCourseRepo = new Mock<ICourseRepository>();
        _mockEnrollmentRepo = new Mock<IEnrollmentRepository>();
        _mockPublisher = new Mock<IEnrollmentEventPublisher>();
        _mockLogger = new Mock<ILogger<EnrollmentService>>();
        _mockRule = new Mock<IEnrollmentEligibilityRule>();

        _sut = new EnrollmentService(
            _mockStudentReader.Object,
            _mockCourseRepo.Object,
            _mockEnrollmentRepo.Object,
            new[] { _mockRule.Object },
            _mockPublisher.Object,
            _mockLogger.Object);
    }

    [Fact]
    public async Task EnrollStudent_WhenEligible_SucceedsAndDispatchesDomainEvent()
    {
        // Arrange
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.85, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 30);

        _mockStudentReader.Setup(r => r.GetByIdAsync("SV2026001")).ReturnsAsync(student);
        _mockCourseRepo.Setup(r => r.GetByCodeAsync("PROG101")).ReturnsAsync(course);
        _mockEnrollmentRepo.Setup(r => r.GetAsync("SV2026001", "PROG101")).ReturnsAsync((Enrollment?)null);
        _mockRule.Setup(r => r.Evaluate(student, course)).Returns(RuleResult.Success());
        _mockCourseRepo.Setup(r => r.UpdateAsync(It.IsAny<Course>())).ReturnsAsync(true);
        _mockEnrollmentRepo.Setup(r => r.AddAsync(It.IsAny<Enrollment>())).ReturnsAsync(true);

        // Act
        var result = await _sut.EnrollStudentInCourseAsync("SV2026001", "PROG101");

        // Assert
        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data!.StudentId.Should().Be("SV2026001");
        result.Data.CourseCode.Should().Be("PROG101");

        course.CurrentEnrollment.Should().Be(1);
        _mockPublisher.Verify(p => p.PublishAsync(It.Is<StudentEnrolledEvent>(e => e.StudentId == "SV2026001" && e.CourseCode == "PROG101"), default), Times.Once);
    }

    [Fact]
    public async Task EnrollStudent_WhenStrategyRuleFails_RejectsAndNeverPublishes()
    {
        // Arrange
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.85, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("BUS201", "Business Management", 3, "DEP_BUSINESS", 30);

        _mockStudentReader.Setup(r => r.GetByIdAsync("SV2026001")).ReturnsAsync(student);
        _mockCourseRepo.Setup(r => r.GetByCodeAsync("BUS201")).ReturnsAsync(course);
        _mockEnrollmentRepo.Setup(r => r.GetAsync("SV2026001", "BUS201")).ReturnsAsync((Enrollment?)null);
        _mockRule.Setup(r => r.Evaluate(student, course)).Returns(RuleResult.Failed("Department mismatch"));

        // Act
        var result = await _sut.EnrollStudentInCourseAsync("SV2026001", "BUS201");

        // Assert
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Department mismatch");
        _mockEnrollmentRepo.Verify(r => r.AddAsync(It.IsAny<Enrollment>()), Times.Never);
        _mockPublisher.Verify(p => p.PublishAsync(It.IsAny<StudentEnrolledEvent>(), default), Times.Never);
    }

    [Fact]
    public async Task EnrollStudent_WhenAlreadyEnrolled_ReturnsFailure()
    {
        // Arrange
        var student = new Student("SV2026001", "Lê Mạnh Quỳnh", "quynh@btec.edu.vn", 3.85, "DEP_COMPUTING", DateTime.UtcNow);
        var course = new Course("PROG101", "Applied Programming", 4, "DEP_COMPUTING", 30);
        var existing = new Enrollment("SV2026001", "PROG101");

        _mockStudentReader.Setup(r => r.GetByIdAsync("SV2026001")).ReturnsAsync(student);
        _mockCourseRepo.Setup(r => r.GetByCodeAsync("PROG101")).ReturnsAsync(course);
        _mockEnrollmentRepo.Setup(r => r.GetAsync("SV2026001", "PROG101")).ReturnsAsync(existing);

        // Act
        var result = await _sut.EnrollStudentInCourseAsync("SV2026001", "PROG101");

        // Assert
        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("already enrolled");
    }
}
