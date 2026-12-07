# Unit 20 SIMS — Requirements Traceability & Evidence Mapping

Tài liệu này ánh xạ đầy đủ từng yêu cầu trong **Assignment Part 1 & Part 2 Brief (Unit 20: Applied Programming and Design Principles)** với tính năng đã triển khai, tệp mã nguồn, bộ kiểm thử tự động (**171/171 tests pass**: `89` Unit + `82` Integration) và ảnh chụp màn hình bằng chứng trong thư mục `screenshots/`.

---

## 1. Functional Requirements (Assignment Part 1 Vocational Scenario)

| Requirement | Yêu cầu trong Assignment Brief | Tính năng đã triển khai trong SIMS | Mã nguồn chính (Files) | Kiểm thử chứng minh (Tests) | Ảnh chụp bằng chứng |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **FR1a — Student Registration** | Efficient registration of new students; bulk dataset onboarding | CRUD Student cho Admin; tự đăng ký Student (liên kết `StudentId` sẵn có hoặc tự tạo mới); Bulk CSV Import streaming `O(1)` RAM hỗ trợ 10,000+ dòng | `StudentsController.cs`, `AccountService.cs`, `EfBatchCsvImportService.cs`, `ImportsController.cs` | `StudentServiceTests` (Unit), `DatabaseWorkflowIntegrationTests.StudentCrud_*`, `AuthenticationAndAuthorizationTests.Register_*`, `ScalabilityIntegrationTests.Imports_Download10kSample_*` | `02-register.png`, `04-admin-imports-10k.png`, `05-admin-students-paginated.png` |
| **FR1b — Personal Details & Academic Records** | Capture and store personal details and academic records | Bảng `GradeRecords` (unique `(StudentId, CourseCode, Semester)`) + EF Migration; lớp quy đổi điểm thuần `GradeScale`; Teacher chấm/sửa điểm `0–100` trên Course Roster (chỉ chấm SV đã đăng ký môn mình dạy); Student xem Transcript theo học kỳ với GPA tự tính theo tín chỉ; Admin xem/lọc/xuất CSV bảng điểm | `GradeScale.cs`, `GradeService.cs`, `GradesController.cs`, `CoursesController.cs` (`Roster`), `Views/Grades/Transcript.cshtml`, `Views/Grades/Index.cshtml`, `Persistence/Ef/Migrations/*InitialIdentityAndGradeRecords.cs` | `GradeScaleTests` (20 Unit tests), `GradesIntegrationTests` (7 Integration tests: Teacher grade/ownership/0-100/unenrolled, Student transcript isolation, Admin CSV export) | `10-admin-grades.png`, `15-teacher-roster-grading.png`, `16-student-dashboard.png`, `17-student-transcript.png` |
| **FR2 — Course Management & Program Assignment** | Manage courses offered; assign students based on academic program | CRUD Courses + gán Teacher phụ trách; bảng `Departments` trong DB + Admin CRUD (`DepartmentsController`); đăng ký/hủy học phần chạy 3 luật GoF Strategy (`DatabaseDepartmentEligibilityRule` đọc từ DB + `CourseCapacityRule` + `GpaEligibilityRule`) và phát sự kiện GoF Observer ghi `AuditLogs` | `CoursesController.cs`, `DepartmentsController.cs`, `DepartmentService.cs`, `DatabaseDepartmentEligibilityRule.cs`, `EnrollmentsController.cs`, `EnrollmentDropService.cs`, `DbAuditLogSubscriber.cs`, `Persistence/Ef/Migrations/*AddDepartmentsTable.cs` | `EnrollmentServiceTests` (Unit), `DatabaseWorkflowIntegrationTests.Enrollment_StrategyRules_*`, `SecurityAndDepartmentsTests.Departments_Crud_*`, `SecurityAndDepartmentsTests.DatabaseDepartmentEligibilityRule_*` | `06-admin-courses.png`, `07-admin-departments.png`, `18-student-enrollments-strategy.png`, `11-admin-audit-log.png` |
| **FR3 — User Authentication & RBAC** | Secure authentication for students, faculty, administrators; role-based access control | ASP.NET Core Identity (`ApplicationUser`, `IdentityRole`) trên `SimsDbContext`, Cookie Auth, mật khẩu hash PBKDF2, chống CSRF (`AntiForgeryToken`), `/Account/Login`, `/Account/Register` (chặn tự đăng ký Admin), `/Account/Logout`, `/Account/ChangePassword`, `/Account/AccessDenied` (403); `FallbackPolicy` khóa toàn bộ site + REST API + Swagger; rẽ nhánh `/Dashboard` theo 3 role (`Admin | Teacher | Student`); kiểm tra ownership phía server; Admin quản lý tài khoản `/Users` (khóa/mở/đổi role) | `Program.cs`, `ApplicationUser.cs`, `SimsRoles.cs`, `AccountService.cs`, `AccountController.cs`, `DashboardController.cs`, `UsersController.cs`, `TeachersController.cs`, `StudentsApiController.cs` | `AuthenticationAndAuthorizationTests` (35 Integration tests), `SecurityAndDepartmentsTests.ChangePassword_*` (2 tests), `SecurityAndDepartmentsTests.Login_DemoQuickFillButtons_*` | `01-login.png`, `02-register.png`, `03-admin-dashboard.png`, `08-admin-teachers.png`, `09-admin-users.png`, `13-admin-swagger.png`, `14-teacher-dashboard.png`, `16-student-dashboard.png`, `19-student-change-password.png`, `20-access-denied-403.png` |

