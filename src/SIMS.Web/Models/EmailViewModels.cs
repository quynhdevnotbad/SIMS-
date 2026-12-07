// SIMS.Web/Models/EmailViewModels.cs
// ViewModels for Admin Email Outbox history & retry and School Announcements.

using System.ComponentModel.DataAnnotations;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Services;

namespace SIMS.Web.Models;

public class EmailOutboxListViewModel
{
    public string? Status { get; set; }
    public string? Category { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalCount { get; set; }
    public int TotalPages { get; set; } = 1;
    public int StartItem { get; set; }
    public int EndItem { get; set; }
    public EmailOutboxCountsDto Counts { get; set; } = new(0, 0, 0, 0);
    public bool IsSmtpConfigured { get; set; }
    public string SmtpHostLabel { get; set; } = string.Empty;
    public List<EmailOutboxDto> Items { get; set; } = [];
}

public class AnnouncementComposeViewModel
{
    [Required(ErrorMessage = "Recipient group is required.")]
    public string TargetType { get; set; } = AnnouncementTargetTypes.AllStudents;

    public string? DepartmentId { get; set; }
    public string? CourseCode { get; set; }
    public string? StudentId { get; set; }

    [Required(ErrorMessage = "Subject is required.")]
    [StringLength(200, ErrorMessage = "Subject cannot exceed 200 characters.")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "Announcement body is required.")]
    [StringLength(4000, ErrorMessage = "Body cannot exceed 4000 characters.")]
    public string Body { get; set; } = string.Empty;

    public AnnouncementPreviewDto? Preview { get; set; }
    public List<(string DepartmentId, string Name)> Departments { get; set; } = [];
    public List<(string CourseCode, string Title)> Courses { get; set; } = [];
    public List<(string StudentId, string FullName, string Email)> Students { get; set; } = [];
}
