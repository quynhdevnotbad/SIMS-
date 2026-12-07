// SIMS.Infrastructure/Email/EmailTemplates.cs
// Standardized Vietnamese HTML + plain-text templates with consistent "Khoa" / "Khóa học" terminology and automated-email footer.

using System.Net;

namespace SIMS.Infrastructure.Email;

public record RenderedEmail(string Subject, string HtmlBody, string TextBody, string Category);

public static class EmailCategories
{
    public const string AccountCreated = "AccountCreated";
    public const string PasswordReset = "PasswordReset";
    public const string EnrollmentConfirmed = "EnrollmentConfirmed";
    public const string EnrollmentDropped = "EnrollmentDropped";
    public const string TeacherCourseAssigned = "TeacherCourseAssigned";
    public const string SchoolAnnouncement = "SchoolAnnouncement";
}

public static class EmailTemplates
{
    private const string AutomatedFooterText =
        "---\nĐây là email tự động từ Hệ thống Quản lý Sinh viên SIMS (Phòng Đào tạo). Vui lòng không trả lời trực tiếp email này.";

    private static string WrapHtml(string title, string innerHtml)
    {
        var safeTitle = WebUtility.HtmlEncode(title);
        return $$"""
<!DOCTYPE html>
<html lang="vi">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1.0" />
<title>{{safeTitle}}</title>
</head>
<body style="margin:0;padding:24px;background-color:#F7F4EE;font-family:'Segoe UI',Arial,sans-serif;color:#1C1917;line-height:1.6;">
  <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="max-width:600px;margin:0 auto;background-color:#FFFFFF;border:1px solid #E5DFD5;border-radius:10px;overflow:hidden;">
    <tr>
      <td style="background-color:#0F766E;padding:18px 24px;color:#FFFFFF;">
        <div style="font-size:18px;font-weight:700;letter-spacing:0.3px;">SIMS · Hệ thống Quản lý Đào tạo</div>
        <div style="font-size:13px;opacity:0.9;margin-top:2px;">{{safeTitle}}</div>
      </td>
    </tr>
    <tr>
      <td style="padding:24px;">
        {{innerHtml}}
      </td>
    </tr>
    <tr>
      <td style="background-color:#F7F4EE;padding:14px 24px;border-top:1px solid #E5DFD5;font-size:12px;color:#57534E;">
        Đây là email tự động từ Hệ thống Quản lý Sinh viên SIMS (Phòng Đào tạo). Vui lòng không trả lời trực tiếp email này. Nếu cần hỗ trợ, vui lòng liên hệ quản trị viên nhà trường.
      </td>
    </tr>
  </table>
</body>
</html>
""";
    }

