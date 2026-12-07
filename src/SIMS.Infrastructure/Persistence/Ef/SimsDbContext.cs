// SIMS.Infrastructure/Persistence/Ef/SimsDbContext.cs
// EF Core IdentityDbContext supporting SQLite (default) and SQL Server (LocalDB) via configuration.

using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SIMS.Infrastructure.Identity;

namespace SIMS.Infrastructure.Persistence.Ef;

public class SimsDbContext : IdentityDbContext<ApplicationUser>
{
    public SimsDbContext(DbContextOptions<SimsDbContext> options) : base(options)
    {
    }

    public DbSet<DepartmentRecord> Departments => Set<DepartmentRecord>();
    public DbSet<StudentRecord> Students => Set<StudentRecord>();
    public DbSet<TeacherRecord> Teachers => Set<TeacherRecord>();
    public DbSet<CourseRecord> Courses => Set<CourseRecord>();
    public DbSet<EnrollmentRecord> Enrollments => Set<EnrollmentRecord>();
    public DbSet<GradeRecord> GradeRecords => Set<GradeRecord>();
    public DbSet<AuditLogRecord> AuditLogs => Set<AuditLogRecord>();
    public DbSet<EmailOutboxRecord> EmailOutbox => Set<EmailOutboxRecord>();
    public DbSet<RegistrationPeriodRecord> RegistrationPeriods => Set<RegistrationPeriodRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(e => e.FullName).IsRequired().HasMaxLength(150);
            entity.Property(e => e.LinkedStudentId).HasMaxLength(32);
            entity.Property(e => e.LinkedTeacherId).HasMaxLength(32);
            entity.Property(e => e.MustChangePassword).HasDefaultValue(false);
            entity.HasIndex(e => e.LinkedStudentId);
            entity.HasIndex(e => e.LinkedTeacherId);
        });

        modelBuilder.Entity<DepartmentRecord>(entity =>
        {
            entity.ToTable("Departments");
            entity.HasKey(e => e.DepartmentId);

            entity.Property(e => e.DepartmentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(150);
            entity.Property(e => e.Description).HasMaxLength(400);
            entity.Property(e => e.CreatedAtUtc).IsRequired();
        });

        modelBuilder.Entity<StudentRecord>(entity =>
        {
            entity.ToTable("Students");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.StudentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.FullName).IsRequired().HasMaxLength(150);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(200);
            entity.Property(e => e.DepartmentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.Gpa).IsRequired();
            entity.Property(e => e.EnrollmentDate).IsRequired();

            entity.HasAlternateKey(e => e.StudentId);
            entity.HasIndex(e => e.StudentId).IsUnique();
            entity.HasIndex(e => e.Email);
            entity.HasIndex(e => e.DepartmentId);
        });

        modelBuilder.Entity<TeacherRecord>(entity =>
        {
            entity.ToTable("Teachers");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.TeacherId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.FullName).IsRequired().HasMaxLength(150);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(200);
            entity.Property(e => e.DepartmentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.HireDate).IsRequired();

            entity.HasAlternateKey(e => e.TeacherId);
            entity.HasIndex(e => e.TeacherId).IsUnique();
            entity.HasIndex(e => e.Email);
            entity.HasIndex(e => e.DepartmentId);
        });

        modelBuilder.Entity<CourseRecord>(entity =>
        {
            entity.ToTable("Courses");
            entity.HasKey(e => e.CourseCode);

            entity.Property(e => e.CourseCode).IsRequired().HasMaxLength(32);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.DepartmentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.Credits).IsRequired();
            entity.Property(e => e.MaxCapacity).IsRequired();
            entity.Property(e => e.CurrentEnrollment).IsRequired();
            entity.Property(e => e.TeacherId).HasMaxLength(32);

            entity.HasIndex(e => e.DepartmentId);
            entity.HasIndex(e => e.TeacherId);

            entity.HasOne(c => c.Teacher)
                .WithMany(t => t.Courses)
                .HasForeignKey(c => c.TeacherId)
                .HasPrincipalKey(t => t.TeacherId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EnrollmentRecord>(entity =>
        {
            entity.ToTable("Enrollments");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.StudentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.CourseCode).IsRequired().HasMaxLength(32);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(32);
            entity.Property(e => e.EnrolledAt).IsRequired();

            entity.HasIndex(e => new { e.StudentId, e.CourseCode }).IsUnique();

            entity.HasOne(e => e.Student)
                .WithMany(s => s.Enrollments)
                .HasForeignKey(e => e.StudentId)
                .HasPrincipalKey(s => s.StudentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Course)
                .WithMany(c => c.Enrollments)
                .HasForeignKey(e => e.CourseCode)
                .HasPrincipalKey(c => c.CourseCode)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<GradeRecord>(entity =>
        {
            entity.ToTable("GradeRecords");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.StudentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.CourseCode).IsRequired().HasMaxLength(32);
            entity.Property(e => e.NumericScore).IsRequired();
            entity.Property(e => e.LetterGrade).IsRequired().HasMaxLength(4);
            entity.Property(e => e.GradePoints).IsRequired();
            entity.Property(e => e.Semester).IsRequired().HasMaxLength(32);
            entity.Property(e => e.UpdatedByTeacherId).HasMaxLength(32);
            entity.Property(e => e.Remarks).HasMaxLength(500);
            entity.Property(e => e.UpdatedAtUtc).IsRequired();

            // Unique (StudentId, CourseCode, Semester) constraint
            entity.HasIndex(e => new { e.StudentId, e.CourseCode, e.Semester }).IsUnique();
            entity.HasIndex(e => e.CourseCode);
            entity.HasIndex(e => e.Semester);

            entity.HasOne(e => e.Student)
                .WithMany(s => s.Grades)
                .HasForeignKey(e => e.StudentId)
                .HasPrincipalKey(s => s.StudentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Course)
                .WithMany(c => c.Grades)
                .HasForeignKey(e => e.CourseCode)
                .HasPrincipalKey(c => c.CourseCode)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLogRecord>(entity =>
        {
            entity.ToTable("AuditLogs");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.EventType).IsRequired().HasMaxLength(64);
            entity.Property(e => e.StudentId).IsRequired().HasMaxLength(32);
            entity.Property(e => e.StudentName).HasMaxLength(150);
            entity.Property(e => e.CourseCode).IsRequired().HasMaxLength(32);
            entity.Property(e => e.CourseTitle).HasMaxLength(200);
            entity.Property(e => e.Details).HasMaxLength(500);
            entity.Property(e => e.Timestamp).IsRequired();

            entity.HasIndex(e => e.Timestamp);
        });

        modelBuilder.Entity<EmailOutboxRecord>(entity =>
        {
            entity.ToTable("EmailOutbox");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.RecipientEmail).IsRequired().HasMaxLength(200);
            entity.Property(e => e.RecipientName).HasMaxLength(150);
            entity.Property(e => e.Subject).IsRequired().HasMaxLength(250);
            entity.Property(e => e.HtmlBody).IsRequired();
            entity.Property(e => e.TextBody).IsRequired();
            entity.Property(e => e.Category).IsRequired().HasMaxLength(64);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.LastError).HasMaxLength(1000);
            entity.Property(e => e.CreatedByEmail).HasMaxLength(200);
            entity.Property(e => e.CreatedAtUtc).IsRequired();

            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.Category);
            entity.HasIndex(e => e.RecipientEmail);
            entity.HasIndex(e => e.CreatedAtUtc);
        });

        modelBuilder.Entity<RegistrationPeriodRecord>(entity =>
        {
            entity.ToTable("RegistrationPeriods");
            entity.HasKey(e => e.Id);

            entity.Property(e => e.Name).IsRequired().HasMaxLength(150);
            entity.Property(e => e.StartDate).IsRequired();
            entity.Property(e => e.EndDate).IsRequired();
            entity.Property(e => e.IsEnabled).IsRequired().HasDefaultValue(true);
            entity.Property(e => e.DepartmentId).HasMaxLength(32);
            entity.Property(e => e.CreatedAtUtc).IsRequired();
            entity.Property(e => e.UpdatedAtUtc).IsRequired();

            entity.HasIndex(e => e.IsEnabled);
            entity.HasIndex(e => e.DepartmentId);
            entity.HasIndex(e => new { e.StartDate, e.EndDate });
        });
    }
}
