# Kế hoạch và tiến độ

Hạn nộp: **22/12/2026**. Làm lần lượt từng giai đoạn, không làm trước giai đoạn sau.

Thiết kế: [architecture.md](architecture.md). Quy tắc: [coding_rule.md](coding_rule.md). Phạm vi: [system_design.md](system_design.md).

## Tổng quan

| Giai đoạn | Ngày dự kiến | Nội dung | Tối thiểu (giờ) | Trạng thái |
| --- | --- | --- | --- | --- |
| 0 | 17/12 | Chốt giả định, viết lại tài liệu, khởi tạo git | 1 | Xong |
| 1 | 18/12 | Khung dự án, database, migration, seed data, `/health` | 4 | Chờ review |
| 2 | 19/12 | API đặt lịch và xem lịch, xử lý lỗi, log | 5 | Chưa làm |
| 3 | 20/12 | Bộ test đầy đủ, gồm test đồng thời | 5,5 | Chưa làm |
| 4 | 21/12 | Đóng gói Docker, README, System Design Document, bản tiếng Anh | 6,5 | Chưa làm |
| 5 | 22/12 | Quay video, kiểm tra lần cuối, nộp bài | 4 | Chưa làm |
| | | **Tổng** | **26** | |

Số giờ là mức tối thiểu, đã gồm thời gian chủ repo review và commit, chưa gồm thời gian dự phòng. Chi tiết:

| Giai đoạn | Phân bổ |
| --- | --- |
| 0 | Review tài liệu, commit: 1 |
| 1 | Solution và cấu hình: 0,5. Docker Compose và PostgreSQL: 0,5. Entity và DbContext: 1. Migration có exclusion constraint: 1. Seed data: 0,5. `/health`: 0,5 |
| 2 | Kiểm tra request và `SchedulingRules`: 1,5. `BookingService` có khóa và tải ứng viên: 2. Endpoint và ProblemDetails: 0,5. Correlation id và log: 0,5. Swagger và thử bằng cURL: 0,5 |
| 3 | Hạ tầng test, gồm Testcontainers và database có sẵn: 2. Unit test `SchedulingRules`: 1,5. Integration test: 1. Test đồng thời: 1 |
| 4 | `Dockerfile` và compose đầy đủ: 1. README và ví dụ cURL: 1,5. AI Collaboration Narrative: 1. System Design Document: 1,5. Bản tiếng Anh: 1,5 |
| 5 | Kịch bản video: 1. Quay và dựng: 2. Kiểm tra và nộp: 1 |

Rủi ro làm vượt thời gian:

- **Môi trường:** VM không kết nối được, hoặc Docker qua SSH gặp lỗi. Có thể mất thêm 1–2 giờ.
- **Test đồng thời:** kết quả không ổn định giữa các lần chạy, phải tìm nguyên nhân. Có thể mất thêm 1–2 giờ.
- **Video:** quay lại nhiều lần. Có thể mất thêm 1–2 giờ.

## Giai đoạn 0: Tài liệu và git

- [x] Chốt giả định nghiệp vụ trong `system_design.md`
- [x] Viết lại `architecture.md` và `coding_rule.md` cho dự án này
- [x] Lập kế hoạch này
- [x] `git init`, nhánh `main`
- [x] `.gitignore`, bỏ qua cả `docs/vi/my_progress.md`
- [x] Chủ repo review tài liệu, rồi commit

## Giai đoạn 1: Khung dự án và database

- [x] Bật VM, kiểm tra `docker context` `lab` kết nối được. Dừng các container của lab cũ vì trùng cổng `5432` và `8080`
- [x] Solution, `src/Scheduler.Api`, `tests/Scheduler.UnitTests`, `tests/Scheduler.IntegrationTests`, `.editorconfig`, `.gitattributes`, `Directory.Build.props`, `dotnet-ef` dạng local tool
- [x] `docker-compose.yml` có PostgreSQL `18.7`, `.env.example`
- [x] Entity, `SchedulerDbContext`, cấu hình tên `snake_case`
- [x] Migration đầu tiên: bảng, check constraint, extension `btree_gist`, ba exclusion constraint
- [x] Seed data
- [x] `GET /health` kiểm tra kết nối database

