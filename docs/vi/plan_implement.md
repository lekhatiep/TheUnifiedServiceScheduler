# Kế hoạch và tiến độ

Hạn nộp: **22/12/2026**. Làm lần lượt từng giai đoạn, không làm trước giai đoạn sau.

Thiết kế: [architecture.md](architecture.md). Quy tắc: [coding_rule.md](coding_rule.md). Phạm vi: [system_design.md](system_design.md).

## Tổng quan

| Giai đoạn | Ngày dự kiến | Nội dung | Tối thiểu (giờ) | Trạng thái |
| --- | --- | --- | --- | --- |
| 0 | 17/12 | Chốt giả định, viết lại tài liệu, khởi tạo git | 1 | Xong |
| 1 | 18/12 | Khung dự án, database, migration, seed data, `/health` | 4 | Xong |
| 2 | 19/12 | API đặt lịch và xem lịch, xử lý lỗi, correlation id, log sự kiện đặt lịch, unit test `SchedulingRules` | 7 | Xong |
| 3 | 20/12 | Integration test, gồm test đồng thời, log vi phạm exclusion constraint, CI | 4,5 | Xong |
| 4 | 21/12 | Đóng gói Docker, README, System Design Document, bản tiếng Anh | 6,5 | Xong |
| 5 | 22/12 | Quay video, kiểm tra lần cuối, nộp bài | 4 | Chưa làm |
| | | **Tổng** | **27** | |

Số giờ là mức tối thiểu, đã gồm thời gian chủ repo review và commit, chưa gồm thời gian dự phòng. Chi tiết:

| Giai đoạn | Phân bổ |
| --- | --- |
| 0 | Review tài liệu, commit: 1 |
| 1 | Solution và cấu hình: 0,5. Docker Compose và PostgreSQL: 0,5. Entity và DbContext: 1. Migration có exclusion constraint: 1. Seed data: 0,5. `/health`: 0,5 |
| 2 | Request và `SchedulingRules`: 1,5. Unit test `SchedulingRules`: 1,5. `BookingService` có khóa và tải ứng viên: 2. Controller và ProblemDetails: 1. Correlation id và log JSON: 0,5. Swagger và thử bằng cURL: 0,5. Log sự kiện đặt lịch: 0,5 |
| 3 | Hạ tầng test, gồm Testcontainers và database có sẵn: 2. Integration test: 1. Test đồng thời: 1 (gồm log vi phạm exclusion constraint). GitHub Actions: 0,5 |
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

- [x] Request, response dạng `record`. Trường Id kiểu `int?` kèm `[Required]`. `startTime` nhận dạng `string`, parse trong `SchedulingRules` và từ chối khi thiếu offset
- [x] `DealershipClock`: chỗ duy nhất khai báo UTC+7 và đổi giữa UTC với giờ địa phương
- [x] `SchedulingRules`: parse `startTime`, quy tắc thời gian, chọn technician, chọn bay (logic thuần)
- [x] Unit test `SchedulingRules`, viết cùng lúc với code (xem danh sách ở giai đoạn 3 cũ, nay chuyển lên đây)
- [x] `BookingService`: transaction, khóa, tải ứng viên, gọi `SchedulingRules`, lưu lịch hẹn
- [x] `AppointmentsController` với `[ApiController]`: `POST /api/appointments`, `GET /api/appointments/{id}`
- [x] Kiểm tra theo thứ tự 400 → 404 → 422 → 409
- [x] ProblemDetails kèm `code`, `correlationId`, `traceId`, xử lý exception chung. Lỗi `400` do `[ApiController]` sinh ra (JSON sai, thiếu trường) được gán `code = INVALID_REQUEST` nếu chưa có `code`
- [x] Correlation id trong header response, trong ProblemDetails và trong log scope. Log ra dạng JSON
- [x] Log sự kiện trong `BookingService`: đặt thành công, bị từ chối kèm `Code`
- [x] Swagger UI

Kiểm tra xong khi: gọi bằng Swagger UI hoặc cURL ra đúng `201`, `400`, `404`, `422`, `409` và đúng `code` như bảng mã lỗi trong `architecture.md`. Log và response lỗi có cùng correlation id.

Kết quả kiểm tra (17/12/2026):