---

## 2. Non-Functional Requirements & BTEC Assessment Criteria (LO3 & LO4)

| Tiêu chí / NFR | Yêu cầu cụ thể | Bằng chứng triển khai trong SIMS | Kiểm thử & Xác minh | Ảnh chụp bằng chứng |
| :--- | :--- | :--- | :--- | :--- |
| **NFR Scalability & P5 (Large Dataset Processing)** | Xử lý tập dữ liệu CSV lớn, mở rộng theo số lượng SV/môn học | `EfBatchCsvImportService` đọc stream `IAsyncEnumerable<T>` bộ nhớ `O(1)`, khử trùng `HashSet` `O(n)`, commit batch `1,000` dòng/transaction; phân trang cấp SQL (`Skip`/`Take`, `20/50/100` dòng/trang, sort) cho `/Students` và `/AuditLog` qua `StudentQueryService` & `AuditLogService`; Export CSV dạng streaming (`AsAsyncEnumerable`); trang `/Imports` tạo CSV mẫu `10,000` dòng và hiển thị Elapsed ms, Rows/sec, Peak Memory Delta (MB) | `DatabaseWorkflowIntegrationTests.BatchCsvImport_*` (1,255 rows), `ScalabilityIntegrationTests` (45-row DB pagination, 26-row audit pagination, streaming CSV export, **10,000-row full MVC upload**) | `04-admin-imports-10k.png`, `05-admin-students-paginated.png`, `11-admin-audit-log.png` |
| **NFR Performance & M3 (GoF Decorator)** | Đáp ứng nhanh khi truy vấn lặp lại | GoF Decorator `CachingStudentRepository` bọc ngoài `EfStudentRepository` bằng `IMemoryCache`, tự hủy cache khi ghi/chấm điểm; trang `/Benchmark` đo Cold DB Read vs Warm Cache Hit + biểu đồ Chart.js & hệ số tăng tốc | `CachingStudentRepositoryTests` (Unit), `DatabaseWorkflowIntegrationTests.CachingDecorator_*`, `MvcPagesAndRestApiTests.RestApi_Imports_And_AuditLogs_And_Benchmark_*` | `12-admin-benchmark.png` |
| **NFR Security** | Bảo vệ dữ liệu nhạy cảm & toàn vẹn phân quyền | Hash mật khẩu PBKDF2, Account Lockout sau 5 lần sai, HttpOnly/SameSite Cookie, CSRF tokens, đổi mật khẩu yêu cầu mật khẩu cũ, server-side ownership (bỏ qua `StudentId` giả mạo từ form), ẩn nút demo quick-fill ở Production, bảo vệ Swagger và `/api/*` (`401`/`403`) | `AuthenticationAndAuthorizationTests`, `SecurityAndDepartmentsTests`, `GradesIntegrationTests` | `01-login.png`, `09-admin-users.png`, `19-student-change-password.png`, `20-access-denied-403.png` |
| **NFR Usability & Accessibility (WCAG 2.1 AA)** | Dễ dùng cho nhiều đối tượng; hỗ trợ tiếp cận người khuyết tật | Hệ Design Tokens 3 tầng (`tokens.css` / `site.css`, nền giấy sáng ấm `#F7F4EE`, tương phản Academic Teal `#0F766E >= 5.1:1`, khóa `color-scheme: only light`), `Skip to main content`, vòng `:focus-visible`, `aria-live="polite"/"assertive"`, `<label for>` chuẩn, `aria-label` + bảng dữ liệu văn bản thay thế (`<details>`) cho toàn bộ biểu đồ Chart.js trên cả 3 Dashboard, empty states kèm nút CTA | `SecurityAndDepartmentsTests.Login_DemoQuickFillButtons_*` (kiểm tra `Skip to main content`), `unslop-writing` & CSS static audit (`0` violations) | `01-login.png`, `03-admin-dashboard.png`, `14-teacher-dashboard.png`, `16-student-dashboard.png` |
| **NFR Reliability & Clean Architecture (`M3`)** | Ổn định, dễ bảo trì, không trộn tầng | Zero sửa đổi trong `SIMS.Domain` & `SIMS.Application`; zero `SimsDbContext` trong Controllers; giao dịch DB rollback an toàn khi batch import lỗi; chuyển đổi SQLite ↔ SQL Server qua `appsettings.json` không sửa code | `dotnet build` (`0 Error(s)`), toàn bộ `131/131` tests pass | `03-admin-dashboard.png`, `13-admin-swagger.png` |
| **P6, P7, M4, D2 (Automated Testing & Evidence)** | Thực thi bộ kiểm thử tự động đầy đủ & cung cấp ảnh chụp số test pass | **60 Unit Tests** (`xUnit` + `Moq` + `FluentAssertions`: Entities, Validators, Strategy, Factory, Decorator, Observer, CSV Parser, `GradeScale`) + **71 Integration Tests** (`WebApplicationFactory<Program>` + SQLite In-Memory: CRUD, Strategy/Observer DB, Identity, RBAC, Ownership, Grades, Pagination, Export, 10k Import, ChangePassword, Departments) | **131 / 131 Passed (100% Pass Rate, 0 Failed, 0 Skipped)** | `21-dotnet-test-results.png` |