    public static RenderedEmail AccountCreatedWithTempPassword(
        string fullName,
        string email,
        string roleLabelVi,
        string recordId,
        string departmentLabel,
        string tempPassword,
        string loginUrl)
    {
        var subject = $"[SIMS] Thông tin tài khoản {roleLabelVi} mới ({recordId})";
        var safeName = WebUtility.HtmlEncode(fullName);
        var safeEmail = WebUtility.HtmlEncode(email);
        var safeRole = WebUtility.HtmlEncode(roleLabelVi);
        var safeId = WebUtility.HtmlEncode(recordId);
        var safeDept = WebUtility.HtmlEncode(departmentLabel);
        var safePw = WebUtility.HtmlEncode(tempPassword);
        var safeUrl = WebUtility.HtmlEncode(loginUrl);

        var html = WrapHtml("Cấp tài khoản SIMS mới", $"""
<p>Kính gửi <strong>{safeName}</strong>,</p>
<p>Nhà trường đã khởi tạo hồ sơ và cấp tài khoản truy cập Hệ thống Quản lý Đào tạo SIMS cho bạn với thông tin như sau:</p>
<table role="presentation" cellpadding="6" cellspacing="0" width="100%" style="background:#F7F4EE;border:1px solid #E5DFD5;border-radius:6px;margin:14px 0;font-size:14px;">
  <tr><td style="color:#57534E;width:150px;">Vai trò:</td><td><strong>{safeRole}</strong></td></tr>
  <tr><td style="color:#57534E;">Mã hồ sơ:</td><td><code>{safeId}</code></td></tr>
  <tr><td style="color:#57534E;">Khoa:</td><td>{safeDept}</td></tr>
  <tr><td style="color:#57534E;">Email đăng nhập:</td><td><strong>{safeEmail}</strong></td></tr>
  <tr><td style="color:#57534E;">Mật khẩu tạm:</td><td><code style="font-size:15px;background:#FFF;padding:3px 8px;border:1px solid #D6CFC3;border-radius:4px;">{safePw}</code></td></tr>
</table>
<p><strong>Lưu ý bảo mật:</strong> Khi đăng nhập lần đầu bằng mật khẩu tạm, hệ thống sẽ bắt buộc bạn đổi sang mật khẩu cá nhân mới. Bạn cũng có thể sử dụng nút <em>Đăng nhập bằng Google</em> với đúng địa chỉ email này.</p>
<p style="margin:20px 0;">
  <a href="{safeUrl}" style="display:inline-block;background:#0F766E;color:#FFFFFF;text-decoration:none;padding:10px 18px;border-radius:6px;font-weight:600;">Đăng nhập SIMS</a>
</p>
""");

        var text = $"""
Kính gửi {fullName},

Nhà trường đã khởi tạo hồ sơ và cấp tài khoản SIMS cho bạn:
- Vai trò: {roleLabelVi}
- Mã hồ sơ: {recordId}
- Khoa: {departmentLabel}
- Email đăng nhập: {email}
- Mật khẩu tạm: {tempPassword}

Lưu ý bảo mật: Ở lần đăng nhập đầu tiên bằng mật khẩu tạm, hệ thống bắt buộc bạn đổi sang mật khẩu mới.
Bạn cũng có thể đăng nhập bằng Google với đúng địa chỉ email này.

Đăng nhập tại: {loginUrl}

{AutomatedFooterText}
""";

        return new RenderedEmail(subject, html, text, EmailCategories.AccountCreated);
    }

    public static RenderedEmail AccountCreatedWithSetupLink(
        string fullName,
        string email,
        string roleLabelVi,
        string recordId,
        string departmentLabel,
        string setupLink,
        int expiresMinutes = 60)
    {
        var subject = $"[SIMS] Kích hoạt tài khoản {roleLabelVi} mới ({recordId})";
        var safeName = WebUtility.HtmlEncode(fullName);
        var safeEmail = WebUtility.HtmlEncode(email);
        var safeRole = WebUtility.HtmlEncode(roleLabelVi);
        var safeId = WebUtility.HtmlEncode(recordId);
        var safeDept = WebUtility.HtmlEncode(departmentLabel);
        var safeLink = WebUtility.HtmlEncode(setupLink);

        var html = WrapHtml("Kích hoạt tài khoản SIMS", $"""
<p>Kính gửi <strong>{safeName}</strong>,</p>
<p>Nhà trường đã khởi tạo hồ sơ và cấp tài khoản SIMS cho bạn:</p>
<table role="presentation" cellpadding="6" cellspacing="0" width="100%" style="background:#F7F4EE;border:1px solid #E5DFD5;border-radius:6px;margin:14px 0;font-size:14px;">
  <tr><td style="color:#57534E;width:150px;">Vai trò:</td><td><strong>{safeRole}</strong></td></tr>
  <tr><td style="color:#57534E;">Mã hồ sơ:</td><td><code>{safeId}</code></td></tr>
  <tr><td style="color:#57534E;">Khoa:</td><td>{safeDept}</td></tr>
  <tr><td style="color:#57534E;">Email đăng nhập:</td><td><strong>{safeEmail}</strong></td></tr>
</table>
<p>Để đảm bảo an toàn, mật khẩu không được gửi qua email. Vui lòng nhấn nút bên dưới để tự đặt mật khẩu cá nhân (liên kết có hiệu lực trong <strong>{expiresMinutes} phút</strong> và chỉ sử dụng 1 lần):</p>
<p style="margin:20px 0;">
  <a href="{safeLink}" style="display:inline-block;background:#0F766E;color:#FFFFFF;text-decoration:none;padding:10px 18px;border-radius:6px;font-weight:600;">Đặt mật khẩu tài khoản</a>
</p>
<p style="font-size:13px;color:#57534E;">Ngoài ra, bạn có thể đăng nhập trực tiếp bằng tài khoản Google trùng với địa chỉ email trên.</p>
""");

        var text = $"""
Kính gửi {fullName},

Nhà trường đã khởi tạo hồ sơ và cấp tài khoản SIMS cho bạn:
- Vai trò: {roleLabelVi}
- Mã hồ sơ: {recordId}
- Khoa: {departmentLabel}
- Email đăng nhập: {email}

Vui lòng mở liên kết sau để tự đặt mật khẩu cá nhân (hiệu lực {expiresMinutes} phút, dùng 1 lần):
{setupLink}

{AutomatedFooterText}
""";

        return new RenderedEmail(subject, html, text, EmailCategories.AccountCreated);
    }