- `dotnet build` 0 cảnh báo, `dotnet format --verify-no-changes` đạt.
- Unit test `SchedulingRules`: 46/46 đạt.
- Script gọi API thật, 28 trường hợp, chạy 3 lần với 3 ngày khác nhau, đều đạt: đặt thành công, chọn technician ít lịch nhất và bằng nhau thì Id nhỏ hơn, chọn bay Id nhỏ nhất, kết thúc đúng 17:00, sát giờ không xung đột, đủ các mã `400`, `404`, `422`, `409`, thứ tự 404 trước 422, `GET` lịch hẹn, correlation id do client gửi được trả lại, id không an toàn bị thay.
- Dừng PostgreSQL khi API đang chạy: trả `500` dạng ProblemDetails, có header `X-Correlation-Id` và `correlationId` trong body, mọi dòng log của request có cùng `CorrelationId`.
- Log sự kiện (18/12/2026): chạy lại script 28/28 đạt trên database tạm. Có 5 dòng đặt thành công và 13 dòng từ chối, khớp số request; `CorrelationId` trong log trùng với id client gửi.
- Script thử API không nằm trong repo. Các trường hợp của nó được chuyển thành integration test ở giai đoạn 3.

Sửa sau review (18/12/2026):

- [x] Migration mới: `license_plate` duy nhất, index `(dealership_id, start_time)` thay cho index một cột `dealership_id`
- [x] Gộp hai hàm tạo `ResourceSchedule` trong `BookingService` thành một
- [x] Thêm unit test: offset khác `+07:00`, chọn bay với danh sách rỗng
- [x] Tài liệu: giới hạn đã biết của database, Id bằng 0 hoặc âm trả `404` có chủ đích
- [x] Viết lại kế hoạch test đồng thời, thêm thí nghiệm tắt khóa

Kết quả kiểm tra: build 0 cảnh báo, format đạt, unit test 48/48. Trên database tạm: migration mới chạy lên, xuống, lên lại đều đạt, chèn biển số trùng bị chặn, script thử API 28/28.

Sửa trong lúc làm:

- `[Required]` đặt trên property của record làm MVC ném exception, mọi request trả `500`. Chuyển sang đặt trên tham số constructor.
- Header `X-Correlation-Id` bị mất ở response `500` vì exception handler xóa header. Chuyển sang gắn header trong `Response.OnStarting`.
- Thêm quy tắc đặt tên PascalCase cho field `static readonly` vào `.editorconfig`.

Unit test (`Scheduler.UnitTests`, test `SchedulingRules`), làm trong giai đoạn 2:

- [x] Parse `startTime`: có offset `+07:00` và `Z` thì đạt, thiếu offset hoặc sai định dạng thì từ chối

- [x] Quy tắc thời gian, đúng `code` cho từng lý do: `INVALID_START_TIME`, `OUTSIDE_BOOKING_WINDOW`, `OUTSIDE_BUSINESS_HOURS`, kèm các mốc biên (8:00, kết thúc đúng 17:00, đúng 30 phút, đúng 30 ngày)
- [x] Thứ tự quy tắc: request sai nhiều quy tắc cùng lúc trả về lỗi của quy tắc đứng trước
- [x] Chọn technician: chỉ người đủ trình độ và đang hoạt động, ít lịch nhất, bằng nhau thì Id nhỏ hơn
- [x] Chọn bay: bay trống Id nhỏ nhất
- [x] Hai khoảng sát nhau không xung đột, chồng nhau thì xung đột

## Giai đoạn 3: Integration test

- [x] Log vi phạm exclusion constraint kèm `DealershipId`, `VehicleId`, theo bảng ở `architecture.md` mục 7

Integration test (`Scheduler.IntegrationTests`, PostgreSQL thật):

- [x] Hạ tầng test: `WebApplicationFactory`, `FakeTimeProvider`, dọn dữ liệu giữa các test. Chọn database: có `TEST_DATABASE_CONNECTION_STRING` thì dùng database có sẵn, không có thì dùng Testcontainers
- [x] GitHub Actions (`.github/workflows/ci.yml`): chạy `dotnet test` bằng Testcontainers trên máy sạch
- [x] `400 INVALID_REQUEST`: JSON sai, thiếu từng trường (`vehicleId`, `serviceTypeId`, `dealershipId`, `startTime`), `startTime` không có offset
- [x] `404` cho xe, loại dịch vụ, đại lý, lịch hẹn không tồn tại
- [x] `422` đi qua API với đúng `code`, gồm `SERVICE_NOT_OFFERED`
- [x] Thứ tự 400 → 404 → 422 → 409: request vừa sai quy tắc vừa có xe không tồn tại thì nhận `404`
- [x] Response lỗi có header `X-Correlation-Id` trùng với `correlationId` trong body
- [x] Đặt thành công: `201`, lịch hẹn lưu đúng khách hàng, xe, technician, bay
- [x] Bay hoặc technician hết chỗ → `409 NO_AVAILABILITY`
- [x] Xe đã có lịch chồng giờ ở đại lý khác → `409 VEHICLE_ALREADY_BOOKED`
- [x] Các trường hợp còn lại của script thử API ở giai đoạn 2: chọn technician ít lịch nhất, lịch sát giờ đặt được, kết thúc đúng 17:00, correlation id do client gửi được trả lại, id không an toàn bị thay, `swagger.json` trả `200`

