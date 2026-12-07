// SIMS.Infrastructure/Services/AdminProvisioningService.cs
// Atomic transactional provisioning: creates Student/Teacher record + Identity account + Role + Audit Log in ONE DB transaction.
// Never logs or persists plain-text passwords in logs, AuditLogs, or custom columns.

using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using SIMS.Infrastructure.Identity;
using SIMS.Infrastructure.Persistence.Ef;

namespace SIMS.Infrastructure.Services;

public class AdminProvisioningService : IAdminProvisioningService
{
    private readonly SimsDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IMemoryCache _cache;
    private readonly IClock _clock;
    private readonly ILogger<AdminProvisioningService> _logger;

    public AdminProvisioningService(
        SimsDbContext db,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IMemoryCache cache,
        IClock clock,
        ILogger<AdminProvisioningService> logger)
    {
        _db = db;
        _userManager = userManager;
        _roleManager = roleManager;
        _cache = cache;
        _clock = clock;
        _logger = logger;
    }

    public async Task<AdminProvisionResult> CreateStudentWithAccountAsync(
        AdminCreateStudentRequest request,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var deptId = request.DepartmentId?.Trim().ToUpperInvariant() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(fullName) || UserDisplayHelper.IsRolePlaceholder(fullName))
            errors.Add("Full name is required and cannot be a role label.");
        if (!IsValidEmail(email))
            errors.Add("A valid email address is required.");
        if (request.Gpa < 0.0 || request.Gpa > 4.0)
            errors.Add("GPA must be between 0.0 and 4.0.");
        if (string.IsNullOrWhiteSpace(deptId) || !await _db.Departments.AsNoTracking().AnyAsync(d => d.DepartmentId == deptId, cancellationToken))
            errors.Add($"Department '{deptId}' does not exist.");

        if (errors.Count > 0)
            return new AdminProvisionResult(false, errors);

        if (await _userManager.FindByEmailAsync(email) != null ||
            await _db.Students.AsNoTracking().AnyAsync(s => s.Email.ToLower() == email, cancellationToken))
        {
            return new AdminProvisionResult(false, [$"Email '{email}' is already registered in the system."]);
        }

        var studentId = string.IsNullOrWhiteSpace(request.StudentId)
            ? await GenerateNextStudentIdAsync(cancellationToken)
            : request.StudentId.Trim().ToUpperInvariant();

        if (await _db.Students.AsNoTracking().AnyAsync(s => s.StudentId == studentId, cancellationToken) ||
            await _userManager.Users.AsNoTracking().AnyAsync(u => u.LinkedStudentId == studentId, cancellationToken))
        {
            return new AdminProvisionResult(false, [$"Student ID '{studentId}' already exists."]);
        }

        var (pwdOk, pwdErrors, chosenPassword, isAuto) = await ResolvePasswordAsync(
            email, fullName, request.PasswordMode, request.ManualPassword);
        if (!pwdOk)
            return new AdminProvisionResult(false, pwdErrors);

        var deliveryMode = NormalizeDeliveryMode(request.EmailDeliveryMode);

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var studentRecord = new StudentRecord
            {
                StudentId = studentId,
                FullName = fullName,
                Email = email,
                Gpa = request.Gpa,
                DepartmentId = deptId,
                EnrollmentDate = DateTime.UtcNow
            };
            _db.Students.Add(studentRecord);
            await _db.SaveChangesAsync(cancellationToken);

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                LinkedStudentId = studentId,
                MustChangePassword = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            var createRes = await _userManager.CreateAsync(user, chosenPassword);
            if (!createRes.Succeeded)
            {
                await tx.RollbackAsync(cancellationToken);
                return new AdminProvisionResult(false, createRes.Errors.Select(e => e.Description).ToList());
            }

            if (!await _roleManager.RoleExistsAsync(SimsRoles.Student))
            {
                await _roleManager.CreateAsync(new IdentityRole(SimsRoles.Student));
            }