    public static RenderedEmail PasswordResetLink(
        string fullName,
        string email,
        string resetLink,
        int expiresMinutes = 60)
    {
        var subject = "[SIMS] Yêu cầu đặt lại mật khẩu tài khoản";
        var safeName = WebUtility.HtmlEncode(fullName);
        var safeLink = WebUtility.HtmlEncode(resetLink);

        var html = WrapHtml("Đặt lại mật khẩu", $"""
<p>Kính gửi <strong>{safeName}</strong>,</p>
<p>Hệ thống nhận được yêu cầu đặt lại mật khẩu cho tài khoản <strong>{WebUtility.HtmlEncode(email)}</strong>.</p>
<p>Nhấn vào nút bên dưới để tạo mật khẩu mới. Liên kết này có hiệu lực trong <strong>{expiresMinutes} phút</strong> và chỉ dùng được một lần:</p>
<p style="margin:20px 0;">
  <a href="{safeLink}" style="display:inline-block;background:#0F766E;color:#FFFFFF;text-decoration:none;padding:10px 18px;border-radius:6px;font-weight:600;">Đặt lại mật khẩu</a>
</p>
<p style="font-size:13px;color:#57534E;">Nếu bạn không thực hiện yêu cầu này, vui lòng bỏ qua email này; mật khẩu hiện tại của bạn vẫn giữ nguyên.</p>
""");

        var text = $"""
Kính gửi {fullName},

Hệ thống nhận được yêu cầu đặt lại mật khẩu cho tài khoản {email}.
Vui lòng mở liên kết dưới đây trong vòng {expiresMinutes} phút (chỉ sử dụng 1 lần):
{resetLink}

Nếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này.

{AutomatedFooterText}
""";

        return new RenderedEmail(subject, html, text, EmailCategories.PasswordReset);
    }