Kiểm tra xong khi:

- `dotnet build` không có cảnh báo.
- Migration chạy được trên database trống. `\d appointments` trong `psql` thấy đủ ba exclusion constraint.
- `GET /health` trả `200`. Tắt PostgreSQL thì trả `503`.

Kết quả kiểm tra (17/12/2026):

- `dotnet build` 0 cảnh báo, `dotnet format --verify-no-changes` đạt.
- Migration chạy trên database trống, `database update 0` rồi chạy lại cũng đạt. Có đủ 3 exclusion constraint, 2 check constraint của `appointments`, extension `btree_gist`.
- Seed: 3 khách hàng, 4 xe, 2 đại lý, 4 dịch vụ, 6 technician, 14 kỹ năng, 4 bay. Id tiếp theo của mỗi bảng lớn hơn Id seed.
- Thử bằng `psql`: chèn lịch chồng giờ cùng technician, cùng bay, cùng xe đều bị chặn. Lịch sát nhau và lịch khác tài nguyên chèn được.
- `/health`: `200` khi có database, `503` khi dừng PostgreSQL, về `200` khi PostgreSQL chạy lại.

## Giai đoạn 2: API đặt lịch

- [ ] Request, response dạng `record`, kiểm tra dữ liệu đầu vào. `startTime` nhận dạng `string`, tự parse và từ chối khi thiếu offset
- [ ] `SchedulingRules`: quy tắc thời gian, chọn technician, chọn bay (logic thuần)
- [ ] `BookingService`: transaction, khóa, tải ứng viên, gọi `SchedulingRules`, lưu lịch hẹn
- [ ] `POST /api/appointments`, `GET /api/appointments/{id}`
- [ ] Kiểm tra theo thứ tự 400 → 404 → 422 → 409
- [ ] ProblemDetails kèm `code`, `correlationId`, `traceId`, xử lý exception chung
- [ ] Correlation id trong header response và log JSON
- [ ] Swagger UI

Kiểm tra xong khi: gọi bằng Swagger UI hoặc cURL ra đúng `201`, `400`, `404`, `422`, `409` và đúng `code` như bảng mã lỗi trong `architecture.md`. Log và response lỗi có cùng correlation id.

## Giai đoạn 3: Bộ test

Unit test (`Scheduler.UnitTests`, test `SchedulingRules`):

- [ ] Quy tắc thời gian, đúng `code` cho từng lý do: `INVALID_START_TIME`, `OUTSIDE_BOOKING_WINDOW`, `OUTSIDE_BUSINESS_HOURS`, kèm các mốc biên (8:00, kết thúc đúng 17:00, đúng 30 phút, đúng 30 ngày)
- [ ] Thứ tự quy tắc: request sai nhiều quy tắc cùng lúc trả về lỗi của quy tắc đứng trước
- [ ] Chọn technician: chỉ người đủ trình độ và đang hoạt động, ít lịch nhất, bằng nhau thì Id nhỏ hơn
- [ ] Chọn bay: bay trống Id nhỏ nhất
- [ ] Hai khoảng sát nhau không xung đột, chồng nhau thì xung đột

Integration test (`Scheduler.IntegrationTests`, PostgreSQL thật):

