# UNIT 20: APPLIED PROGRAMMING & DESIGN PRINCIPLES
## ASSIGNMENT PART 2 PROJECT: STUDENT INFORMATION MANAGEMENT SYSTEM (SIMS)

* **Chương trình đào tạo:** Pearson BTEC Level 5 Higher National Diploma in Computing
* **Môn học:** Unit 20: Applied Programming and Design Principles
* **Công nghệ:** ASP.NET Core MVC (.NET 10), ASP.NET Core Identity (Cookie Auth + RBAC), Entity Framework Core Migrations (SQLite mặc định / SQL Server LocalDB), Swagger/OpenAPI, Clean Architecture, Chart.js, xUnit + Moq + FluentAssertions + WebApplicationFactory.

---

## 1. Kiến trúc hệ thống & Quy tắc bất biến

Dự án tuân thủ **Clean Architecture** (phụ thuộc hướng vào trong; **`SIMS.Domain` và `SIMS.Application` không bị sửa đổi logic**):

* **`src/SIMS.Domain`**: Entities (`Person`, `Student`, `Faculty`, `Administrator`, `Course`, `Enrollment`, `AcademicRecord`, `Department`), Value Objects (`RuleResult`), Domain Events (`StudentEnrolledEvent`), Abstractions (`IStudentReader`/`IStudentWriter`, `ICourseRepository`, `IEnrollmentRepository`, `IEnrollmentEligibilityRule`, `IEnrollmentEventPublisher`).
* **`src/SIMS.Application`**: Services (`StudentService`, `CourseService`, `EnrollmentService`, `CsvImportService`), Validators, GoF Factory (`PersonFactory`), GoF Strategy (`DepartmentEligibilityRule`, `CourseCapacityRule`, `GpaEligibilityRule`), GoF Observer (`ChannelEnrollmentEventPublisher` + Subscribers).
* **`src/SIMS.Infrastructure`**:
  * **ASP.NET Core Identity (`Identity/`)**: `ApplicationUser : IdentityUser` (`FullName`, `LinkedStudentId`, `LinkedTeacherId`), `SimsRoles` (`Admin`, `Teacher`, `Student`).
  * **EF Core Persistence & Migrations (`Persistence/Ef/`)**: `SimsDbContext : IdentityDbContext<ApplicationUser>`, `DepartmentRecord`, `StudentRecord`, `TeacherRecord`, `CourseRecord`, `EnrollmentRecord`, `GradeRecord` (unique index `(StudentId, CourseCode, Semester)`), `AuditLogRecord`, EF Core Migrations (`InitialIdentityAndGradeRecords`, `AddDepartmentsTable`), `EfBatchCsvImportService` (`O(1)` streaming + `1,000` rows/tx), `DbAuditLogSubscriber`, `SimsDbInitializer`.
  * **Grading & DB-backed Strategy (`Grading/`, `Rules/`)**: `GradeScale` (quy đổi `0-100` -> `LetterGrade`/`GradePoints` 4.0 + weighted GPA), `DatabaseDepartmentEligibilityRule` (thay thế rule Khoa tĩnh qua DI theo OCP/DIP để đọc bảng `Departments` từ DB mà không sửa `SIMS.Domain`/`SIMS.Application`).
  * **Infrastructure Services (`Services/`)**: `GradeService`, `StudentQueryService` (phân trang DB `Skip`/`Take` + export CSV streaming), `DepartmentService`, `TeacherService`, `AuditLogService` (phân trang DB `Skip`/`Take`), `EnrollmentDropService`.
  * **GoF Decorator (`Caching/CachingStudentRepository.cs`)**: Bọc ngoài `EfStudentRepository` qua `IStudentReader` bằng `IMemoryCache`.
* **`src/SIMS.Web`**: ASP.NET Core MVC + Razor Views (Design System 3 tầng `tokens.css`/`site.css`, WCAG 2.1 AA, Chart.js trên cả 3 Dashboard) + `AccountService` + Controllers (không controller nào gọi `SimsDbContext` trực tiếp) + REST API & Swagger được bảo vệ theo role.
* **`tests/SIMS.Tests.Unit`** (**96 tests**) & **`tests/SIMS.Tests.Integration`** (**97 tests** — `WebApplicationFactory<Program>` + SQLite In-Memory cô lập theo từng test). **Tổng cộng: 193 / 193 tests pass 100%.**

---

## 2. Tài khoản Demo & Phân quyền (ASP.NET Core Identity + RBAC)

Mọi mật khẩu đều được hash bằng `UserManager<ApplicationUser>` (PBKDF2), tuyệt đối không lưu plain text. Dữ liệu demo sử dụng tên giả lập.