    public static RenderedEmail PasswordResetWithTempPassword(
        string fullName,
        string email,
        string tempPassword,
        string loginUrl)
    {
        var subject = "[SIMS] Quản trị viên đã đặt lại mật khẩu tài khoản của bạn";
        var safeName = WebUtility.HtmlEncode(fullName);
        var safePw = WebUtility.HtmlEncode(tempPassword);
        var safeUrl = WebUtility.HtmlEncode(loginUrl);

        var html = WrapHtml("Thông báo đặt lại mật khẩu", $"""
<p>Kính gửi <strong>{safeName}</strong>,</p>
<p>Quản trị viên hệ thống đã đặt lại mật khẩu cho tài khoản <strong>{WebUtility.HtmlEncode(email)}</strong>.</p>
<p>Mật khẩu tạm mới của bạn là: <code style="font-size:15px;background:#F7F4EE;padding:4px 10px;border:1px solid #D6CFC3;border-radius:4px;">{safePw}</code></p>
<p>Ở lần đăng nhập kế tiếp, hệ thống bắt buộc bạn đổi sang mật khẩu cá nhân mới.</p>
<p style="margin:20px 0;">
  <a href="{safeUrl}" style="display:inline-block;background:#0F766E;color:#FFFFFF;text-decoration:none;padding:10px 18px;border-radius:6px;font-weight:600;">Đăng nhập ngay</a>
</p>
""");

        var text = $"""
Kính gửi {fullName},

Quản trị viên đã đặt lại mật khẩu cho tài khoản {email}.
Mật khẩu tạm mới: {tempPassword}

Ở lần đăng nhập tiếp theo, bạn bắt buộc đổi sang mật khẩu cá nhân mới.
Đăng nhập tại: {loginUrl}

{AutomatedFooterText}
""";

        return new RenderedEmail(subject, html, text, EmailCategories.PasswordReset);
    }

    public static RenderedEmail EnrollmentConfirmed(
        string studentName,
        string studentId,
        string courseCode,
        string courseTitle,
        int credits,
        string departmentId)
    {
        var subject = $"[SIMS] Xác nhận đăng ký khóa học {courseCode} - {courseTitle}";
        var html = WrapHtml("Xác nhận đăng ký khóa học", $"""
<p>Kính gửi sinh viên <strong>{WebUtility.HtmlEncode(studentName)}</strong> (<code>{WebUtility.HtmlEncode(studentId)}</code>),</p>
<p>Bạn đã được ghi nhận đăng ký thành công vào khóa học sau:</p>
<table role="presentation" cellpadding="6" cellspacing="0" width="100%" style="background:#F7F4EE;border:1px solid #E5DFD5;border-radius:6px;margin:14px 0;font-size:14px;">
  <tr><td style="color:#57534E;width:150px;">Mã khóa học:</td><td><strong><code>{WebUtility.HtmlEncode(courseCode)}</code></strong></td></tr>
  <tr><td style="color:#57534E;">Tên khóa học:</td><td><strong>{WebUtility.HtmlEncode(courseTitle)}</strong></td></tr>
  <tr><td style="color:#57534E;">Số tín chỉ:</td><td>{credits}</td></tr>
  <tr><td style="color:#57534E;">Khoa phụ trách:</td><td>{WebUtility.HtmlEncode(departmentId)}</td></tr>
</table>
<p>Vui lòng theo dõi lịch học và bảng điểm của khóa học trên cổng thông tin SIMS.</p>
""");

        var text = $"""
Kính gửi sinh viên {studentName} ({studentId}),

Bạn đã đăng ký thành công khóa học:
- Mã khóa học: {courseCode}
- Tên khóa học: {courseTitle}
- Số tín chỉ: {credits}
- Khoa phụ trách: {departmentId}

{AutomatedFooterText}
""";

        return new RenderedEmail(subject, html, text, EmailCategories.EnrollmentConfirmed);
    }

    public static RenderedEmail EnrollmentDropped(
        string studentName,
        string studentId,
        string courseCode,
        string courseTitle)
    {
        var subject = $"[SIMS] Thông báo hủy đăng ký khóa học {courseCode}";
        var html = WrapHtml("Cập nhật đăng ký khóa học", $"""
<p>Kính gửi sinh viên <strong>{WebUtility.HtmlEncode(studentName)}</strong> (<code>{WebUtility.HtmlEncode(studentId)}</code>),</p>
<p>Đăng ký của bạn đối với khóa học <strong><code>{WebUtility.HtmlEncode(courseCode)}</code> - {WebUtility.HtmlEncode(courseTitle)}</strong> đã được hủy khỏi danh sách lớp.</p>
<p>Nếu có thắc mắc về thay đổi này, vui lòng liên hệ Phòng Đào tạo.</p>
""");

        var text = $"""
Kính gửi sinh viên {studentName} ({studentId}),

Đăng ký của bạn đối với khóa học {courseCode} - {courseTitle} đã được hủy khỏi danh sách lớp.

{AutomatedFooterText}
""";

        return new RenderedEmail(subject, html, text, EmailCategories.EnrollmentDropped);
    }