- [ ] Hạ tầng test: `WebApplicationFactory`, `FakeTimeProvider`, dọn dữ liệu giữa các test. Chọn database: có `TEST_DATABASE_CONNECTION_STRING` thì dùng database có sẵn, không có thì dùng Testcontainers
- [ ] Thử Testcontainers qua Docker context `lab`, ghi kết quả vào `architecture.md` mục 8
- [ ] `400 INVALID_REQUEST`: JSON sai, thiếu trường, `startTime` không có offset
- [ ] `404` cho xe, loại dịch vụ, đại lý, lịch hẹn không tồn tại
- [ ] `422` đi qua API với đúng `code`, gồm `SERVICE_NOT_OFFERED`
- [ ] Thứ tự 400 → 404 → 422 → 409: request vừa sai quy tắc vừa có xe không tồn tại thì nhận `404`
- [ ] Response lỗi có header `X-Correlation-Id` trùng với `correlationId` trong body
- [ ] Đặt thành công: `201`, lịch hẹn lưu đúng khách hàng, xe, technician, bay
- [ ] Bay hoặc technician hết chỗ → `409 NO_AVAILABILITY`
- [ ] Xe đã có lịch chồng giờ ở đại lý khác → `409 VEHICLE_ALREADY_BOOKED`
- [ ] Đồng thời: 100 request cùng khung giờ, số lịch thành công đúng bằng số cặp bay và technician trống, không có lịch chồng giờ trong database

Kiểm tra xong khi: `dotnet test` đạt toàn bộ, chạy lại nhiều lần vẫn đạt, với cả hai nguồn database.

## Giai đoạn 4: Đóng gói và tài liệu nộp

- [ ] `Dockerfile` cho API, `docker compose up` chạy được cả hệ thống từ máy trống
- [ ] `README.md`: build, chạy, test, ví dụ cURL, AI Collaboration Narrative
- [ ] System Design Document: sơ đồ kiến trúc, vai trò thành phần, luồng dữ liệu, công nghệ kèm lý do, observability, phần dùng GenAI trong thiết kế
- [ ] Bản tiếng Anh của tài liệu nộp trong `docs/en/`, làm khi mọi phần khác đã xong

Kiểm tra xong khi: clone repo sang thư mục mới, làm theo README từ đầu đến cuối mà không cần sửa gì.

## Giai đoạn 5: Video và nộp bài

- [ ] Kịch bản video 5–10 phút theo đề bài
- [ ] Quay demo bằng Swagger UI: đặt thành công, `409`, chạy test đồng thời
- [ ] Kiểm tra lại đủ ba sản phẩm nộp

## Nhật ký quyết định

| Ngày | Quyết định |
| --- | --- |
| 17/12/2026 | Chọn Scenario A, làm backend. Giữ .NET 8 và PostgreSQL |
| 17/12/2026 | Chống đặt trùng bằng advisory lock theo đại lý và xe, exclusion constraint làm lớp chặn cuối |
| 17/12/2026 | Bỏ mục tiêu hiệu năng và k6 khỏi phạm vi. Giữ cột `status` |
| 17/12/2026 | Client giả lập bằng Swagger UI, cURL và xUnit |
| 17/12/2026 | Bỏ endpoint xem lịch trống. Giữ cách khóa trước, lỗi `23P01` trả `500` |
| 17/12/2026 | Tách `SchedulingRules` thuần, có unit test riêng. Integration test dùng database có sẵn qua biến môi trường, không có thì dùng Testcontainers |
| 17/12/2026 | Tách mã lỗi theo từng lý do. `400` cho request không đọc được, `422` cho vi phạm quy tắc, thứ tự kiểm tra 400 → 404 → 422 → 409. Thêm `SERVICE_NOT_OFFERED`. Từ chối `startTime` thiếu offset. ProblemDetails có `correlationId` và `traceId`. Gửi lại request ghi là giới hạn đã biết |
| 17/12/2026 | Giữ VM Ubuntu làm nơi chạy Docker khi phát triển. Người chấm chạy `docker compose up` trên máy của họ |
| 17/12/2026 | Tài liệu làm việc viết tiếng Việt. Bản tiếng Anh để nộp đặt trong `docs/en/`, làm sau cùng |