Test đồng thời (PostgreSQL thật, `MaxPoolSize = 20` để không dùng hết 100 kết nối của PostgreSQL). Mọi test đều kiểm tra: không có response `500`, các request thất bại đều là `409`, không có lịch chồng giờ trong database:

- [x] 100 request cùng khung giờ, mỗi request một xe riêng do test tự tạo. Dùng 4 xe seed thì chỉ đo được quy tắc xe, không đo được tranh chấp technician và bay. Số lịch thành công bằng min(technician đủ trình độ, bay):
  - Downtown, Periodic Maintenance: min(2, 3) = 2, giới hạn do technician
  - Riverside, Oil Change: min(2, 1) = 1, giới hạn do bay
- [x] Một xe đặt cùng khung giờ ở hai đại lý cùng lúc: đúng 1 lịch thành công, kiểm tra khóa theo xe

Thí nghiệm tắt khóa, làm một lần trên database test, không commit code tạm. Lưu kết quả từng lượt và lệnh chạy lại vào tài liệu để dùng cho video:

- [x] Lượt 0, không đổi gì: test đạt
- [x] Lượt 1, tắt advisory lock: dự kiến test trượt vì có `500`, không có lịch chồng giờ vì exclusion constraint chặn
- [x] Lượt 2, tắt advisory lock và bỏ ba exclusion constraint: dự kiến test trượt vì có lịch chồng giờ
- [x] Hoàn lại code, tạo lại database test, chạy lại test và đạt

Kiểm tra xong khi: `dotnet test` đạt toàn bộ, chạy lại nhiều lần vẫn đạt, với cả hai nguồn database.

Kết quả kiểm tra (18/12/2026), với database có sẵn `scheduler_test`:

