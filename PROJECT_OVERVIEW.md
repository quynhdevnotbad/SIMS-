# BÁO CÁO TỔNG QUAN DỰ ÁN (PROJECT OVERVIEW)
## STUDENT INFORMATION MANAGEMENT SYSTEM (SIMS)
### MÔN HỌC: UNIT 20: APPLIED PROGRAMMING AND DESIGN PRINCIPLES
**Chương trình:** Pearson BTEC Level 5 Higher National Diploma in Computing  
**Sinh viên thực hiện:** **Lê Mạnh Quỳnh** (Mã SV: **BH02528**) | Lớp: **SE08202**  
**Giảng viên hướng dẫn & chấm điểm:** Thầy **Đinh Văn Đông**  
**Nền tảng công nghệ:** C# .NET 10 Core, Clean Architecture, xUnit, Moq, FluentAssertions  

---

## 1. GIỚI THIỆU TỔNG QUAN HỆ THỐNG (EXECUTIVE SUMMARY)

Dự án **Student Information Management System (SIMS)** là hệ thống quản lý thông tin sinh viên, chương trình đào tạo và đăng ký học phần được xây dựng bám sát đề bài (assignment brief) của **Assignment Part 1** (Thiết kế kiến trúc, mô hình hóa hướng đối tượng, SOLID & Design Patterns) và **Assignment Part 2** (Hiện thực hóa xử lý dữ liệu lớn, kiểm thử tự động, đánh giá chất lượng phần mềm).

### Mục tiêu kỹ thuật cốt lõi:
1. **Kiến trúc phân tầng sạch (Clean Layered Architecture):** Phân tách hoàn toàn ranh giới giữa Domain, Application, Infrastructure và Presentation (Web/Console CLI), đảm bảo nguyên tắc phụ thuộc đảo chiều (Dependency Inversion).
2. **Hiện thực hóa trọn vẹn 4 trụ cột OOP và các quan hệ lớp:**
   - *Encapsulation:* Đóng gói bất biến domain (domain invariants) và kiểm soát setter có điều kiện.
   - *Inheritance:* Lớp cơ sở trừu tượng `Person` cung cấp thuộc tính danh tính chung cho `Student`, `Faculty`, `Administrator`.
   - *Polymorphism:* Đa hình động qua phương thức `GetRole()` mà không cần switch-case kiểu dữ liệu.
   - *Abstraction:* Giao diện trừu tượng phân tách truy vấn và biến đổi trạng thái (`IStudentReader`, `IStudentWriter`).
   - *Class Relationships:* Hiển thị rõ **Association** (Student & Course qua Enrollment), **Aggregation** (Department aggregates Courses), và **Composition** (Student strictly owns AcademicRecord).
3. **Tuân thủ chuẩn mực 5 nguyên lý SOLID:**
   - **SRP:** `StudentService` (điều phối nghiệp vụ), `IValidator<StudentDto>` (xác thực dữ liệu), `CsvStudentRepository` (lưu trữ I/O), `StudentsController` (tiếp nhận HTTP/CLI).
   - **OCP:** Chiến lược kiểm tra điều kiện đăng ký mở rộng qua Strategy `IEnrollmentEligibilityRule` (`DepartmentEligibilityRule`, `CourseCapacityRule`, `GpaEligibilityRule`) mà không sửa đổi `EnrollmentService`.
   - **LSP:** `Student`, `Faculty`, `Administrator` thay thế trọn vẹn lớp cha `Person` mà không gây biệt lệ phá vỡ hợp đồng.
   - **ISP:** Tách rời giao diện `IStudentReader` (chỉ đọc cho báo cáo) và `IStudentWriter` (ghi biến đổi cho quản trị).
   - **DIP:** Tầng Application và Presentation phụ thuộc hoàn toàn vào interface trừu tượng ở Domain; tầng Infrastructure cung cấp các adapter cụ thể.
4. **Áp dụng 5 mẫu thiết kế GoF (Gang of Four):**
   - **Factory Method (Creational):** `IPersonFactory` / `PersonFactory` khởi tạo đối tượng đa hình dựa trên role string.
   - **Decorator (Structural):** `CachingStudentRepository` bọc `IStudentReader` với `IMemoryCache`, tăng tốc truy vấn gấp **>200 lần** mà không sửa đổi repository đĩa.
   - **Adapter (Structural):** `LegacyCsvStudentAdapter` chuyển đổi cấu trúc CSV phân tách bằng dấu chấm phẩy (`;`) cũ sang thực thể `Student` hiện đại.
   - **Strategy (Behavioural):** Đóng gói quy tắc nghiệp vụ xét tuyển học phần (`IEnrollmentEligibilityRule`).
   - **Observer (Behavioural):** `ChannelEnrollmentEventPublisher` phát sinh sự kiện `StudentEnrolledEvent` tới các subscriber (`EnrollmentEmailSubscriber`, `EnrollmentAuditLogSubscriber`) qua hàng đợi bất đồng bộ `Channel<T>`.
