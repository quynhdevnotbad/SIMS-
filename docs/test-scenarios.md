# SIMS — Kịch bản kiểm thử điều kiện và đợt đăng ký khóa học

Tài liệu này lưu các kịch bản kiểm thử dùng với dữ liệu khởi tạo mặc định (đã tách khỏi giao diện người dùng cuối tại `/Enrollments`).

## 1. Dữ liệu khởi tạo mặc định (Development)

| Mã sinh viên | Họ và tên | Khoa | GPA | Ghi chú kiểm thử |
| :--- | :--- | :--- | :---: | :--- |
| `SV2026001` | Nguyễn Minh Khôi | `DEP-CS` | 3.85 | Đã đăng ký sẵn `PROG101` (`student@sims.local`) |
| `SV2026002` | Nguyễn Văn An | `DEP-CS` | 3.45 | Đủ tất cả điều kiện đăng ký `PROG101` / `ARCH202` |
| `SV2026003` | Trần Thị Mai | `DEP-BUS` | 3.30 | Khác khoa khi thử đăng ký `PROG101` (`DEP-CS`) |
| `SV2026004` | Phạm Hoàng Long | `DEP-CS` | 3.60 | Dùng kiểm tra trường hợp hết chỗ sau khi `PROG101` đầy (2/2) |
| `SV2026005` | Vũ Minh Đức | `DEP-CS` | 1.65 | Không đạt mức GPA tối thiểu (`< 2.00`) |

## 2. Các kịch bản kiểm thử 3 điều kiện đăng ký

1. **Đạt đủ cả 3 điều kiện:** `SV2026002` -> `PROG101` (cùng `DEP-CS`, còn chỗ `1/2`, GPA `3.45 >= 2.00`) -> Đăng ký thành công.
2. **Không đạt GPA tối thiểu:** `SV2026005` -> `PROG101` (GPA `1.65 < 2.00`) -> Bị từ chối kèm lý do điểm GPA.
3. **Không đúng khoa:** `SV2026003` (`DEP-BUS`) -> `PROG101` (`DEP-CS`) -> Bị từ chối kèm lý do khác khoa.
4. **Hết chỗ trống:** Sau khi `SV2026002` đăng ký `PROG101` (sĩ số đạt `2/2`), thử đăng ký `SV2026004` -> `PROG101` -> Bị từ chối vì khóa học đã đầy.

## 3. Các kịch bản kiểm thử đợt đăng ký và ghi đè quản trị

1. **Đợt đăng ký đang mở:** Đợt `Đăng ký khóa học đợt 1` đang bật và ngày hiện tại (GMT+7) nằm trong khoảng `[Ngày bắt đầu, Ngày kết thúc]` (mở từ 7 ngày trước đến 30 ngày sau) -> Sinh viên tự đăng ký (`ARCH202`) và hủy đăng ký của chính mình.
2. **Ngoài đợt đăng ký:** Tắt đợt đang mở (hoặc chỉ còn đợt `Đăng ký khóa học đợt 2` đã kết thúc 7 ngày trước) -> Sinh viên chỉ xem được khóa học đã xếp, ẩn biểu mẫu đăng ký/nút hủy và mọi yêu cầu POST đăng ký/hủy từ sinh viên bị máy chủ từ chối.
3. **Quản trị viên xếp lớp và ghi đè:** Quản trị viên xếp lớp bất cứ lúc nào kể cả ngoài đợt; có thể chọn ghi đè điều kiện kèm lý do bắt buộc (lưu vào Nhật ký hoạt động).