- `dotnet build` 0 cảnh báo, `dotnet format --verify-no-changes` đạt, unit test 48/48.
- Integration test 36/36, chạy lặp 10 lần đều đạt. Chạy với tên database khác thì cả 36 test từ chối chạy.
- Thí nghiệm tắt khóa đúng như dự kiến, số liệu ở `architecture.md` mục 5. Đã hoàn lại code, tạo lại database test, test đạt lại.
- GitHub Actions đạt ở commit `b758c9e`: format, build và toàn bộ test, integration test dùng Testcontainers ([kết quả](https://github.com/lekhatiep/TheUnifiedServiceScheduler/actions/runs/50337291727)).

Sửa trong lúc làm:

- Lỗi từ giai đoạn 2 do integration test phát hiện: response `400` do `[ApiController]` sinh ra có `Content-Type: application/json` vì `[Produces]` trên controller ép kiểu. Bỏ `[Produces]`, khai báo content type cho từng `[ProducesResponseType]`.
- Chốt kiểm tra tên database chuyển lên trước khi API khởi động, vì API tự chạy migration lúc khởi động.

## Giai đoạn 4: Đóng gói và tài liệu nộp

Đóng gói:

- [x] `Dockerfile` cho API, service `api` trong `docker-compose.yml`. `.env.example` dùng được ngay cho demo
- [x] GitHub Actions có thêm job chạy `docker compose up` từ `.env.example` rồi đặt một lịch. Đạt ở commit `cc4a322` ([kết quả](https://github.com/lekhatiep/TheUnifiedServiceScheduler/actions/runs/50441631695))

Nội dung tiếng Việt, duyệt trước khi dịch:

- [x] Chiến lược observability cụ thể trong `architecture.md` mục 7, gắn với điểm nghẽn advisory lock
- [x] Bảng danh mục test: [test_catalog.md](test_catalog.md)
- [x] Phần dùng GenAI và AI Collaboration Narrative: [ai_collaboration.md](ai_collaboration.md). Chủ repo đã duyệt

Bản tiếng Anh, làm sau khi nội dung tiếng Việt được duyệt:

- [x] `docs/en/system_design_document.md`: một file theo đúng 6 mục của đề bài. Có bảng thí nghiệm tắt khóa, bảng quyết định kiến trúc, giới hạn đã biết và các sơ đồ Mermaid dịch nhãn. Máy ảo chỉ nhắc một câu
- [x] `README.md`: lệnh chạy cho macOS/Linux và PowerShell, cách test (không cần `.env`), ví dụ cURL, AI Collaboration Narrative, giới thiệu `docs/vi/` là tài liệu làm việc ghi lại quá trình, badge CI
- [x] `docs/en/test_catalog.md`

Kiểm tra xong khi: clone repo sang thư mục mới, làm theo README từ đầu đến cuối mà không cần sửa gì.

Kết quả kiểm tra (19/12/2026):

- Chủ repo làm theo README trên GitHub Codespaces, một máy Linux sạch: chạy compose, đặt lịch, `dotnet test` 48/48 và 36/36 bằng Testcontainers, và chạy từ mã nguồn đều đạt.
- Codespaces chỉ có .NET 10, phải cài thêm runtime ASP.NET Core 8 mới chạy được test. README đã ghi rõ yêu cầu này.
- Sửa README theo góp ý sau khi thử: thêm lệnh clone, ghi rõ cần cài Docker nào, ví dụ dùng ngày tương đối.

## Giai đoạn 5: Video và nộp bài

- [ ] Kịch bản video 5–10 phút theo đề bài. Viết trong `docs/vi/private/video_script.md`, là ghi chú cá nhân nên không commit
- [ ] Quay demo bằng Swagger UI: đặt thành công, `409`, chạy test đồng thời
- [ ] `docs/en/development_log.md`, viết sau khi quay video: bản tiếng Anh rút gọn 1–2 trang của kế hoạch này, gồm các giai đoạn, tiêu chí xong, lỗi tìm thấy và quyết định chính. Đổi link kế hoạch trong README sang file này
- [ ] Chủ repo merge vào `main`, rồi đổi nhánh mặc định trên GitHub từ `development` sang `main`, để lệnh clone, trang chính của repo và badge CI cùng trỏ tới bản hoàn chỉnh
- [ ] Kiểm tra lại đủ ba sản phẩm nộp

Chỉ làm khi mọi việc khác đã xong và còn dư thời gian sau 21/12:

- [ ] Hai bộ đếm `appointments.booked` và `appointments.rejected` (tag `code`) bằng `System.Diagnostics.Metrics` có sẵn, xem bằng `dotnet-counters monitor` khi chạy API bằng `dotnet run`. Không thêm container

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
| 17/12/2026 | Giai đoạn 2: đổi Minimal API sang controller `[ApiController]`. Trường Id kiểu `int?` để thiếu trường trả `400`. Giờ địa phương là offset cố định UTC+7 trong `DealershipClock`. Unit test `SchedulingRules` chuyển từ giai đoạn 3 lên giai đoạn 2 |
| 17/12/2026 | Giữ VM Ubuntu làm nơi chạy Docker khi phát triển. Người chấm chạy `docker compose up` trên máy của họ |
| 17/12/2026 | Tài liệu làm việc viết tiếng Việt. Bản tiếng Anh để nộp đặt trong `docs/en/`, làm sau cùng |
| 18/12/2026 | Giữ một dịch vụ cho mỗi lịch hẹn. Nhiều dịch vụ trong một lịch ghi là hướng mở rộng |
| 18/12/2026 | Thí nghiệm tắt khóa làm thủ công, không thêm công tắc tắt khóa vào code chính. Id bằng 0 hoặc âm giữ `404` |
| 18/12/2026 | Kiểm tra Testcontainers bằng GitHub Actions thay vì thử qua Docker context `lab` hoặc SSH tunnel |
| 19/12/2026 | Giữ yêu cầu chép `.env.example` thành `.env`, không đặt mật khẩu mặc định trong compose. Bản tiếng Anh là một System Design Document theo 6 mục đề bài. Metric và trace chỉ viết chiến lược, gắn với thời gian chờ khóa |
| 19/12/2026 | Không dịch nguyên kế hoạch sang tiếng Anh, chỉ viết bản rút gọn `development_log.md` ở giai đoạn 5 |