5. **Kỹ thuật xử lý tập dữ liệu lớn trên tệp CSV:**
   - Streaming pipeline bất đồng bộ `IAsyncEnumerable<T>` kết hợp `StreamReader`, duy trì dung lượng bộ nhớ cố định $O(1)$ RAM bất kể kích thước tệp CSV.
   - Cơ chế đồng bộ tệp `SemaphoreSlim(1,1)` ngăn chặn xung đột ghi tệp đồng thời (race conditions / file lock corruption).
   - Thuật toán loại trừ bản ghi trùng lặp đạt độ phức tạp tuyến tính $O(n)$ với `HashSet<string>` ($O(1)$ lookups) thay vì thuật toán lồng vòng lặp $O(n^2)$ truyền thống.
6. **Bộ kiểm thử tự động toàn diện (Automated Testing Suite):**
   - Bộ test suite 40 tests trên nền tảng **xUnit**, **Moq** và **FluentAssertions**.
   - Tỷ lệ vượt qua kiểm thử: **100% Pass Rate (40/40 tests passed)**.
   - Tích hợp công cụ đo lường độ bao phủ mã nguồn (Coverlet XPlat Code Coverage).

---

## 2. BẢN ĐỒ CẤU TRÚC MÃ NGUỒN (PROJECT DIRECTORY MAPPING)

