// SIMS.Infrastructure/DependencyInjection.cs
// DIP: Wires Infrastructure persistence (CSV legacy OR EF Core SQLite/SqlServer), caching Decorator, and stream parsing.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SIMS.Application.Interfaces;
using SIMS.Application.Rules;
using SIMS.Domain.Abstractions;
using SIMS.Infrastructure.Caching;
using SIMS.Infrastructure.Csv;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Persistence;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Infrastructure.Rules;
using SIMS.Infrastructure.Services;

namespace SIMS.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Existing CSV-backed registration preserved for backward compatibility with unit tests and console workflows.
    /// </summary>
    public static IServiceCollection AddSimsInfrastructure(
        this IServiceCollection services,
        string dataDirectory)
    {
        if (!Directory.Exists(dataDirectory))
        {
            Directory.CreateDirectory(dataDirectory);
        }

        var studentsFile = Path.Combine(dataDirectory, "students.csv");
        var coursesFile = Path.Combine(dataDirectory, "courses.csv");
        var enrollmentsFile = Path.Combine(dataDirectory, "enrollments.csv");

        services.AddMemoryCache();
        services.AddSingleton<ICsvStreamParser, CsvStreamParser>();

        services.AddSingleton<CsvStudentRepository>(sp =>
            new CsvStudentRepository(studentsFile, sp.GetRequiredService<ILogger<CsvStudentRepository>>()));

        services.AddSingleton<IStudentReader>(sp =>
            new CachingStudentRepository(
                sp.GetRequiredService<CsvStudentRepository>(),
                sp.GetRequiredService<IMemoryCache>(),
                sp.GetRequiredService<ILogger<CachingStudentRepository>>()));

        services.AddSingleton<IStudentWriter>(sp => sp.GetRequiredService<CsvStudentRepository>());
        services.AddSingleton<IStudentRepository>(sp => sp.GetRequiredService<CsvStudentRepository>());

        services.AddSingleton<ICourseRepository>(sp =>
            new CsvCourseRepository(coursesFile, sp.GetRequiredService<ILogger<CsvCourseRepository>>()));
        services.AddSingleton<ICourseReader>(sp => sp.GetRequiredService<ICourseRepository>());
        services.AddSingleton<ICourseWriter>(sp => sp.GetRequiredService<ICourseRepository>());

        services.AddSingleton<IEnrollmentRepository>(sp =>
            new CsvEnrollmentRepository(enrollmentsFile, sp.GetRequiredService<ILogger<CsvEnrollmentRepository>>()));
        services.AddSingleton<IEnrollmentReader>(sp => sp.GetRequiredService<IEnrollmentRepository>());
        services.AddSingleton<IEnrollmentWriter>(sp => sp.GetRequiredService<IEnrollmentRepository>());

        return services;
    }

    /// <summary>
    /// EF Core Database-backed registration selecting provider via configuration key "Database:Provider" ("Sqlite" | "SqlServer").
    /// Wraps EfStudentRepository with CachingStudentRepository (GoF Decorator) and wires batched streaming CSV import.
    /// </summary>
    public static IServiceCollection AddSimsDatabaseInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string? defaultDataDirectory = null)
    {
        var provider = configuration["Database:Provider"]?.Trim() ?? "Sqlite";

        services.AddMemoryCache();
        services.AddSingleton<ICsvStreamParser, CsvStreamParser>();

        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            var sqlServerConn = configuration.GetConnectionString("SqlServer")
                ?? "Server=(localdb)\\mssqllocaldb;Database=SIMS_Unit20;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

            services.AddDbContext<SimsDbContext>(options => options.UseSqlServer(sqlServerConn));
        }
        else
        {
            var sqliteConn = configuration.GetConnectionString("Sqlite");
            if (string.IsNullOrWhiteSpace(sqliteConn))
            {
                var dataDir = defaultDataDirectory ?? Path.Combine(Directory.GetCurrentDirectory(), "data");
                if (!Directory.Exists(dataDir))
                {
                    Directory.CreateDirectory(dataDir);
                }
                var dbPath = Path.Combine(dataDir, "sims.db");
                sqliteConn = $"Data Source={dbPath}";
            }
            else
            {
                // Ensure parent folder exists if Data Source points to a file path
                var prefix = "Data Source=";
                var idx = sqliteConn.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var ds = sqliteConn[(idx + prefix.Length)..].Split(';')[0].Trim();
                    if (!ds.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
                    {
                        var baseFolder = defaultDataDirectory ?? Directory.GetCurrentDirectory();
                        // Avoid duplicating "data/data/..." when defaultDataDirectory already ends with "data"
                        var cleanDs = ds.Replace('\\', '/');
                        if (baseFolder.EndsWith("data", StringComparison.OrdinalIgnoreCase) &&
                            cleanDs.StartsWith("data/", StringComparison.OrdinalIgnoreCase))
                        {
                            cleanDs = cleanDs["data/".Length..];
                        }
                        var fullPath = Path.IsPathRooted(cleanDs)
                            ? cleanDs
                            : Path.GetFullPath(Path.Combine(baseFolder, cleanDs));
                        var dir = Path.GetDirectoryName(fullPath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }
                        sqliteConn = $"Data Source={fullPath}";
                    }
                }
            }

            services.AddDbContext<SimsDbContext>(options => options.UseSqlite(sqliteConn));
        }

        // EF Core Repositories
        services.AddScoped<EfStudentRepository>();

        // GoF Decorator Pattern: CachingStudentRepository wraps EfStudentRepository transparently as IStudentReader
        services.AddScoped<IStudentReader>(sp =>
            new CachingStudentRepository(
                sp.GetRequiredService<EfStudentRepository>(),
                sp.GetRequiredService<IMemoryCache>(),
                sp.GetRequiredService<ILogger<CachingStudentRepository>>()));

        services.AddScoped<IStudentWriter>(sp => sp.GetRequiredService<EfStudentRepository>());
        services.AddScoped<IStudentRepository>(sp => sp.GetRequiredService<EfStudentRepository>());

        services.AddScoped<ICourseRepository, EfCourseRepository>();
        services.AddScoped<ICourseReader>(sp => sp.GetRequiredService<ICourseRepository>());
        services.AddScoped<ICourseWriter>(sp => sp.GetRequiredService<ICourseRepository>());

        services.AddScoped<IEnrollmentRepository, EfEnrollmentRepository>();
        services.AddScoped<IEnrollmentReader>(sp => sp.GetRequiredService<IEnrollmentRepository>());
        services.AddScoped<IEnrollmentWriter>(sp => sp.GetRequiredService<IEnrollmentRepository>());

        // Observer Subscribers persisting enrollment events into AuditLogs & EmailOutbox
        services.AddSingleton<IEnrollmentEventSubscriber, DbAuditLogSubscriber>();
        services.AddSingleton<IEnrollmentEventSubscriber, DbEnrollmentEmailSubscriber>();

        // Email delivery (MailKit SMTP + Dev file fallback + Outbox queue)
        services.Configure<EmailOptions>(opt =>
        {
            var section = configuration.GetSection(EmailOptions.SectionName);
            opt.Host = section["Host"] ?? opt.Host;
            if (int.TryParse(section["Port"], out var port)) opt.Port = port;
            if (bool.TryParse(section["UseStartTls"], out var tls)) opt.UseStartTls = tls;
            opt.Username = (section["Username"] ?? opt.Username).Trim();
            opt.Password = (section["Password"] ?? opt.Password).Replace(" ", string.Empty).Trim();
            opt.FromAddress = (section["FromAddress"] ?? opt.FromAddress).Trim();
            opt.FromName = section["FromName"] ?? opt.FromName;
            opt.PublicBaseUrl = section["PublicBaseUrl"] ?? opt.PublicBaseUrl;
            if (int.TryParse(section["BatchSize"], out var batchSize)) opt.BatchSize = batchSize;
            if (int.TryParse(section["DelayBetweenEmailsMs"], out var delayMs)) opt.DelayBetweenEmailsMs = delayMs;
            if (int.TryParse(section["PollIntervalSeconds"], out var pollSec)) opt.PollIntervalSeconds = pollSec;
            if (bool.TryParse(section["EnableBackgroundWorker"], out var enableWorker)) opt.EnableBackgroundWorker = enableWorker;
            opt.DevOutputDirectory = section["DevOutputDirectory"] ?? opt.DevOutputDirectory;
        });
        services.AddSingleton<DevelopmentFileEmailSender>();
        services.AddSingleton<IEmailSender, MailKitSmtpEmailSender>();
        services.AddScoped<IEmailOutboxService, EmailOutboxService>();

        // Infrastructure query & workflow services (keeps Controllers free of direct DbContext access)
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<ITeacherService, TeacherService>();
        services.AddScoped<IEnrollmentDropService, EnrollmentDropService>();
        services.AddScoped<IGradeService, GradeService>();
        services.AddScoped<IStudentQueryService, StudentQueryService>();
        services.AddScoped<IDepartmentService, DepartmentService>();
        services.AddScoped<IAdminProvisioningService, AdminProvisioningService>();
        services.AddScoped<IAnnouncementService, AnnouncementService>();
        services.AddScoped<IRegistrationPeriodService, RegistrationPeriodService>();
        services.AddScoped<IAdminEnrollmentOverrideService, AdminEnrollmentOverrideService>();

        return services;
    }

    /// <summary>
    /// Overrides ICsvImportService with the EF Core batched streaming implementation and swaps
    /// DepartmentEligibilityRule with the DB-backed rule (call AFTER AddSimsApplication).
    /// </summary>
    public static IServiceCollection AddSimsBatchedCsvImport(this IServiceCollection services)
    {
        services.AddScoped<ICsvImportService, EfBatchCsvImportService>();

        // Replace static DepartmentEligibilityRule with DB-backed DatabaseDepartmentEligibilityRule (OCP/DIP)
        var staticDeptRule = services.FirstOrDefault(
            d => d.ServiceType == typeof(IEnrollmentEligibilityRule) &&
                 d.ImplementationType == typeof(DepartmentEligibilityRule));
        if (staticDeptRule != null)
        {
            services.Remove(staticDeptRule);
        }
        services.AddScoped<IEnrollmentEligibilityRule, DatabaseDepartmentEligibilityRule>();

        return services;
    }
}
