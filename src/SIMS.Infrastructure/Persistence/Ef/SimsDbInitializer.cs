// SIMS.Infrastructure/Persistence/Ef/SimsDbInitializer.cs
// Applies EF Core Migrations (SQLite) / EnsureCreated (SQL Server) and seeds fictional demo records, roles, and accounts.

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SIMS.Infrastructure.Grading;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Services;

namespace SIMS.Infrastructure.Persistence.Ef;

public static class SimsDbInitializer
{
    public const string DemoAdminEmail = "admin@sims.local";
    public const string DemoAdminPassword = "Admin@123";

    public const string DemoTeacherEmail = "teacher@sims.local";
    public const string DemoTeacherPassword = "Teacher@123";

    public const string DemoStudentEmail = "student@sims.local";
    public const string DemoStudentPassword = "Student@123";

    public static async Task InitializeAsync(
        IServiceProvider serviceProvider,
        ILogger? logger = null,
        bool seedData = true)
    {
        var db = serviceProvider.GetRequiredService<SimsDbContext>();

        // Apply EF Core migrations on SQLite when migrations exist; EnsureCreated handles SQL Server switch seamlessly
        if (db.Database.IsSqlite() && db.Database.GetMigrations().Any())
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        // Always ensure the 3 ASP.NET Core Identity roles exist
        var roleManager = serviceProvider.GetService<RoleManager<IdentityRole>>();
        if (roleManager != null)
        {
            foreach (var roleName in SimsRoles.All)
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    await roleManager.CreateAsync(new IdentityRole(roleName));
                }
            }
        }

        if (!await db.Departments.AnyAsync())
        {
            var depts = new List<DepartmentRecord>
            {
                new() { DepartmentId = "DEP-CS", Name = "Computer Science", Description = "Software engineering, algorithms, and distributed systems.", CreatedAtUtc = DateTime.UtcNow },
                new() { DepartmentId = "DEP-BUS", Name = "Business Administration", Description = "Corporate strategy, finance, and enterprise operations.", CreatedAtUtc = DateTime.UtcNow },
                new() { DepartmentId = "DEP-DES", Name = "Digital Design", Description = "Human-computer interaction, typography, and visual systems.", CreatedAtUtc = DateTime.UtcNow }
            };
            await db.Departments.AddRangeAsync(depts);
            await db.SaveChangesAsync();
            logger?.LogInformation("Seeded {Count} default departments.", depts.Count);
        }

        if (!seedData)
            return;

        if (!await db.Teachers.AnyAsync())
        {
            var teachers = new List<TeacherRecord>
            {
                new()
                {
                    TeacherId = "TCH-001",
                    FullName = "Trần Quang Minh",
                    Email = DemoTeacherEmail,
                    DepartmentId = "DEP-CS",
                    HireDate = new DateTime(2022, 8, 15, 0, 0, 0, DateTimeKind.Utc)
                },
                new()
                {
                    TeacherId = "TCH-002",
                    FullName = "ThS. Nguyễn Lan Anh",
                    Email = "teacher.bus@sims.local",
                    DepartmentId = "DEP-BUS",
                    HireDate = new DateTime(2023, 2, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            };

            await db.Teachers.AddRangeAsync(teachers);
            await db.SaveChangesAsync();
            logger?.LogInformation("Seeded {Count} sample teachers into database.", teachers.Count);
        }

        if (!await db.Students.AnyAsync())
        {
            // Seeded GPAs for students with initial GradeRecords (SV2026001: PROG101=92.0 -> 4.00; SV2026003: BUS201=82.0 -> 3.30)
            // are derived via GradeScale so Dashboard, Roster, Enrollments, and Transcript display identical values.
            var sv1InitialGpa = GradeScale.Evaluate(92.0).GradePoints;
            var sv3InitialGpa = GradeScale.Evaluate(82.0).GradePoints;

            var students = new List<StudentRecord>
            {
                new()
                {
                    StudentId = "SV2026001",
                    FullName = "Nguyễn Minh Khôi",
                    Email = DemoStudentEmail,
                    Gpa = sv1InitialGpa,
                    DepartmentId = "DEP-CS",
                    EnrollmentDate = new DateTime(2025, 9, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new()
                {
                    StudentId = "SV2026002",
                    FullName = "Nguyễn Văn An",
                    Email = "an.nv@sims.local",
                    Gpa = 3.45,
                    DepartmentId = "DEP-CS",
                    EnrollmentDate = new DateTime(2025, 9, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new()
                {
                    StudentId = "SV2026003",
                    FullName = "Trần Thị Mai",
                    Email = "mai.tt@sims.local",
                    Gpa = sv3InitialGpa,
                    DepartmentId = "DEP-BUS",
                    EnrollmentDate = new DateTime(2025, 9, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new()
                {
                    StudentId = "SV2026004",
                    FullName = "Phạm Hoàng Long",
                    Email = "long.ph@sims.local",
                    Gpa = 3.60,
                    DepartmentId = "DEP-CS",
                    EnrollmentDate = new DateTime(2025, 9, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new()
                {
                    StudentId = "SV2026005",
                    FullName = "Vũ Minh Đức",
                    Email = "duc.vm@sims.local",
                    Gpa = 1.65,
                    DepartmentId = "DEP-CS",
                    EnrollmentDate = new DateTime(2025, 9, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            };

            await db.Students.AddRangeAsync(students);
            await db.SaveChangesAsync();
            logger?.LogInformation("Seeded {Count} sample students into database.", students.Count);
        }

        if (!await db.Courses.AnyAsync())
        {
            var courses = new List<CourseRecord>
            {
                new()
                {
                    CourseCode = "PROG101",
                    Title = "Applied Programming & Design Principles",
                    Credits = 4,
                    DepartmentId = "DEP-CS",
                    MaxCapacity = 2,
                    CurrentEnrollment = 1,
                    TeacherId = "TCH-001"
                },
                new()
                {
                    CourseCode = "ARCH202",
                    Title = "Software Architecture & Clean Design",
                    Credits = 4,
                    DepartmentId = "DEP-CS",
                    MaxCapacity = 30,
                    CurrentEnrollment = 0,
                    TeacherId = "TCH-001"
                },
                new()
                {
                    CourseCode = "BUS201",
                    Title = "Business Strategy & Financial Analysis",
                    Credits = 3,
                    DepartmentId = "DEP-BUS",
                    MaxCapacity = 25,
                    CurrentEnrollment = 1,
                    TeacherId = "TCH-002"
                }
            };

            await db.Courses.AddRangeAsync(courses);
            await db.SaveChangesAsync();

            if (!await db.Enrollments.AnyAsync())
            {
                var now = DateTime.UtcNow;
                db.Enrollments.AddRange(
                    new EnrollmentRecord
                    {
                        StudentId = "SV2026001",
                        CourseCode = "PROG101",
                        EnrolledAt = now,
                        Status = "Enrolled"
                    },
                    new EnrollmentRecord
                    {
                        StudentId = "SV2026003",
                        CourseCode = "BUS201",
                        EnrolledAt = now,
                        Status = "Enrolled"
                    });

                var eval1 = GradeScale.Evaluate(92.0);
                var eval2 = GradeScale.Evaluate(82.0);
                db.GradeRecords.AddRange(
                    new GradeRecord
                    {
                        StudentId = "SV2026001",
                        CourseCode = "PROG101",
                        NumericScore = 92.0,
                        LetterGrade = eval1.LetterGrade,
                        GradePoints = eval1.GradePoints,
                        Semester = "2026-S1",
                        UpdatedByTeacherId = "TCH-001",
                        Remarks = "Strong SOLID architecture and automated test suite.",
                        UpdatedAtUtc = now
                    },
                    new GradeRecord
                    {
                        StudentId = "SV2026003",
                        CourseCode = "BUS201",
                        NumericScore = 82.0,
                        LetterGrade = eval2.LetterGrade,
                        GradePoints = eval2.GradePoints,
                        Semester = "2026-S1",
                        UpdatedByTeacherId = "TCH-002",
                        Remarks = "Well-structured case analysis.",
                        UpdatedAtUtc = now
                    });

                db.AuditLogs.Add(new AuditLogRecord
                {
                    Timestamp = now,
                    EventType = "CourseEnrollment",
                    StudentId = "SV2026001",
                    StudentName = "Nguyễn Minh Khôi",
                    CourseCode = "PROG101",
                    CourseTitle = "Applied Programming & Design Principles",
                    Details = "Đăng ký khóa học PROG101 cho sinh viên SV2026001 (đủ điều kiện học vụ)."
                });
                await db.SaveChangesAsync();
            }

            logger?.LogInformation("Seeded {Count} sample courses and grades into database.", courses.Count);
        }

        if (!await db.RegistrationPeriods.AnyAsync())
        {
            var clock = serviceProvider.GetService<IClock>() ?? new SystemClock();
            var vnToday = clock.VietnamToday;
            var nowUtc = clock.UtcNow;

            db.RegistrationPeriods.AddRange(
                new RegistrationPeriodRecord
                {
                    Name = "Đăng ký khóa học đợt 1",
                    StartDate = vnToday.AddDays(-7),
                    EndDate = vnToday.AddDays(30),
                    IsEnabled = true,
                    DepartmentId = null,
                    CreatedAtUtc = nowUtc,
                    UpdatedAtUtc = nowUtc
                },
                new RegistrationPeriodRecord
                {
                    Name = "Đăng ký khóa học đợt 2",
                    StartDate = vnToday.AddDays(-37),
                    EndDate = vnToday.AddDays(-7),
                    IsEnabled = true,
                    DepartmentId = null,
                    CreatedAtUtc = nowUtc.AddDays(-37),
                    UpdatedAtUtc = nowUtc.AddDays(-7)
                });
            await db.SaveChangesAsync();
            logger?.LogInformation("Seeded 2 default registration periods (1 open, 1 closed).");
        }

        // Idempotent cleanup for existing local databases (legacy demo names and seasonal period labels)
        await CleanupLegacySeedArtifactsAsync(db, logger);

        var userManager = serviceProvider.GetService<UserManager<ApplicationUser>>();
        if (userManager != null)
        {
            await EnsureUserAsync(
                userManager,
                email: DemoAdminEmail,
                password: DemoAdminPassword,
                fullName: "System Administrator",
                role: SimsRoles.Admin,
                linkedStudentId: null,
                linkedTeacherId: null,
                logger: logger);

            await EnsureUserAsync(
                userManager,
                email: DemoTeacherEmail,
                password: DemoTeacherPassword,
                fullName: "Trần Quang Minh",
                role: SimsRoles.Teacher,
                linkedStudentId: null,
                linkedTeacherId: "TCH-001",
                logger: logger);

            await EnsureUserAsync(
                userManager,
                email: DemoStudentEmail,
                password: DemoStudentPassword,
                fullName: "Nguyễn Minh Khôi",
                role: SimsRoles.Student,
                linkedStudentId: "SV2026001",
                linkedTeacherId: null,
                logger: logger);

            await BackfillUserFullNamesAsync(db, userManager, logger);
        }
    }

    private static async Task CleanupLegacySeedArtifactsAsync(SimsDbContext db, ILogger? logger)
    {
        var changed = false;

        var legacyDemoStudents = await db.Students
            .Where(s => s.FullName.Contains("Low GPA Demo") || s.FullName.Contains("(Demo)"))
            .ToListAsync();
        foreach (var s in legacyDemoStudents)
        {
            s.FullName = "Vũ Minh Đức";
            changed = true;
        }

        var legacyPeriods = await db.RegistrationPeriods
            .Where(p => p.Name == "Đăng ký học kỳ mùa xuân 2026" || p.Name == "Đăng ký học kỳ mùa thu 2025")
            .ToListAsync();
        foreach (var p in legacyPeriods)
        {
            if (p.Name == "Đăng ký học kỳ mùa xuân 2026")
            {
                p.Name = "Đăng ký khóa học đợt 1";
                changed = true;
            }
            else if (p.Name == "Đăng ký học kỳ mùa thu 2025")
            {
                p.Name = "Đăng ký khóa học đợt 2";
                changed = true;
            }
        }

        // Synchronize seeded SV2026001 GPA with its sole PROG101 grade (92.0 -> 4.00) on existing local databases
        var sv1 = await db.Students.FirstOrDefaultAsync(s => s.StudentId == "SV2026001");
        if (sv1 != null && Math.Abs(sv1.Gpa - 3.85) < 0.001)
        {
            var sv1Grades = await db.GradeRecords
                .AsNoTracking()
                .Where(g => g.StudentId == "SV2026001")
                .Join(db.Courses.AsNoTracking(), g => g.CourseCode, c => c.CourseCode, (g, c) => new { g.GradePoints, c.Credits })
                .ToListAsync();
            if (sv1Grades.Count > 0)
            {
                var calculatedGpa = GradeScale.CalculateWeightedGpa(sv1Grades.Select(x => (x.GradePoints, x.Credits)));
                if (Math.Abs(sv1.Gpa - calculatedGpa) > 0.001)
                {
                    sv1.Gpa = calculatedGpa;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync();
            logger?.LogInformation("Cleaned up legacy seed labels on existing database.");
        }
    }

    private static async Task EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string password,
        string fullName,
        string role,
        string? linkedStudentId,
        string? linkedTeacherId,
        ILogger? logger)
    {
        var existing = await userManager.FindByEmailAsync(email);
        if (existing != null)
        {
            var changed = false;
            if (UserDisplayHelper.IsRolePlaceholder(existing.FullName))
            {
                existing.FullName = fullName;
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(existing.LinkedStudentId) && !string.IsNullOrWhiteSpace(linkedStudentId))
            {
                existing.LinkedStudentId = linkedStudentId;
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(existing.LinkedTeacherId) && !string.IsNullOrWhiteSpace(linkedTeacherId))
            {
                existing.LinkedTeacherId = linkedTeacherId;
                changed = true;
            }

            if (changed)
            {
                await userManager.UpdateAsync(existing);
                logger?.LogInformation("Updated missing profile fields for existing demo user {Email}.", email);
            }
            return;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            LinkedStudentId = linkedStudentId,
            LinkedTeacherId = linkedTeacherId,
            MustChangePassword = false,
            CreatedAtUtc = DateTime.UtcNow
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (createResult.Succeeded)
        {
            await userManager.AddToRoleAsync(user, role);
            logger?.LogInformation("Seeded demo {Role} account: {Email}", role, email);
        }
        else
        {
            logger?.LogWarning("Failed to seed {Email}: {Errors}",
                email, string.Join("; ", createResult.Errors.Select(e => e.Description)));
        }
    }

    private static async Task BackfillUserFullNamesAsync(
        SimsDbContext db,
        UserManager<ApplicationUser> userManager,
        ILogger? logger)
    {
        var users = await userManager.Users.ToListAsync();
        if (users.Count == 0)
            return;

        var studentIds = users
            .Where(u => !string.IsNullOrWhiteSpace(u.LinkedStudentId))
            .Select(u => u.LinkedStudentId!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var studentNames = studentIds.Count == 0
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : await db.Students
                .AsNoTracking()
                .Where(s => studentIds.Contains(s.StudentId))
                .ToDictionaryAsync(s => s.StudentId, s => s.FullName, StringComparer.OrdinalIgnoreCase);

        var teacherIds = users
            .Where(u => !string.IsNullOrWhiteSpace(u.LinkedTeacherId))
            .Select(u => u.LinkedTeacherId!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var teacherNames = teacherIds.Count == 0
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : await db.Teachers
                .AsNoTracking()
                .Where(t => teacherIds.Contains(t.TeacherId))
                .ToDictionaryAsync(t => t.TeacherId, t => t.FullName, StringComparer.OrdinalIgnoreCase);

        foreach (var user in users)
        {
            string? desiredName = null;

            if (!string.IsNullOrWhiteSpace(user.LinkedStudentId) &&
                studentNames.TryGetValue(user.LinkedStudentId, out var linkedStudentName) &&
                !UserDisplayHelper.IsRolePlaceholder(linkedStudentName))
            {
                if (UserDisplayHelper.IsRolePlaceholder(user.FullName) ||
                    !string.Equals(user.FullName.Trim(), linkedStudentName.Trim(), StringComparison.Ordinal))
                {
                    desiredName = linkedStudentName.Trim();
                }
            }
            else if (!string.IsNullOrWhiteSpace(user.LinkedTeacherId) &&
                     UserDisplayHelper.IsRolePlaceholder(user.FullName) &&
                     teacherNames.TryGetValue(user.LinkedTeacherId, out var linkedTeacherName) &&
                     !UserDisplayHelper.IsRolePlaceholder(linkedTeacherName))
            {
                desiredName = linkedTeacherName.Trim();
            }
            else if (UserDisplayHelper.IsRolePlaceholder(user.FullName))
            {
                desiredName = UserDisplayHelper.ResolveDisplayName(null, user.Email ?? user.UserName);
            }

            if (!string.IsNullOrWhiteSpace(desiredName) &&
                !string.Equals(user.FullName, desiredName, StringComparison.Ordinal))
            {
                user.FullName = desiredName;
                await userManager.UpdateAsync(user);
                logger?.LogInformation("Backfilled FullName for user {Email} -> {FullName}.", user.Email, desiredName);
            }
        }
    }
}