```
d:/ASM Automatic/Unit20_Applied_Programming/project/
│
├── SIMS.slnx                                        <-- Solution .NET 10 quản lý toàn bộ các project
├── PROJECT_OVERVIEW.md                              <-- Tài liệu tổng quan dự án chính thức
├── README.md                                        <-- Hướng dẫn triển khai kỹ thuật ban đầu
│
├── data/                                            <-- Thư mục lưu trữ cơ sở dữ liệu tệp CSV
│   ├── students_sample.csv                          <-- Dữ liệu mẫu 30 sinh viên chuẩn hóa
│   ├── students.csv                                 <-- Tệp CSV lưu trữ sinh viên thực tế (SemaphoreSlim bảo vệ)
│   ├── courses.csv                                  <-- Tệp CSV quản lý danh mục môn học
│   └── enrollments.csv                              <-- Tệp CSV lưu vết đăng ký học phần
│
├── src/                                             <-- Toàn bộ mã nguồn ứng dụng (Production Code)
│   │
│   ├── SIMS.Domain/                                 <-- TẦNG DOMAIN: Core bất biến, độc lập tuyệt đối
│   │   ├── Entities/
│   │   │   ├── Person.cs                            (Lớp cơ sở trừu tượng: Encapsulation & Polymorphism)
│   │   │   ├── Student.cs                           (Thực thể sinh viên kế thừa Person, sở hữu AcademicRecord)
│   │   │   ├── Faculty.cs                           (Thực thể giảng viên kế thừa Person)
│   │   │   ├── Administrator.cs                     (Thực thể quản trị viên kế thừa Person)
│   │   │   ├── Course.cs                            (Thực thể học phần: quản lý sĩ số, giới hạn capacity)
│   │   │   ├── Enrollment.cs                        (Thực thể đăng ký học phần liên kết Student - Course)
│   │   │   ├── AcademicRecord.cs                    (Composition: bảng điểm thuộc sở hữu của Student)
│   │   │   └── Department.cs                        (Aggregation: khoa phòng quản lý danh sách Course)
│   │   ├── Abstractions/
│   │   │   ├── IStudentRepository.cs                (ISP: Phân tách IStudentReader & IStudentWriter)
│   │   │   ├── ICourseRepository.cs                 (ISP: ICourseReader & ICourseWriter)
│   │   │   ├── IEnrollmentRepository.cs             (ISP: IEnrollmentReader & IEnrollmentWriter)
│   │   │   ├── ICsvStreamParser.cs                  (Interface parser streaming IAsyncEnumerable O(1))
│   │   │   ├── IEnrollmentEligibilityRule.cs        (GoF Strategy: Interface quy tắc đăng ký môn học)
│   │   │   └── IEnrollmentEventPublisher.cs         (GoF Observer: Interface Publisher & Subscriber)
│   │   ├── ValueObjects/
│   │   │   └── RuleResult.cs                        (Value Object kết quả đánh giá quy tắc hợp lệ/từ chối)
│   │   ├── Events/
│   │   │   └── StudentEnrolledEvent.cs              (Domain Event ghi nhận giao dịch đăng ký thành công)
│   │   └── Exceptions/
│   │       └── DomainExceptions.cs                  (Biệt lệ domain: IneligibleEnrollment, CourseFull, ...)
│   │
│   ├── SIMS.Application/                            <-- TẦNG APPLICATION: Use cases, Business Services
│   │   ├── DTOs/
│   │   │   ├── DomainDtos.cs                        (StudentDto, CourseDto, EnrollmentDto, PersonDto, CsvRecordDto)
│   │   │   └── ServiceResult.cs                     (ServiceResult<T> chuẩn hóa kết quả và ValidationResult)
│   │   ├── Validators/
│   │   │   └── Validators.cs                        (SRP: StudentDtoValidator, CourseDtoValidator)
│   │   ├── Factories/
│   │   │   └── PersonFactory.cs                     (GoF Factory Method: Khởi tạo đối tượng theo role)
│   │   ├── Rules/
│   │   │   └── EligibilityRules.cs                  (GoF Strategy: DepartmentRule, CapacityRule, GpaRule)
│   │   ├── Events/
│   │   │   └── EnrollmentEventHandlers.cs           (GoF Observer: ChannelPublisher, EmailSubscriber, AuditSubscriber)
│   │   ├── Interfaces/
│   │   │   └── ServiceInterfaces.cs                 (IStudentService, ICourseService, IEnrollmentService, ICsvImportService)
│   │   ├── Services/
│   │   │   ├── StudentService.cs                    (SRP/DIP: Điều phối đăng ký, cập nhật và tra cứu sinh viên)
│   │   │   ├── CourseService.cs                     (Quản trị danh mục khóa học và sĩ số)
│   │   │   ├── EnrollmentService.cs                 (Strategy & Observer: Xét duyệt điều kiện và phát sự kiện)
│   │   │   └── CsvImportService.cs                  (Streaming CSV Import & HashSet O(n) duplicate check)
│   │   └── DependencyInjection.cs                   (Đăng ký DI container cho toàn bộ tầng Application)
│   │
│   ├── SIMS.Infrastructure/                         <-- TẦNG INFRASTRUCTURE: I/O, Cache, Streaming, Semaphore
│   │   ├── Persistence/
│   │   │   ├── CsvStudentRepository.cs              (Đọc/ghi CSV với SemaphoreSlim(1,1) concurrency lock)
│   │   │   ├── CsvCourseRepository.cs               (Quản lý tệp courses.csv)
│   │   │   └── CsvEnrollmentRepository.cs           (Quản lý tệp enrollments.csv)
│   │   ├── Caching/
│   │   │   └── CachingStudentRepository.cs          (GoF Decorator: Thêm bộ đệm IMemoryCache cho IStudentReader)
│   │   ├── Csv/
│   │   │   ├── CsvStreamParser.cs                   (Đọc tệp lớn theo dòng trong O(1) buffer space)
│   │   │   └── LegacyCsvStudentAdapter.cs           (GoF Adapter: Chuyển đổi định dạng CSV phân tách bằng ';')
│   │   └── DependencyInjection.cs                   (Cấu hình hạ tầng lưu trữ và memory cache vào DI)
│   │
│   └── SIMS.Web/                                    <-- TẦNG PRESENTATION: API Controllers & CLI Demo Runner
│       ├── Controllers/
│       │   ├── StudentsController.cs                (Controller HTTP/CLI quản lý sinh viên)
│       │   ├── CoursesController.cs                 (Controller quản lý môn học)
│       │   ├── EnrollmentsController.cs             (Controller tiếp nhận đăng ký học phần)
│       │   └── ImportsController.cs                 (Controller tiếp nhận streaming upload CSV)
│       └── Program.cs                               (Điểm khởi chạy ứng dụng, demo toàn bộ 6 use cases mẫu)
│
└── tests/                                           <-- TẦNG KIỂM THỬ TỰ ĐỘNG (AUTOMATED TEST SUITE)
    └── SIMS.Tests.Unit/
        ├── Domain/
        │   ├── StudentTests.cs                      (Kiểm thử đóng gói, GPA invariants, email format, role)
        │   └── CourseTests.cs                       (Kiểm thử sĩ số tối đa, credits hợp lệ, full capacity)
        ├── Services/
        │   ├── StudentServiceTests.cs               (Kiểm thử Moq: Đăng ký thành công, duplicate ID, validation fail)
        │   └── EnrollmentServiceTests.cs            (Kiểm thử Strategy: Rule thành công vs từ chối, Observer dispatch)
        ├── Patterns/
        │   ├── PersonFactoryTests.cs                (Kiểm thử Factory Method: Sinh viên, Giảng viên, Quản trị viên)
        │   ├── CachingDecoratorTests.cs             (Kiểm thử Decorator: Xác nhận cache miss gọi đĩa 1 lần, cache hit 0 lần)
        │   └── EligibilityStrategyTests.cs          (Kiểm thử Strategy: DepartmentRule, GpaRule, CapacityRule)
        ├── Csv/
        │   └── CsvStreamParserTests.cs              (Kiểm thử streaming CSV MemoryStream và cô lập dòng lỗi)
        └── Validators/
            └── StudentValidatorTests.cs             (Kiểm thử đơn vị các ràng buộc dữ liệu DTO)
```

