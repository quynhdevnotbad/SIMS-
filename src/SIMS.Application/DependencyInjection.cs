// SIMS.Application/DependencyInjection.cs
using Microsoft.Extensions.DependencyInjection;
using SIMS.Application.DTOs;
using SIMS.Application.Events;
using SIMS.Application.Factories;
using SIMS.Application.Interfaces;
using SIMS.Application.Rules;
using SIMS.Application.Services;
using SIMS.Application.Validators;
using SIMS.Domain.Abstractions;

namespace SIMS.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddSimsApplication(this IServiceCollection services)
    {
        // Validators
        services.AddSingleton<IValidator<StudentDto>, StudentDtoValidator>();
        services.AddSingleton<IValidator<CourseDto>, CourseDtoValidator>();

        // GoF Factory Method
        services.AddSingleton<IPersonFactory, PersonFactory>();

        // GoF Strategy Pattern Rules (Open/Closed Principle)
        services.AddSingleton<IEnrollmentEligibilityRule, DepartmentEligibilityRule>();
        services.AddSingleton<IEnrollmentEligibilityRule, CourseCapacityRule>();
        services.AddSingleton<IEnrollmentEligibilityRule, GpaEligibilityRule>();

        // GoF Observer Pattern Subscribers and Publisher
        services.AddSingleton<IEnrollmentEventSubscriber, EnrollmentEmailSubscriber>();
        services.AddSingleton<IEnrollmentEventSubscriber, EnrollmentAuditLogSubscriber>();
        services.AddSingleton<IEnrollmentEventPublisher, ChannelEnrollmentEventPublisher>();

        // Application Services (SRP & DIP)
        services.AddScoped<IStudentService, StudentService>();
        services.AddScoped<ICourseService, CourseService>();
        services.AddScoped<IEnrollmentService, EnrollmentService>();
        services.AddScoped<ICsvImportService, CsvImportService>();

        return services;
    }
}