---

## 3. Danh mục 21 Ảnh chụp Bằng chứng (`project/screenshots/`)

| STT | Tệp ảnh | Nội dung màn hình |
| :---: | :--- | :--- |
| 01 | `01-login.png` | Trang đăng nhập 2 cột (nút điền nhanh demo ở môi trường Development) |
| 02 | `02-register.png` | Trang đăng ký 2 cột (chỉ cho chọn Student / Teacher, dropdown Department từ DB) |
| 03 | `03-admin-dashboard.png` | Admin Dashboard với 2 biểu đồ Chart.js (Sĩ số học phần & Phân bố SV theo khoa) + Audit feed |
| 04 | `04-admin-imports-10k.png` | Kết quả import 10,000 dòng CSV streaming kèm Elapsed ms, Rows/sec, Peak memory delta (MB) |
| 05 | `05-admin-students-paginated.png` | Danh sách Students sau khi import 10,000 dòng: phân trang cấp DB (`Page 1 of 501`, `10,005` total), sort, Export CSV, avatar monogram |
| 06 | `06-admin-courses.png` | Quản lý Courses kèm giảng viên phụ trách, sĩ số, nút Roster/Edit/Delete |
| 07 | `07-admin-departments.png` | Quản lý bảng Departments trong DB kèm số lượng Students/Courses/Teachers từng khoa |
| 08 | `08-admin-teachers.png` | Quản lý danh sách Teachers kèm các môn được phân công |
| 09 | `09-admin-users.png` | Quản lý tài khoản Identity (đổi vai trò Admin/Teacher/Student, khóa/mở khóa tài khoản) |
| 10 | `10-admin-grades.png` | Bảng tổng hợp Academic Records & Grades (lọc học kỳ/môn học + Export CSV) |
| 11 | `11-admin-audit-log.png` | Nhật ký GoF Observer Audit Log có lọc loại sự kiện và phân trang DB |
| 12 | `12-admin-benchmark.png` | Cache Benchmark (GoF Decorator vs EF Core DB) kèm biểu đồ Chart.js & hệ số tăng tốc |
| 13 | `13-admin-swagger.png` | Giao diện Swagger / OpenAPI (được bảo vệ chỉ cho Admin) |
| 14 | `14-teacher-dashboard.png` | Teacher Dashboard (`TCH-001`) kèm biểu đồ sĩ số các lớp dạy và danh sách SV trong lớp |
| 15 | `15-teacher-roster-grading.png` | Course Roster `PROG101` của Teacher kèm form chấm/cập nhật điểm (`0–100`) và nút Export Roster CSV |
| 16 | `16-student-dashboard.png` | Student Dashboard (`SV2026001`) kèm biểu đồ điểm học tập Chart.js, danh sách môn đang học và hồ sơ cá nhân |
| 17 | `17-student-transcript.png` | Bảng điểm cá nhân (Transcript) theo học kỳ với GPA tự tính theo tín chỉ |
| 18 | `18-student-enrollments-strategy.png` | Trang đăng ký/hủy học phần của Student hiển thị chi tiết kết quả 3 luật Strategy (Department / Capacity / GPA) |
| 19 | `19-student-change-password.png` | Trang đổi mật khẩu cá nhân (`/Account/ChangePassword`) |
| 20 | `20-access-denied-403.png` | Trang từ chối truy cập `403 Forbidden` khi Student truy cập trang Admin `/Users` |
| 21 | `21-dotnet-test-results.png` | Kết quả terminal `dotnet test` hiển thị **131 / 131 tests passed** (`60` Unit + `71` Integration) |
