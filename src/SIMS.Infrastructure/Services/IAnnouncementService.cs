// SIMS.Infrastructure/Services/IAnnouncementService.cs
// Resolves targeted recipient groups, previews counts, and queues school-wide announcements into EmailOutbox with AuditLog tracking.

namespace SIMS.Infrastructure.Services;

public static class AnnouncementTargetTypes
{
    public const string AllStudents = "AllStudents";
    public const string Department = "Department";
    public const string Course = "Course";
    public const string AllTeachers = "AllTeachers";
    public const string SingleStudent = "SingleStudent";
}

public record AnnouncementRecipientDto(string Email, string FullName, string RoleOrId);

public record AnnouncementPreviewDto(
    bool Success,
    string? Error,
    string TargetType,
    string? TargetValue,
    string TargetLabel,
    int RecipientCount,
    List<AnnouncementRecipientDto> SampleRecipients);

public record AnnouncementSendResult(
    bool Success,
    int QueuedCount,
    string TargetLabel,
    string? Error = null);

public interface IAnnouncementService
{
    Task<AnnouncementPreviewDto> PreviewAsync(
        string targetType,
        string? targetValue,
        CancellationToken cancellationToken = default);

    Task<AnnouncementSendResult> SendAsync(
        string targetType,
        string? targetValue,
        string subject,
        string body,
        string adminEmail,
        CancellationToken cancellationToken = default);
}