    public static RenderedEmail TeacherCourseAssigned(
        string teacherName,
        string teacherId,
        string courseCode,
        string courseTitle,
        int credits,
        string departmentId,
        int maxCapacity)
    {
        var subject = $"[SIMS] Phân công giảng dạy khóa học {courseCode} - {courseTitle}";
        var html = WrapHtml("Phân công giảng dạy khóa học", $"""
<p>Kính gửi giảng viên <strong>{WebUtility.HtmlEncode(teacherName)}</strong> (<code>{WebUtility.HtmlEncode(teacherId)}</code>),</p>
<p>Phòng Đào tạo đã phân công bạn phụ trách giảng dạy khóa học sau trên hệ thống SIMS:</p>
<table role="presentation" cellpadding="6" cellspacing="0" width="100%" style="background:#F7F4EE;border:1px solid #E5DFD5;border-radius:6px;margin:14px 0;font-size:14px;">
  <tr><td style="color:#57534E;width:150px;">Mã khóa học:</td><td><strong><code>{WebUtility.HtmlEncode(courseCode)}</code></strong></td></tr>
  <tr><td style="color:#57534E;">Tên khóa học:</td><td><strong>{WebUtility.HtmlEncode(courseTitle)}</strong></td></tr>
  <tr><td style="color:#57534E;">Số tín chỉ:</td><td>{credits}</td></tr>
  <tr><td style="color:#57534E;">Khoa:</td><td>{WebUtility.HtmlEncode(departmentId)}</td></tr>
  <tr><td style="color:#57534E;">Sĩ số tối đa:</td><td>{maxCapacity}</td></tr>
</table>
<p>Bạn có thể truy cập mục <strong>Khóa học phụ trách</strong> để xem danh sách lớp và cập nhật bảng điểm sinh viên.</p>
""");

        var text = $"""
Kính gửi giảng viên {teacherName} ({teacherId}),

Bạn vừa được phân công phụ trách khóa học:
- Mã khóa học: {courseCode}
- Tên khóa học: {courseTitle}
- Số tín chỉ: {credits}
- Khoa: {departmentId}
- Sĩ số tối đa: {maxCapacity}

{AutomatedFooterText}
""";

        return new RenderedEmail(subject, html, text, EmailCategories.TeacherCourseAssigned);
    }

    public static RenderedEmail SchoolAnnouncement(
        string recipientName,
        string subject,
        string bodyText,
        string senderLabel)
    {
        var fullSubject = subject.StartsWith("[SIMS]", StringComparison.OrdinalIgnoreCase)
            ? subject
            : $"[SIMS] {subject}";

        var formattedBodyHtml = WebUtility.HtmlEncode(bodyText).Replace("\r\n", "\n").Replace("\n", "<br />");
        var html = WrapHtml("Thông báo từ nhà trường", $"""
<p>Kính gửi <strong>{WebUtility.HtmlEncode(recipientName)}</strong>,</p>
<div style="margin:14px 0;padding:14px 16px;background:#F7F4EE;border-left:4px solid #0F766E;border-radius:4px;">
  {formattedBodyHtml}
</div>
<p style="font-size:13px;color:#57534E;">Người gửi: {WebUtility.HtmlEncode(senderLabel)}</p>
""");

        var text = $"""
Kính gửi {recipientName},

{bodyText}

Người gửi: {senderLabel}

{AutomatedFooterText}
""";

        return new RenderedEmail(fullSubject, html, text, EmailCategories.SchoolAnnouncement);
    }
}