| Vai trò | Email | Mật khẩu demo | Hồ sơ liên kết | Quyền truy cập |
| :--- | :--- | :--- | :--- | :--- |
| **Admin** | `admin@sims.local` | `Admin@123` | System | Quản lý toàn bộ Students (phân trang DB, Export CSV), Courses, Departments, Teachers, Users (khóa/mở/đổi role), Grades (xem/Export CSV), Enrollments, Import CSV 10k, Audit Log, Benchmark Cache, Swagger |
| **Teacher** | `teacher@sims.local` | `Teacher@123` | `TCH-001` (`Trần Quang Minh`) | Chỉ xem các môn được phân công (`PROG101`, `ARCH202`), danh sách sinh viên của lớp mình, xuất roster CSV và chấm/sửa điểm (`0-100`) cho sinh viên đã đăng ký môn mình dạy |
| **Student** | `student@sims.local` | `Student@123` | `SV2026001` (`Nguyễn Minh Khôi`) | Xem/sửa hồ sơ cá nhân, xem bảng điểm Transcript & GPA tự tính, đăng ký/hủy khóa học của chính mình khi trong đợt đăng ký, đổi mật khẩu |

*(Lưu ý: Nút điền nhanh tài khoản demo trên trang `/Account/Login` chỉ hiển thị khi `ASPNETCORE_ENVIRONMENT=Development` và tự động ẩn hoàn toàn ở `Production`.)*

---

## 3. Cấu hình Database (SQLite mặc định / Đổi sang SQL Server không cần sửa code)

File cấu hình nằm tại `src/SIMS.Web/appsettings.json`:

```json
{
  "Database": {
    "Provider": "Sqlite"
  },
  "ConnectionStrings": {
    "Sqlite": "Data Source=sims.db",
    "SqlServer": "Server=(localdb)\\mssqllocaldb;Database=SIMS_Unit20;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True"
  }
}
```

* **SQLite (mặc định):** Khi khởi chạy lần đầu, `SimsDbInitializer` tự chạy EF Core Migrations (`db.Database.MigrateAsync()`) tạo file `project/data/sims.db` cùng toàn bộ bảng Identity + nghiệp vụ + dữ liệu seed.
* **Đổi sang SQL Server (LocalDB):** Đổi `"Database:Provider"` thành `"SqlServer"` trong `appsettings.json` và khởi động lại ứng dụng (không cần sửa mã nguồn).
* **Tạo migration mới (nếu mở rộng schema):**
  ```powershell
  dotnet ef migrations add <MigrationName> --project src/SIMS.Infrastructure --startup-project src/SIMS.Infrastructure --output-dir Persistence/Ef/Migrations
  ```
* **Reset & seed lại DB từ đầu (khuyến nghị khi nâng cấp từ bản DB seed cũ):**
  Nếu máy cục bộ còn tệp cơ sở dữ liệu cũ chứa dữ liệu seed phiên bản trước (mã sinh viên cũ, nhãn `Low GPA Demo` hoặc tên đợt đăng ký cũ), dừng ứng dụng rồi xóa `data/sims.db` (cùng các tệp WAL nếu có) để hệ thống tự chạy migration và khởi tạo lại bộ dữ liệu chuẩn (`SV2026001`–`SV2026005`, `Đăng ký khóa học đợt 1` & `đợt 2`):
  ```powershell
  Stop-Process -Name "SIMS.Web" -Force -ErrorAction SilentlyContinue
  Remove-Item -Path "data\sims.db*" -Force -ErrorAction SilentlyContinue
  dotnet run --project src/SIMS.Web
  ```

---

## 4. Lệnh Build, Test và Chạy Web Application

```powershell
cd "d:\ASM Automatic\Source Code\Unit20_Applied_Programming\project"

# 1. Build toàn bộ Solution
dotnet build

# 2. Chạy toàn bộ 193 Automated Tests (96 Unit + 97 Integration)
dotnet test --logger "console;verbosity=normal"

# 3. Chạy Web Application ở chế độ Development tại http://localhost:5080
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/SIMS.Web --urls "http://localhost:5080"
```

---

## 5. Cấu hình email và Google

Hệ thống hỗ trợ:
1. **Gửi email thật** qua SMTP (`MailKit` + `STARTTLS`) kết hợp bảng hàng đợi `EmailOutbox` và `EmailOutboxBackgroundService` (gửi bất đồng bộ, retry khi lỗi, xem lịch sử và bấm gửi lại tại `/Emails`). Các địa chỉ demo đuôi `.local` không bao giờ gửi ra SMTP thật; khi chưa cấu hình SMTP, email được ghi bản xem trước HTML/text vào `data/dev-emails/`.
2. **Đăng nhập bằng Google (chỉ xác thực, không tự tạo tài khoản)**: chỉ cho phép tài khoản đã được Admin tạo trước với địa chỉ email trùng khớp và `email_verified = true`. Email chưa được nhà trường đăng ký sẽ bị từ chối với thông báo rõ ràng.