            var roleRes = await _userManager.AddToRoleAsync(user, SimsRoles.Student);
            if (!roleRes.Succeeded)
            {
                await tx.RollbackAsync(cancellationToken);
                return new AdminProvisionResult(false, roleRes.Errors.Select(e => e.Description).ToList());
            }

            _db.AuditLogs.Add(new AuditLogRecord
            {
                Timestamp = DateTime.UtcNow,
                EventType = "AccountCreated",
                StudentId = studentId,
                StudentName = fullName,
                CourseCode = deptId,
                CourseTitle = SimsRoles.Student,
                Details = $"Admin {request.AdminEmail} provisioned Student account {email} ({studentId}, dept {deptId}, mode={(isAuto ? "Auto" : "Manual")}, delivery={deliveryMode})."
            });
            await _db.SaveChangesAsync(cancellationToken);

            string? resetToken = null;
            if (deliveryMode == "SetPasswordLink")
            {
                resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            }

            await tx.CommitAsync(cancellationToken);
            _cache.Remove($"student_cache_{studentId}");

            _logger.LogInformation("Admin {Admin} provisioned Student {StudentId} ({Email}).", request.AdminEmail, studentId, email);
            return new AdminProvisionResult(
                Success: true,
                Errors: [],
                RecordId: studentId,
                UserId: user.Id,
                Email: email,
                FullName: fullName,
                Role: SimsRoles.Student,
                GeneratedPassword: isAuto ? chosenPassword : chosenPassword,
                ResetToken: resetToken,
                EmailDeliveryMode: deliveryMode);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "Atomic Student provisioning failed for {Email}; transaction rolled back.", email);
            return new AdminProvisionResult(false, [$"Failed to create student and account: {ex.Message}"]);
        }
    }

    public async Task<AdminProvisionResult> CreateTeacherWithAccountAsync(
        AdminCreateTeacherRequest request,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var deptId = request.DepartmentId?.Trim().ToUpperInvariant() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(fullName) || UserDisplayHelper.IsRolePlaceholder(fullName))
            errors.Add("Full name is required and cannot be a role label.");
        if (!IsValidEmail(email))
            errors.Add("A valid email address is required.");
        if (string.IsNullOrWhiteSpace(deptId) || !await _db.Departments.AsNoTracking().AnyAsync(d => d.DepartmentId == deptId, cancellationToken))
            errors.Add($"Department '{deptId}' does not exist.");

        if (errors.Count > 0)
            return new AdminProvisionResult(false, errors);

        if (await _userManager.FindByEmailAsync(email) != null ||
            await _db.Teachers.AsNoTracking().AnyAsync(t => t.Email.ToLower() == email, cancellationToken))
        {
            return new AdminProvisionResult(false, [$"Email '{email}' is already registered in the system."]);
        }

        var teacherId = string.IsNullOrWhiteSpace(request.TeacherId)
            ? await GenerateNextTeacherIdAsync(cancellationToken)
            : request.TeacherId.Trim().ToUpperInvariant();

        if (await _db.Teachers.AsNoTracking().AnyAsync(t => t.TeacherId == teacherId, cancellationToken) ||
            await _userManager.Users.AsNoTracking().AnyAsync(u => u.LinkedTeacherId == teacherId, cancellationToken))
        {
            return new AdminProvisionResult(false, [$"Teacher ID '{teacherId}' already exists."]);
        }

        var (pwdOk, pwdErrors, chosenPassword, isAuto) = await ResolvePasswordAsync(
            email, fullName, request.PasswordMode, request.ManualPassword);
        if (!pwdOk)
            return new AdminProvisionResult(false, pwdErrors);

        var deliveryMode = NormalizeDeliveryMode(request.EmailDeliveryMode);

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var teacherRecord = new TeacherRecord
            {
                TeacherId = teacherId,
                FullName = fullName,
                Email = email,
                DepartmentId = deptId,
                HireDate = DateTime.UtcNow
            };
            _db.Teachers.Add(teacherRecord);
            await _db.SaveChangesAsync(cancellationToken);

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                LinkedTeacherId = teacherId,
                MustChangePassword = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            var createRes = await _userManager.CreateAsync(user, chosenPassword);
            if (!createRes.Succeeded)
            {
                await tx.RollbackAsync(cancellationToken);
                return new AdminProvisionResult(false, createRes.Errors.Select(e => e.Description).ToList());
            }

            if (!await _roleManager.RoleExistsAsync(SimsRoles.Teacher))
            {
                await _roleManager.CreateAsync(new IdentityRole(SimsRoles.Teacher));
            }

            var roleRes = await _userManager.AddToRoleAsync(user, SimsRoles.Teacher);
            if (!roleRes.Succeeded)
            {
                await tx.RollbackAsync(cancellationToken);
                return new AdminProvisionResult(false, roleRes.Errors.Select(e => e.Description).ToList());
            }

            _db.AuditLogs.Add(new AuditLogRecord
            {
                Timestamp = DateTime.UtcNow,
                EventType = "AccountCreated",
                StudentId = teacherId,
                StudentName = fullName,
                CourseCode = deptId,
                CourseTitle = SimsRoles.Teacher,
                Details = $"Admin {request.AdminEmail} provisioned Teacher account {email} ({teacherId}, dept {deptId}, mode={(isAuto ? "Auto" : "Manual")}, delivery={deliveryMode})."
            });
            await _db.SaveChangesAsync(cancellationToken);

            string? resetToken = null;
            if (deliveryMode == "SetPasswordLink")
            {
                resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            }

            await tx.CommitAsync(cancellationToken);

            _logger.LogInformation("Admin {Admin} provisioned Teacher {TeacherId} ({Email}).", request.AdminEmail, teacherId, email);
            return new AdminProvisionResult(
                Success: true,
                Errors: [],
                RecordId: teacherId,
                UserId: user.Id,
                Email: email,
                FullName: fullName,
                Role: SimsRoles.Teacher,
                GeneratedPassword: chosenPassword,
                ResetToken: resetToken,
                EmailDeliveryMode: deliveryMode);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "Atomic Teacher provisioning failed for {Email}; transaction rolled back.", email);
            return new AdminProvisionResult(false, [$"Failed to create teacher and account: {ex.Message}"]);
        }
    }

    public async Task<AdminProvisionResult> ResetUserPasswordAsync(
        string userId,
        string adminEmail,
        string passwordMode = "Auto",
        string? manualPassword = null,
        string emailDeliveryMode = "TempPassword",
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return new AdminProvisionResult(false, ["User account was not found."]);

        var email = user.Email ?? user.UserName ?? string.Empty;
        var deliveryMode = NormalizeDeliveryMode(emailDeliveryMode);
        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? SimsRoles.Student;

        string? generatedPwd = null;
        string? resetToken = null;

        if (deliveryMode == "SetPasswordLink")
        {
            resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            user.MustChangePassword = true;
            await _userManager.UpdateAsync(user);
        }
        else
        {
            var (pwdOk, pwdErrors, chosenPassword, _) = await ResolvePasswordAsync(
                email, user.FullName, passwordMode, manualPassword);
            if (!pwdOk)
                return new AdminProvisionResult(false, pwdErrors);

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var resetRes = await _userManager.ResetPasswordAsync(user, token, chosenPassword);
            if (!resetRes.Succeeded)
                return new AdminProvisionResult(false, resetRes.Errors.Select(e => e.Description).ToList());

            user.MustChangePassword = true;
            await _userManager.UpdateAsync(user);
            await _userManager.UpdateSecurityStampAsync(user);
            generatedPwd = chosenPassword;
        }

        _db.AuditLogs.Add(new AuditLogRecord
        {
            Timestamp = DateTime.UtcNow,
            EventType = "PasswordReset",
            StudentId = user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
            StudentName = user.FullName,
            CourseCode = role,
            CourseTitle = "Security",
            Details = $"Admin {adminEmail} reset password for {email} (delivery={deliveryMode})."
        });
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Admin {Admin} reset password for {Email}.", adminEmail, email);
        return new AdminProvisionResult(
            Success: true,
            Errors: [],
            RecordId: user.LinkedStudentId ?? user.LinkedTeacherId,
            UserId: user.Id,
            Email: email,
            FullName: user.FullName,
            Role: role,
            GeneratedPassword: generatedPwd,
            ResetToken: resetToken,
            EmailDeliveryMode: deliveryMode);
    }

    public async Task<AdminProvisionResult> PrepareResendAccountEmailAsync(
        string userId,
        string adminEmail,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
            return new AdminProvisionResult(false, ["User account was not found."]);

        var email = user.Email ?? user.UserName ?? string.Empty;
        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? SimsRoles.Student;
        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);

        _db.AuditLogs.Add(new AuditLogRecord
        {
            Timestamp = DateTime.UtcNow,
            EventType = "AccountEmailResent",
            StudentId = user.LinkedStudentId ?? user.LinkedTeacherId ?? "SYSTEM",
            StudentName = user.FullName,
            CourseCode = role,
            CourseTitle = "Security",
            Details = $"Admin {adminEmail} resent account setup email (one-time 1h link) to {email}."
        });
        await _db.SaveChangesAsync(cancellationToken);

        return new AdminProvisionResult(
            Success: true,
            Errors: [],
            RecordId: user.LinkedStudentId ?? user.LinkedTeacherId,
            UserId: user.Id,
            Email: email,
            FullName: user.FullName,
            Role: role,
            GeneratedPassword: null,
            ResetToken: resetToken,
            EmailDeliveryMode: "SetPasswordLink");
    }

    private async Task<(bool Ok, List<string> Errors, string Password, bool IsAuto)> ResolvePasswordAsync(
        string email,
        string fullName,
        string? passwordMode,
        string? manualPassword)
    {
        var isManual = string.Equals(passwordMode?.Trim(), "Manual", StringComparison.OrdinalIgnoreCase);
        if (!isManual)
        {
            return (true, [], SecurePasswordGenerator.Generate(14), true);
        }

        if (string.IsNullOrWhiteSpace(manualPassword))
        {
            return (false, ["Manual password is required when manual password mode is selected."], string.Empty, false);
        }

        var preview = new ApplicationUser { UserName = email, Email = email, FullName = fullName };
        var pwdErrors = new List<string>();
        foreach (var validator in _userManager.PasswordValidators)
        {
            var res = await validator.ValidateAsync(_userManager, preview, manualPassword);
            if (!res.Succeeded)
                pwdErrors.AddRange(res.Errors.Select(e => e.Description));
        }

        if (pwdErrors.Count > 0)
            return (false, pwdErrors, string.Empty, false);

        return (true, [], manualPassword, false);
    }

    private static string NormalizeDeliveryMode(string? mode) =>
        string.Equals(mode?.Trim(), "SetPasswordLink", StringComparison.OrdinalIgnoreCase)
            ? "SetPasswordLink"
            : "TempPassword";

    private static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            return false;
        try
        {
            var addr = new MailAddress(email);
            return string.Equals(addr.Address, email, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private async Task<string> GenerateNextStudentIdAsync(CancellationToken cancellationToken)
    {
        var existingIds = await _db.Students
            .AsNoTracking()
            .Select(s => s.StudentId)
            .ToListAsync(cancellationToken);

        return StudentIdGenerator.GenerateNext(existingIds, _clock.VietnamToday.Year);
    }

    private async Task<string> GenerateNextTeacherIdAsync(CancellationToken cancellationToken)
    {
        var existingIds = await _db.Teachers
            .AsNoTracking()
            .Select(t => t.TeacherId)
            .ToListAsync(cancellationToken);
        var set = new HashSet<string>(existingIds, StringComparer.OrdinalIgnoreCase);

        var next = existingIds.Count + 1;
        string candidate;
        do
        {
            candidate = $"TCH-{next:D3}";
            next++;
        } while (set.Contains(candidate));

        return candidate;
    }
}