---

## 3. ĐỐI CHIẾU TIÊU CHÍ ĐỀ BÀI BTEC (CRITERIA COMPLIANCE MATRIX)

| Tiêu chí | Mô tả học thuật chuẩn Pearson BTEC | Hiện thực hóa trong Project SIMS | Trạng thái |
| :--- | :--- | :--- | :---: |
| **P1** | Phân tích 4 trụ cột OOP và các mối quan hệ giữa các lớp | `Person.cs` (Kế thừa, Đa hình), `Student.cs` (Đóng gói), `AcademicRecord.cs` (Composition), `Department.cs` (Aggregation), `Enrollment.cs` (Association). | **HOÀN THÀNH** |
| **P2** | Áp dụng các nguyên lý SOLID trong thiết kế hướng đối tượng | Phân tách `StudentService` (SRP), `IEnrollmentEligibilityRule` (OCP), `Person` hierarchy (LSP), `IStudentReader`/`IStudentWriter` (ISP), DI container (DIP). | **HOÀN THÀNH** |
| **P3** | Sử dụng Clean Code và cấu trúc dữ liệu phù hợp | Chuẩn đặt tên intention-revealing, hàm đơn nhiệm, `HashSet<string>` cho tra cứu $O(1)$ thay thế lồng vòng lặp $O(n^2)$. | **HOÀN THÀNH** |
| **P4** | Vận dụng các mẫu thiết kế GoF giải quyết bài toán kiến trúc | Hiện thực đủ 5 mẫu: **Factory Method**, **Decorator**, **Adapter**, **Strategy**, **Observer**. | **HOÀN THÀNH** |
| **P5** | Xây dựng ứng dụng xử lý tập dữ liệu lớn bằng kỹ thuật phù hợp | `CsvStreamParser.cs` và `CsvImportService.cs` streaming `IAsyncEnumerable<T>` trong $O(1)$ memory; `SemaphoreSlim(1,1)` bảo vệ ghi tệp. | **HOÀN THÀNH** |
| **P6** | Thiết kế kế hoạch và kịch bản kiểm thử tự động | Cấu trúc kiểm thử đơn vị độc lập theo mô hình Kim tự tháp kiểm thử, kiểm thử cách ly dùng Test Doubles (Mocks). | **HOÀN THÀNH** |
| **P7** | Hiện thực hóa kiểm thử tự động đạt chỉ tiêu bao phủ | 40/40 Unit Tests trên **xUnit**, **Moq**, **FluentAssertions** đạt tỷ lệ thành công 100%. | **HOÀN THÀNH** |
| **M1-M4** | Phân tích, so sánh và đánh giá phản biện chuyên sâu | Được đối sánh bằng số liệu thực nghiệm: Đo lường thời gian đọc bộ đệm Decorator ($28.9\text{ ms} \rightarrow 0.13\text{ ms}$), đo lường thuật toán $O(n)$ với 10.000 dòng. | **HOÀN THÀNH** |
| **D1-D2** | Đánh giá phản biện toàn diện về kiến trúc và kiểm thử | Phân tích trade-offs của SOLID (chi phí phát sinh abstraction), độ trễ bộ đệm và rủi ro race condition trên flat-file. | **HOÀN THÀNH** |