> **Bảo mật cấu hình:** Tuyệt đối **KHÔNG** commit `ClientId`, `ClientSecret` hay Gmail App Password vào `appsettings.json` hoặc Git. Luôn dùng `dotnet user-secrets` ở máy phát triển hoặc biến môi trường khi triển khai.

### 5.1. Tạo OAuth 2.0 Client ID trên Google Cloud Console

1. Truy cập [Google Cloud Console](https://console.cloud.google.com/) và tạo/chọn một project (ví dụ `SIMS-Academic-Portal`).
2. Vào **APIs & Services -> OAuth consent screen**:
   - Chọn **External**, điền tên ứng dụng (`SIMS`) và email hỗ trợ.
   - Thêm các scope: `openid`, `email`, `profile`.
   - **Quan trọng (chế độ Testing):** Khi app đang ở trạng thái *Testing*, bạn **bắt buộc** thêm các địa chỉ Gmail sẽ dùng để đăng nhập thử vào mục **Test users** (nếu không Google sẽ báo lỗi `Access blocked: 403 access_denied`).
3. Vào **APIs & Services -> Credentials -> Create Credentials -> OAuth client ID**:
   - Application type: **Web application**.
   - Authorized JavaScript origins: `http://localhost:5080`
   - Authorized redirect URIs: `http://localhost:5080/signin-google`
4. Lưu lại **Client ID** và **Client Secret**.

### 5.2. Tạo Gmail App Password (SMTP `smtp.gmail.com:587`)

1. Truy cập [Google Account Security](https://myaccount.google.com/security) và bật **2-Step Verification** (Xác minh 2 bước).
2. Vào mục **App passwords** (Mật khẩu ứng dụng), tạo một mật khẩu ứng dụng mới cho tên `SIMS Mailer` và sao chép chuỗi 16 ký tự (bỏ khoảng trắng).
3. Thông số SMTP mặc định trong `src/SIMS.Web/appsettings.json` đã được cài sẵn:
   - `Host`: `smtp.gmail.com`
   - `Port`: `587`
   - `UseStartTls`: `true`

### 5.3. Lưu secret bằng `dotnet user-secrets`

Chạy các lệnh sau từ thư mục `project/`:

```powershell
cd "d:\ASM Automatic\Source Code\Unit20_Applied_Programming\project"

# Khởi tạo user-secrets cho SIMS.Web (chỉ cần chạy 1 lần)
dotnet user-secrets init --project src/SIMS.Web

# 1. Cấu hình Google OAuth 2.0
dotnet user-secrets set "Authentication:Google:ClientId" "<YOUR_GOOGLE_CLIENT_ID>" --project src/SIMS.Web
dotnet user-secrets set "Authentication:Google:ClientSecret" "<YOUR_GOOGLE_CLIENT_SECRET>" --project src/SIMS.Web

# 2. Cấu hình Gmail SMTP (dùng Gmail App Password 16 ký tự, KHÔNG dùng mật khẩu Gmail thường)
dotnet user-secrets set "Email:Username" "<your-school-sender>@gmail.com" --project src/SIMS.Web
dotnet user-secrets set "Email:Password" "<16_CHAR_GMAIL_APP_PASSWORD>" --project src/SIMS.Web
dotnet user-secrets set "Email:FromAddress" "<your-school-sender>@gmail.com" --project src/SIMS.Web
dotnet user-secrets set "Email:FromName" "SIMS - Phòng Đào tạo" --project src/SIMS.Web

# Kiểm tra lại các khóa đã lưu (không hiện ra ngoài repo)
dotnet user-secrets list --project src/SIMS.Web
```

### 5.4. Kiểm thử End-to-End (E2E) từng bước

1. Khởi chạy web:
   ```powershell
   $env:ASPNETCORE_ENVIRONMENT = "Development"
   dotnet run --project src/SIMS.Web --urls "http://localhost:5080"
   ```
2. **Đăng nhập Admin** (`admin@sims.local` / `Admin@123`), vào **Sinh viên -> Thêm sinh viên** (`/Students/Create`) hoặc **Giảng viên -> Thêm giảng viên** (`/Teachers/Create`):
   - Nhập họ tên, **email Gmail thật** (đã thêm vào Test users của Google OAuth), chọn **Khoa**, chọn kiểu cấp mật khẩu (`Tự sinh` hoặc `Thủ công`) và hình thức gửi email (`Mật khẩu tạm` hoặc `Liên kết đặt mật khẩu 1 lần trong 1 giờ`).
   - Sau khi lưu, nếu chọn tự sinh mật khẩu, mật khẩu tạm hiển thị **duy nhất 1 lần** ở banner phía trên và đồng thời được đưa vào hàng đợi `/Emails`.
3. **Kiểm tra hộp thư Gmail thật** (và trang `/Emails` của Admin để xem trạng thái `Pending` -> `Sent`).
4. **Kiểm thử bắt buộc đổi mật khẩu lần đầu:** Đăng xuất Admin -> đăng nhập bằng email thật + mật khẩu tạm -> hệ thống chuyển thẳng sang `/Account/ChangePassword` và chặn truy cập các trang khác cho tới khi đổi mật khẩu thành công.
5. **Kiểm thử đăng nhập bằng Google:**
   - Thử đăng nhập bằng 1 Gmail **chưa** được Admin tạo -> bị từ chối với thông báo *"Email này chưa được nhà trường đăng ký, vui lòng liên hệ quản trị viên."* và không tạo thêm tài khoản.
   - Thử đăng nhập bằng Gmail **đã** được Admin tạo -> vào thẳng Dashboard đúng vai trò, tự động liên kết external login và không bị ép đổi mật khẩu.
6. **Kiểm thử email học vụ & thông báo chung:**
   - Admin phân công giảng viên cho một khóa học (`/Courses/Edit`) -> giảng viên nhận email phân công khóa học.
   - Đăng ký/hủy khóa học (`/Enrollments`) -> sinh viên nhận email xác nhận / hủy đăng ký khóa học.
   - Admin vào **Thông báo chung** (`/Announcements`) -> chọn nhóm (*Tất cả sinh viên / Theo Khoa / Theo Khóa học / Tất cả giảng viên*) -> bấm **Xem trước người nhận** -> bấm **Xác nhận gửi email** -> theo dõi tiến độ gửi tại `/Emails`.
7. **Kiểm thử Quên mật khẩu:** Vào `/Account/ForgotPassword`, nhập email thật -> nhận liên kết đặt lại mật khẩu hiệu lực 1 giờ, dùng 1 lần.

### 5.5. So sánh bảo mật: Mật khẩu tạm vs Liên kết tự đặt mật khẩu 1 lần

| Tiêu chí | Gửi mật khẩu tạm qua email (kèm ép đổi lần đầu) | Gửi liên kết tự đặt mật khẩu dùng 1 lần (hiệu lực 1 giờ) *(Khuyến nghị)* |
| :--- | :--- | :--- |
| **Rủi ro lộ mật khẩu trên email** | Mật khẩu tồn tại dạng rõ trong hộp thư (nếu hộp thư bị lộ trước khi người dùng đổi, kẻ tấn công có thể đăng nhập). | Không bao giờ gửi mật khẩu qua email; chỉ gửi token mã hóa có chữ ký Data Protection. |
| **Thời hạn hiệu lực** | Có hiệu lực cho tới khi người dùng đăng nhập và đổi (hoặc Admin reset). | Tự động hết hạn sau đúng **1 giờ** (`DataProtectionTokenProviderOptions.TokenLifespan`). |
| **Chống dùng lại** | Đổi xong không còn dùng lại được, nhưng trước đó vẫn dùng được nhiều lần nếu chưa đổi. | Tự động vô hiệu ngay sau lần sử dụng đầu tiên nhờ cơ chế xoay `SecurityStamp` của ASP.NET Core Identity. |
| **Trải nghiệm demo** | Thuận tiện khi giảng viên muốn kiểm tra nhanh cấp mật khẩu thủ công / tự sinh. | Chuẩn bảo mật thực tế cao hơn; SIMS hỗ trợ chọn linh hoạt cả hai chế độ ngay trên form của Admin. |

---

## 6. Tài liệu ánh xạ tiêu chí & Ảnh chụp bằng chứng

* Bảng ánh xạ chi tiết yêu cầu Assignment Brief (`FR1`, `FR2`, `FR3`, `NFR`, `P5`, `P6`, `P7`, `M3`, `M4`, `D2`) -> tính năng, mã nguồn, bài test và ảnh chụp: xem [`docs/requirements-mapping.md`](docs/requirements-mapping.md).
* Bộ **21 ảnh chụp toàn trang + terminal `dotnet test`** sẵn sàng chèn vào báo cáo: xem thư mục [`screenshots/`](screenshots/).