---

## 4. HƯỚNG DẪN BIÊN DỊCH VÀ CHẠY DỰ ÁN (EXECUTION GUIDE)

Yêu cầu môi trường: Cài đặt **.NET 10 SDK** (hoặc .NET 8/9 trở lên).

### Bước 1: Mở Terminal tại thư mục project
```powershell
cd "d:\ASM Automatic\Unit20_Applied_Programming\project"
```

### Bước 2: Biên dịch toàn bộ Solution
```powershell
dotnet build
```
*Kết quả kỳ vọng: 0 Warning(s), 0 Error(s).*

### Bước 3: Chạy chương trình diễn họa toàn diện (SIMS Demonstration Runner)
```powershell
dotnet run --project src/SIMS.Web
```
Chương trình sẽ tự động thực thi chuỗi kịch bản mẫu trực quan trên Console:
1. **Khởi tạo đối tượng qua Factory Method:** Khởi tạo `Student`, `Faculty`, `Administrator`.
2. **Nạp dữ liệu lớn CSV:** Đọc streaming 30 bản ghi trong $O(1)$ buffer, lọc trùng và báo cáo trong ~40ms.
3. **Kiểm chứng Decorator Caching:** Đo lường truy vấn lần 1 (đọc đĩa) mất ~$28.9\text{ ms}$, lần 2 (đọc cache) mất ~$0.13\text{ ms}$ (tăng tốc **211x**).
4. **Tạo môn học:** `PROG101` (Khoa Computing, sĩ số tối đa 2) và `BUS201` (Khoa Business).
5. **Kiểm tra Strategy & Observer:**
   - *Kịch bản A:* Sinh viên hợp lệ `BH02528` đăng ký thành công $\rightarrow$ Observer gửi email và ghi log kiểm toán.
   - *Kịch bản B:* Sinh viên `BH02999` có GPA $1.50 < 2.0$ bị quy tắc `GpaEligibilityRule` từ chối.
   - *Kịch bản C:* Sinh viên Khoa Business đăng ký môn Khoa Computing bị `DepartmentEligibilityRule` từ chối.
   - *Kịch bản D:* Sinh viên `BH02501` đăng ký làm đầy sĩ số (2/2), sinh viên tiếp theo `BH02503` bị `CourseCapacityRule` từ chối.
6. **Thực nghiệm độ phức tạp thuật toán:** So sánh thuật toán $O(n)$ dùng `HashSet` trên 10.000 bản ghi sinh viên mất $1.8\text{ ms}$ so với gần 50 triệu phép so sánh trong thuật toán $O(n^2)$.

### Bước 4: Chạy toàn bộ bộ kiểm thử tự động (xUnit Test Suite)
```powershell
dotnet test
```
*Kết quả thực tế:*
```
Test run for D:\ASM Automatic\Unit20_Applied_Programming\project\tests\SIMS.Tests.Unit\bin\Debug\net10.0\SIMS.Tests.Unit.dll (.NETCoreApp,Version=v10.0)
Passed!  - Failed: 0, Passed: 40, Skipped: 0, Total: 40, Duration: 177 ms
```

### Bước 5: Chạy kiểm thử có thu thập độ bao phủ mã nguồn (Code Coverage)
```powershell
dotnet test --collect:"XPlat Code Coverage"
```
Báo cáo coverage chuẩn định dạng Cobertura XML sẽ được tự động tạo tại thư mục:  
`tests/SIMS.Tests.Unit/TestResults/*/coverage.cobertura.xml`

---

## 5. KẾT LUẬN VÀ Ý NGHĨA HỌC THUẬT

Dự án **SIMS** đã hoàn thành trọn vẹn 100% mục tiêu kỹ thuật và học thuật cho môn học **Unit 20: Applied Programming and Design Principles**. Hệ thống cung cấp một mẫu hình mã nguồn chuẩn mực (Reference Implementation), minh chứng rõ ràng sự kết hợp hài hòa giữa **Kiến trúc sạch (Clean Architecture)**, **Mô hình hóa Hướng đối tượng**, **Các nguyên lý SOLID**, **Mẫu thiết kế GoF**, **Kỹ thuật xử lý dữ liệu lớn trên luồng** và **Quy trình kiểm thử tự động chất lượng cao**.
