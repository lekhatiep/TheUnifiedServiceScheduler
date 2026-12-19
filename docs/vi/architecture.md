# Kiến trúc Unified Service Scheduler

Tài liệu này mô tả hệ thống gồm những phần nào, dữ liệu đi ra sao và chạy ở đâu.

- Mục tiêu, giả định và phạm vi: [system_design.md](system_design.md)
- Thứ tự làm và tiến độ: [plan_implement.md](plan_implement.md)
- Quy tắc viết code: [coding_rule.md](coding_rule.md)

## 1. Tổng quan

Một ASP.NET Core API và một PostgreSQL, chạy bằng Docker Compose. Phía client được giả lập, không có UI.

```mermaid
flowchart LR
    subgraph CLIENT["Client giả lập"]
        SW["Swagger UI<br/>(OpenAPI spec)"]
        CURL["cURL"]
        TEST["xUnit tests"]
    end

    subgraph API["Scheduler.Api (ASP.NET Core 8)"]
        MW["Middleware<br/>correlation id, xử lý lỗi"]
        EP["AppointmentsController"]
        BS["BookingService"]
        RULES["SchedulingRules<br/>(logic thuần)"]
        DB_CTX["SchedulerDbContext<br/>(EF Core)"]
    end

    PG[("PostgreSQL<br/>exclusion constraint")]
    LOG["stdout<br/>log JSON"]

    SW & CURL & TEST -- "HTTP JSON" --> MW
    MW --> EP --> BS --> DB_CTX -- "SQL" --> PG
    BS --> RULES
    MW -. "log" .-> LOG
    BS -. "log" .-> LOG
```

## 2. Vai trò từng thành phần

| Thành phần | Vai trò |
| --- | --- |
| Client giả lập | Swagger UI để gọi thử, cURL trong README, xUnit để kiểm tra tự động |
| Middleware (`Common/`) | Gán correlation id cho mỗi request, đổi exception ngoài dự kiến thành `500` dạng ProblemDetails |
| `AppointmentsController` | Đọc request, gọi `BookingService`, đổi kết quả sang HTTP. Không chứa nghiệp vụ. `[ApiController]` tự trả `400` khi JSON sai hoặc thiếu trường |
| `DealershipClock` | Chỗ duy nhất khai báo giờ địa phương của dealership (UTC+7) và đổi giữa UTC với giờ địa phương |
| `BookingService` | Phần có I/O: mở transaction, lấy khóa, tải xe, dịch vụ, đại lý và ứng viên, gọi `SchedulingRules`, lưu lịch hẹn |
| `SchedulingRules` | Quy tắc nghiệp vụ thuần, không truy cập database: kiểm tra mốc 30 phút, giờ mở cửa, cửa sổ 30 phút đến 30 ngày, chọn technician và bay từ danh sách ứng viên. Unit test được mà không cần database |
| `SchedulerDbContext` | Truy cập dữ liệu bằng EF Core, chứa migration và seed data |
| PostgreSQL | Lưu dữ liệu. Exclusion constraint là lớp chặn cuối cùng chống đặt chồng giờ |

## 3. Luồng đặt lịch

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant DB as PostgreSQL

    C->>A: POST /api/appointments
    A->>A: Đọc JSON, đủ trường, startTime có offset (400)
    A->>DB: Đọc xe, loại dịch vụ, đại lý (404)
    A->>A: Mốc 30 phút, cửa sổ đặt lịch, giờ mở cửa (422)
    A->>DB: Đại lý có technician làm được dịch vụ không? (422)
    A->>DB: BEGIN, khóa theo đại lý, khóa theo xe
    A->>DB: Xe có lịch chồng giờ không?
    A->>DB: Chọn technician đủ trình độ còn trống
    A->>DB: Chọn bay còn trống
    A->>DB: INSERT appointment, COMMIT
    A-->>C: 201 Created
```

Các bước kiểm tra chạy theo thứ tự cố định **400 → 404 → 422 → 409**, và trong mỗi bước cũng theo thứ tự cố định. Request sai nhiều chỗ cùng lúc luôn nhận cùng một lỗi, nên dễ dự đoán và dễ test.

1. **Đọc request → `400 INVALID_REQUEST`:** JSON sai, thiếu trường, `startTime` không parse được hoặc **không có offset**.
2. **Đọc dữ liệu liên quan → `404`:** theo thứ tự xe, loại dịch vụ, đại lý. Khách hàng lấy từ xe.
3. **Quy tắc đặt lịch → `422`**, theo thứ tự:
   1. `INVALID_START_TIME`: giờ bắt đầu không ở mốc 30 phút.
   2. `OUTSIDE_BOOKING_WINDOW`: bắt đầu sớm hơn 30 phút tới hoặc xa hơn 30 ngày.
   3. `OUTSIDE_BUSINESS_HOURS`: giờ kết thúc (= giờ bắt đầu + thời lượng dịch vụ) nằm ngoài 8:00–17:00 theo giờ địa phương.
   4. `SERVICE_NOT_OFFERED`: đại lý không có technician đang hoạt động nào làm được dịch vụ này.
4. **Mở transaction và khóa** (xem mục 5).
5. **Tranh chấp lịch → `409`**, theo thứ tự:
   1. `VEHICLE_ALREADY_BOOKED`: xe đã có lịch `confirmed` chồng giờ ở bất kỳ đại lý nào.
   2. `NO_AVAILABILITY`: không còn technician đủ trình độ trống. Nếu còn, chọn người có ít lịch nhất trong ngày đó, bằng nhau thì Id nhỏ hơn.
   3. `NO_AVAILABILITY`: không còn bay trống. Nếu còn, chọn bay có Id nhỏ nhất.
6. **Lưu lịch hẹn** với trạng thái `confirmed`, commit, trả `201` và header `Location`.

`SERVICE_NOT_OFFERED` khác `NO_AVAILABILITY`: với `SERVICE_NOT_OFFERED`, đặt giờ nào cũng không được, nên client cần chọn đại lý khác. Với `NO_AVAILABILITY`, client chỉ cần chọn giờ khác.

Hai khoảng `[a, b)` và `[c, d)` chồng nhau khi `a < d` và `c < b`.

## 4. Dữ liệu

Tên bảng và cột dùng `snake_case`. Thời gian lưu kiểu `timestamptz`, theo UTC.

```mermaid
erDiagram
    customers ||--o{ vehicles : "sở hữu"
    dealerships ||--o{ technicians : "có"
    dealerships ||--o{ service_bays : "có"
    technicians ||--o{ technician_service_types : ""
    service_types ||--o{ technician_service_types : ""
    appointments }o--|| customers : ""
    appointments }o--|| vehicles : ""
    appointments }o--|| service_types : ""
    appointments }o--|| dealerships : ""
    appointments }o--|| technicians : ""
    appointments }o--|| service_bays : ""
```

| Bảng | Cột |
| --- | --- |
| `customers` | `id`, `name`, `phone`, `address` |
| `vehicles` | `id`, `customer_id`, `brand_model`, `license_plate` |
| `dealerships` | `id`, `name` |
| `service_types` | `id`, `name`, `duration_minutes` |
| `technicians` | `id`, `dealership_id`, `name`, `is_active` |
| `technician_service_types` | `technician_id`, `service_type_id` (khóa chính gồm cả hai) |
| `service_bays` | `id`, `dealership_id`, `name` |
| `appointments` | `id`, `customer_id`, `vehicle_id`, `service_type_id`, `dealership_id`, `technician_id`, `service_bay_id`, `start_time`, `end_time`, `status`, `created_at` |

`customer_id` được lưu trong `appointments` để lịch hẹn ghi đúng chủ xe tại thời điểm đặt. `status` hiện chỉ có giá trị `confirmed`.

Ràng buộc trong database:

- `service_types.duration_minutes` > 0 và là bội số của 30.
- `appointments.end_time > start_time`.
- `vehicles.license_plate` là duy nhất.
- Ba exclusion constraint, chỉ áp cho lịch `confirmed` (cần extension `btree_gist`):

```sql
EXCLUDE USING gist (technician_id  WITH =, tstzrange(start_time, end_time, '[)') WITH &&) WHERE (status = 'confirmed')
EXCLUDE USING gist (service_bay_id WITH =, tstzrange(start_time, end_time, '[)') WITH &&) WHERE (status = 'confirmed')
EXCLUDE USING gist (vehicle_id     WITH =, tstzrange(start_time, end_time, '[)') WITH &&) WHERE (status = 'confirmed')
```

Các constraint này cũng tạo index GiST, giúp truy vấn tìm lịch chồng giờ nhanh. Index `(dealership_id, start_time)` phục vụ truy vấn tải lịch trong ngày của một đại lý khi đặt lịch.

**Giới hạn đã biết:** database chưa chặn lịch hẹn có technician hoặc bay thuộc đại lý khác, và chưa chặn technician không có kỹ năng phù hợp. Hiện chỉ code trong `BookingService` bảo đảm điều này, vì ứng viên luôn được tải theo đúng đại lý và dịch vụ. Dữ liệu ghi thẳng vào database bằng cách khác thì không được kiểm tra.

Seed data nằm trong migration (`HasData`), Id cố định để test và ví dụ cURL dùng được. Chi tiết trong `src/Scheduler.Api/Data/SeedData.cs`.

| Đại lý | Bay | Technician và dịch vụ làm được | Dùng để demo |
| --- | --- | --- | --- |
| 1 Downtown | 3 | An: Oil, Maintenance. Binh: Oil, Maintenance, Brake. Chi: Brake, Diagnostics. Dung: tất cả nhưng **đang nghỉ** | Đặt thành công, chọn technician, bỏ qua người nghỉ |
| 2 Riverside | 1 | Em: Oil, Maintenance. Giang: Oil | `409 NO_AVAILABILITY` (chỉ 1 bay), `422 SERVICE_NOT_OFFERED` (Brake, Diagnostics) |

Loại dịch vụ: 1 Oil Change 30 phút, 2 Periodic Maintenance 60 phút, 3 Brake Service 90 phút, 4 Engine Diagnostics 120 phút. Có 3 khách hàng và 4 xe; khách hàng 1 có 2 xe (Id 1 và 2).

Npgsql tự đặt lại sequence của cột identity sau khi seed, nên bản ghi thêm sau không trùng Id với seed.

## 5. Chống đặt trùng khi đồng thời

Nếu chỉ dựa vào exclusion constraint, 100 request cùng lúc sẽ cùng chọn một technician "ít lịch nhất". Chỉ 1 request thành công, 99 request còn lại bị từ chối dù vẫn còn technician khác trống.

Vì vậy mỗi lần đặt lịch chạy trong một transaction và lấy hai khóa:

1. `pg_advisory_xact_lock(1, dealership_id)`: các lượt đặt ở cùng đại lý chạy lần lượt, nên mỗi lượt thấy đúng những gì lượt trước đã lưu.
2. `pg_advisory_xact_lock(2, vehicle_id)`: chặn cùng một xe đặt song song ở hai đại lý.

Khóa luôn lấy theo thứ tự đại lý rồi đến xe, nên không gây deadlock. Khóa tự nhả khi transaction kết thúc. Các đại lý khác nhau vẫn đặt song song được.

Exclusion constraint là lớp chặn cuối cùng. Nếu nó bị vi phạm (lỗi `23P01`), nghĩa là logic khóa có lỗi. API trả `500` và ghi log mức `Error`, không che lỗi bằng `409`.

**Bằng chứng (18/12/2026):** chạy test đồng thời 100 request (`MaxPoolSize = 20`) với từng lớp bảo vệ bị tắt, mỗi lượt 3 lần. Số liệu dưới đây là khoảng giá trị của 3 lần:

| Tình huống | Đúng phải là | Đủ hai lớp | Tắt advisory lock | Tắt lock và bỏ exclusion constraint |
| --- | --- | --- | --- | --- |
| Downtown, Periodic Maintenance | 2 lịch | 2 lịch, không có `500` | 2 lịch, 12–23 lỗi `500` | **25–27 lịch**, 156–169 cặp chồng giờ |
| Riverside, Oil Change | 1 lịch | 1 lịch, không có `500` | 1 lịch, 13–19 lỗi `500` | **7–19 lịch**, 21–171 cặp chồng giờ |
| Một xe, hai đại lý | 1 lịch | 1 lịch, không có `500` | 1 lịch, 19 lỗi `500` | **20 lịch**, 190 cặp chồng giờ |

- Exclusion constraint một mình vẫn giữ dữ liệu đúng, nhưng khách nhận `500` thay vì `409`. Các lỗi này là `23P01` hoặc `deadlock detected`, vì nhiều transaction chờ nhau khi kiểm tra constraint.
- Advisory lock làm kết quả luôn rõ ràng: hoặc `201`, hoặc `409`.

Chạy lại để demo: đặt `TEST_DATABASE_CONNECTION_STRING` (xem [coding_rule.md](coding_rule.md#8-test)), tạm comment hai lệnh `pg_advisory_xact_lock` trong `BookingService`, chạy `dotnet test tests/Scheduler.IntegrationTests --filter Category=Concurrency` và xem dòng `Actual`, rồi bỏ comment. Không commit code tạm.

**Giới hạn:** khóa theo đại lý làm các lượt đặt trong một đại lý chạy tuần tự. Mỗi lượt chỉ vài truy vấn ngắn nên chấp nhận được với quy mô một đại lý. Khi cần nhiều hơn, xem mục 9.

**Demo thời gian chờ khóa:** chạy API và PostgreSQL bằng `docker compose up`, rồi đặt trước một lịch cho xe 1.

1. Cửa sổ 1 giữ khóa của đại lý 1 trong 20 giây:

   ```shell
   docker compose exec postgres psql -U scheduler -d scheduler -c "BEGIN; SELECT pg_advisory_xact_lock(1,1); SELECT pg_sleep(20); COMMIT;"
   ```

2. Trong lúc đó, gửi lại đúng giờ của lịch vừa đặt cho xe 1, một lần ở đại lý 1 và một lần ở đại lý 2. Cả hai nhận `409 VEHICLE_ALREADY_BOOKED` nên không thêm dữ liệu.

Request ở đại lý 1 phải chờ đến khi khóa được nhả, đại lý 2 trả lời ngay. Khi thử với khóa 8 giây (19/12/2026): đại lý 1 mất 5,6 giây, đại lý 2 mất 0,07 giây. Đây là thời gian mà metric `appointments.lock_wait.duration` ở [mục 7](#7-observability) sẽ đo.

## 6. API

OpenAPI spec sinh tự động, Swagger UI ở `/swagger`.

| Method và đường dẫn | Công dụng | Kết quả |
| --- | --- | --- |
| `POST /api/appointments` | Đặt lịch | `201`, `400`, `404`, `422`, `409` |
| `GET /api/appointments/{id}` | Xem lịch hẹn | `200`, `404` |
| `GET /health` | Kiểm tra API và kết nối database | `200`, `503` |

Ví dụ đặt lịch:

```http
POST /api/appointments
Content-Type: application/json

{
  "vehicleId": 1,
  "serviceTypeId": 2,
  "dealershipId": 1,
  "startTime": "2026-12-20T09:00:00+07:00"
}
```

```http
HTTP/1.1 201 Created
Location: /api/appointments/42

{
  "id": 42,
  "customerId": 1,
  "vehicleId": 1,
  "serviceTypeId": 2,
  "dealershipId": 1,
  "technicianId": 1,
  "serviceBayId": 1,
  "startTime": "2026-12-20T02:00:00+00:00",
  "endTime": "2026-12-20T03:00:00+00:00",
  "status": "confirmed"
}
```

**Thời gian:**

- `startTime` trong request **bắt buộc có offset**, ví dụ `+07:00` hoặc `Z`. Chuỗi không có offset như `2026-12-20T09:00:00` bị từ chối với `400`. Nếu server tự đoán múi giờ, lịch có thể lệch 7 tiếng.
- Thời gian trong response **luôn là UTC**. Ví dụ trên gửi `09:00+07:00` và nhận lại `02:00+00:00`: đây là cùng một thời điểm, không phải lỗi. Client tự đổi sang giờ địa phương khi hiển thị.
- Lưu ý khi code: `System.Text.Json` và cả `DateTimeOffset.TryParseExact` đều parse **thành công** chuỗi không có offset và lặng lẽ gán múi giờ của máy chạy. Trên máy phát triển (UTC+7) kết quả trông đúng, nhưng trong container (UTC) lịch sẽ lệch 7 tiếng. Vì vậy `startTime` trong request là `string`, và `SchedulingRules.TryParseStartTime` parse lại bằng `DateTime` với `RoundtripKind` để phát hiện chuỗi thiếu offset (`DateTimeKind.Unspecified`) rồi từ chối. Đã kiểm chứng bằng chương trình thử và có unit test.

**Lỗi** trả về theo chuẩn ProblemDetails, kèm `code`, `correlationId` và `traceId`:

```http
HTTP/1.1 409 Conflict
Content-Type: application/problem+json
X-Correlation-Id: 7f3c2a9e-1b4d-4c8e-9a51-2d6f0e8b3c17

{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "No technician or service bay is available for the requested time.",
  "status": 409,
  "code": "NO_AVAILABILITY",
  "correlationId": "7f3c2a9e-1b4d-4c8e-9a51-2d6f0e8b3c17",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

- `correlationId` giống header `X-Correlation-Id`, dùng để tìm log của request (xem mục 7).
- `traceId` là id trace mặc định của ASP.NET, dùng khi có tracing (xem mục 7). Cả hai id đều được ghi vào log.

| HTTP | `code` | Khi nào |
| --- | --- | --- |
| 400 | `INVALID_REQUEST` | JSON sai, thiếu trường, `startTime` không parse được hoặc không có offset |
| 404 | `VEHICLE_NOT_FOUND` | Không có xe |
| 404 | `SERVICE_TYPE_NOT_FOUND` | Không có loại dịch vụ |
| 404 | `DEALERSHIP_NOT_FOUND` | Không có đại lý |
| 404 | `APPOINTMENT_NOT_FOUND` | Không có lịch hẹn (`GET`) |
| 422 | `INVALID_START_TIME` | Giờ bắt đầu không ở mốc 30 phút |
| 422 | `OUTSIDE_BOOKING_WINDOW` | Bắt đầu sớm hơn 30 phút tới hoặc xa hơn 30 ngày |
| 422 | `OUTSIDE_BUSINESS_HOURS` | Bắt đầu trước 8:00 hoặc kết thúc sau 17:00, giờ địa phương |
| 422 | `SERVICE_NOT_OFFERED` | Đại lý không có technician đang hoạt động nào làm được dịch vụ này |
| 409 | `VEHICLE_ALREADY_BOOKED` | Xe đã có lịch chồng giờ |
| 409 | `NO_AVAILABILITY` | Không còn technician đủ trình độ hoặc bay trống trong khung giờ này |
| 500 | | Lỗi ngoài dự kiến, không trả chi tiết |

Id bằng 0 hoặc số âm trả `404` như mọi Id không tồn tại, đây là hành vi có chủ đích: request vẫn đọc được, chỉ là không có bản ghi nào mang Id đó.

Thứ tự kiểm tra khi request sai nhiều chỗ: xem [mục 3](#3-luồng-đặt-lịch).

**Vì sao tách 400 và 422:** `400` là request không đọc được, `422` là request đọc được nhưng vi phạm quy tắc đặt lịch. Kiểm tra giờ mở cửa cần thời lượng dịch vụ, tức là phải đọc database xong, sau bước `404`. Tách như vậy để thứ tự kiểm tra là 400 → 404 → 422 → 409, mỗi mã chỉ xuất hiện một lần. Mỗi lý do có `code` riêng để client biết sai ở đâu và test kiểm tra được đúng lý do.

**Giới hạn đã biết, gửi lại request:** nếu client bị timeout rồi gửi lại, lần gửi đầu có thể đã thành công. Lần gửi lại sẽ nhận `409 VEHICLE_ALREADY_BOOKED`, và client tưởng đặt lịch thất bại. Hướng mở rộng là header `Idempotency-Key`, xem [mục 9](#9-cách-mở-rộng-sau-này).

## 7. Observability

**Làm trong phạm vi:**

- Log có cấu trúc dạng JSON ra stdout, dùng JSON console formatter có sẵn của .NET, timestamp UTC. Log câu SQL của EF Core đặt ở mức `Warning` để không ghi từng câu lệnh; câu lệnh lỗi vẫn được ghi. Giá trị tham số SQL không được ghi ra log.
- Mỗi request có correlation id: lấy từ header `X-Correlation-Id` nếu client gửi, không thì tự tạo. Id được trả lại trong header của mọi response, trong `correlationId` của ProblemDetails, và gắn vào mọi dòng log của request. Client báo lỗi kèm id này là tìm được đúng log.
- Các sự kiện được log:

| Sự kiện | Mức | Trường chính |
| --- | --- | --- |
| Đặt lịch thành công | Information | `AppointmentId`, `DealershipId`, `TechnicianId`, `ServiceBayId` |
| Đặt lịch bị từ chối | Information | `Code`, `DealershipId`, `VehicleId` |
| Vi phạm exclusion constraint | Error | `ConstraintName`, `DealershipId`, `VehicleId` |
| Exception ngoài dự kiến | Error | exception |

Request `400` không sinh log sự kiện vì bị từ chối trước khi vào `BookingService`. Vi phạm exclusion constraint có dòng log riêng trước khi exception handler chung ghi exception đầy đủ.

- `/health` kiểm tra được kết nối database.

**Chiến lược khi đưa vào production (chưa làm, chỉ mô tả).** Metric và trace tập trung vào chỗ dễ nghẽn của thiết kế này: các lượt đặt trong một đại lý phải chờ nhau qua advisory lock. Dùng OpenTelemetry với instrumentation cho ASP.NET Core và Npgsql (`Npgsql.OpenTelemetry`), đẩy dữ liệu qua OTLP tới một backend như Grafana hoặc Aspire Dashboard.

| Metric | Loại và tag | Cho biết điều gì | Cảnh báo |
| --- | --- | --- | --- |
| `appointments.lock_wait.duration` | Histogram, `dealership_id` | **Quan trọng nhất.** Thời gian chờ khóa của từng đại lý. Tăng nghĩa là khóa thành nút thắt, cần chuyển sang khóa nhỏ hơn ([mục 9](#9-cách-mở-rộng-sau-này)) | p95 trên 500 ms trong 5 phút |
| `appointments.constraint_violations` | Counter, `constraint` | Số lỗi `23P01`. Luôn phải bằng 0, vì khóa đã chặn trước | Lớn hơn 0 là báo ngay: khóa có lỗi |
| `appointments.booked` | Counter, `dealership_id` | Số lịch đặt thành công | Giảm bất thường so với cùng giờ tuần trước |
| `appointments.rejected` | Counter, `code`, `dealership_id` | Lý do từ chối. Tỷ lệ `NO_AVAILABILITY` cao ở một đại lý nghĩa là thiếu technician hoặc bay | Không báo động, dùng cho báo cáo vận hành |
| `http.server.request.duration` | Histogram, có sẵn trong .NET 8 | Độ trễ và tỷ lệ `5xx` của từng endpoint | Tỷ lệ `5xx` trên 1% trong 5 phút |
| Số kết nối database đang dùng | Có sẵn trong Npgsql | Mỗi request chờ khóa giữ một kết nối, nên khóa chậm có thể làm cạn pool và ảnh hưởng cả đại lý khác | Trên 80% pool |

Các ngưỡng là giá trị khởi điểm, chưa đo thực tế, cần chỉnh lại theo số liệu production. Không gắn `vehicle_id` hay `correlation_id` làm tag metric vì có quá nhiều giá trị; các id này chỉ nằm trong log và trace.

**Trace** của một lượt đặt lịch gồm: span cho cả request, span riêng `acquire booking locks` cho bước chờ khóa, và span cho từng câu SQL. Span của request gắn `dealership_id`. Nhìn một trace là biết request chậm do chờ khóa hay do truy vấn.

**Từ cảnh báo đến nguyên nhân:** metric báo có vấn đề, trace chỉ ra bước chậm, log cho biết chi tiết. Từ metric sang trace thì lọc theo khoảng thời gian và `dealership_id`. Log đã có sẵn `TraceId` và `CorrelationId`, nên từ trace tìm được ngay log của request.

## 8. Môi trường chạy

### Máy phát triển

Windows không cài Docker Desktop. Docker chạy trong một VM Ubuntu trên VMware, Docker CLI trên Windows điều khiển VM qua SSH.

```mermaid
flowchart LR
    subgraph WIN["Windows (host)"]
        IDE["IDE, Claude CLI"]
        APIDEV["Scheduler.Api<br/>chạy trong IDE"]
        TESTS["dotnet test"]
        CLI["Docker CLI<br/>context lab"]
    end

    subgraph VM["Ubuntu VM 192.168.78.10"]
        ENGINE["Docker Engine + Compose"]
        PG[("PostgreSQL")]
        APICT["Scheduler.Api<br/>container"]
    end

    CLI -- "SSH: build, up, logs" --> ENGINE
    APIDEV & TESTS -- "SQL :5432" --> PG
    ENGINE -. "quản lý" .-> PG & APICT
```

| | Chế độ code | Chế độ chạy thử |
| --- | --- | --- |
| API chạy ở | Windows, trong IDE | Container trong VM |
| PostgreSQL | Container trong VM | Container trong VM |
| Lệnh | `docker compose up postgres`, rồi chạy API trong IDE | `docker compose up` |
| Dùng để | Viết code, debug, chạy test | Thử đúng cách người chấm sẽ chạy, quay video |

- Docker CLI dùng context `lab` (`ssh://<user>@192.168.78.10`). Phải bật VM trước khi làm việc.
- Khi code, API và test trên Windows kết nối PostgreSQL ở `192.168.78.10:5432`. Connection string của máy phát triển lưu bằng `dotnet user-secrets` (nằm ngoài repo), không đặt trong `appsettings`.
- PostgreSQL dùng image `postgres:18.7`, image này đã có sẵn trên VM. Đã kiểm tra Npgsql 8 chạy được migration, exclusion constraint và health check trên bản này.
- Khi Docker CLI điều khiển VM từ xa, đường dẫn bind mount được hiểu là đường dẫn **trong VM**. Vì vậy không dùng bind mount: file cần thiết được đóng vào image khi build, dữ liệu PostgreSQL dùng named volume.
- Máy có SDK .NET 9 và runtime .NET 8. SDK 9 build được project `net8.0`, không cần cài thêm.
- Chỉ mở cổng của VM cho máy Windows, không đưa ra Internet.

### Máy người chấm

Người chấm không cần VM. Họ chạy `docker compose up` trên máy có Docker, API ở `http://localhost:8080`. Compose file giống nhau cho cả hai nơi, chỉ khác địa chỉ máy chạy Docker.

### Cấu hình chung

- Connection string đọc từ cấu hình `ConnectionStrings:Scheduler` (biến môi trường `ConnectionStrings__Scheduler`). Thiếu thì API dừng ngay khi khởi động.
- Mật khẩu PostgreSQL nằm trong `.env`, không commit. `docker compose` báo lỗi nếu chưa có `POSTGRES_PASSWORD`, nên phải chép `.env.example` thành `.env` trước. `.env.example` chỉ có giá trị mẫu, dùng được ngay cho demo.
- API tự chạy migration khi khởi động.
- Integration test chọn PostgreSQL như sau: có biến `TEST_DATABASE_CONNECTION_STRING` thì dùng database có sẵn đó (trên máy phát triển là `scheduler_test` trong VM), không có thì dùng Testcontainers tự khởi động một container PostgreSQL. Người chấm chỉ cần Docker và chạy `dotnet test`. Chi tiết trong [coding_rule.md](coding_rule.md#8-test).
- Trên máy phát triển, Docker nằm sau context `ssh://`, nơi Testcontainers nhiều khả năng không chạy được (chưa thử), nên test dùng database có sẵn trong VM. Nhánh Testcontainers được kiểm tra bằng GitHub Actions (`.github/workflows/ci.yml`): mỗi lần push, một máy Ubuntu sạch chạy `dotnet format`, `dotnet build` và `dotnet test`, giống cách người chấm chạy. Một job khác chạy `docker compose up` từ `.env.example` rồi đặt thử một lịch.

| Cổng | Dịch vụ |
| --- | --- |
| 8080 | Scheduler.Api, đổi bằng `API_PORT` trong `.env` |
| 5432 | PostgreSQL, đổi bằng `POSTGRES_PORT` trong `.env` |

## 9. Cách mở rộng sau này

- **Nhiều instance API:** API không giữ trạng thái, chạy thêm instance sau load balancer được ngay. Advisory lock nằm ở PostgreSQL nên vẫn đúng khi có nhiều instance. Riêng việc API tự chạy migration khi khởi động thì không hợp khi nhiều instance cùng lên: khi đó tách migration thành một bước riêng trước khi deploy, ví dụ EF Core migration bundle hoặc một service `migrate` trong compose.
- **Nhiều đại lý hơn:** khóa theo đại lý nên các đại lý không chặn nhau.
- **Một đại lý có lượng đặt rất lớn:** đổi khóa theo đại lý thành khóa theo đại lý và ngày. Lịch hẹn không kéo qua ngày khác và quy tắc "ít lịch nhất" chỉ đếm trong ngày, nên các ngày khác nhau đặt song song được mà vẫn đúng. Tín hiệu để làm là metric thời gian chờ khóa ở [mục 7](#7-observability).
- **Đọc nhiều:** thêm read replica cho các truy vấn xem lịch.
- **Tính năng mới:** hủy lịch chỉ cần đổi `status`. Exclusion constraint đã chỉ áp cho lịch `confirmed`.
- **Nhiều dịch vụ trong một lịch hẹn:** request nhận `serviceTypeIds` dạng mảng, thời lượng là tổng thời lượng các dịch vụ. Thêm bảng `appointment_service_types` thay cho cột `service_type_id`. Cần chốt nghiệp vụ trước: một technician phải làm được tất cả dịch vụ, hay chia cho nhiều technician. Phần khóa và exclusion constraint giữ nguyên nếu vẫn là một technician và một bay cho cả lịch.
- **Gửi lại request an toàn:** client gửi header `Idempotency-Key`, một id duy nhất cho mỗi lần đặt lịch. Server lưu cặp (key, response) trong một bảng có unique constraint trên key, trong cùng transaction với việc tạo lịch hẹn. Gặp lại key cũ thì trả lại đúng response cũ thay vì `409`. Phần này giải quyết giới hạn ghi ở [mục 6](#6-api).

## 10. Quyết định kiến trúc

| Quyết định | Lý do | Xem lại khi |
| --- | --- | --- |
| .NET 8 | Máy đã có sẵn runtime. Chấp nhận .NET 8 đã hết hỗ trợ từ 10/11/2026 vì đây là bài demo, không chạy production | Đưa vào production: nâng lên .NET 10 LTS |
| Controller với `[ApiController]` | Quen thuộc, dễ review. Có sẵn kiểm tra `[Required]` và tự trả `400` dạng ProblemDetails khi JSON sai, không cần thư viện | Không cần xem lại |
| Offset cố định UTC+7 trong `DealershipClock` | Mọi dealership ở Việt Nam, không có giờ mùa hè. Không phụ thuộc dữ liệu múi giờ (tzdata) của hệ điều hành | Có dealership ở múi giờ khác hoặc có giờ mùa hè: lưu id múi giờ IANA cho từng dealership, chỉ sửa `DealershipClock` |
| PostgreSQL | Có exclusion constraint và advisory lock, chặn đặt chồng giờ ngay trong database | Không cần xem lại trong phạm vi bài |
| EF Core + Npgsql | Migration và seed data có sẵn. Exclusion constraint và câu lệnh khóa viết bằng SQL trong migration và `ExecuteSql` | Truy vấn chọn technician hoặc bay trở nên khó viết bằng LINQ |
| Seed bằng `HasData` trong migration | Chạy một lần, giống nhau ở mọi máy, Id cố định cho test và cURL | Seed thay đổi thường xuyên |
| API tự chạy migration khi khởi động | Người chấm chỉ cần `docker compose up` | Chạy nhiều instance API (xem mục 9) |
| `EFCore.NamingConventions` cho `snake_case` | Một dòng cấu hình, không sót cột nào | Thư viện không còn hỗ trợ bản EF Core đang dùng |
| Advisory lock theo đại lý | Đơn giản, đúng khi chọn "ít lịch nhất", không làm sai kết quả khi đồng thời | Một đại lý có lượng đặt lớn đến mức khóa thành nút thắt |
| Một project API, chia thư mục theo tính năng. Không có tầng `Modules/` | Phạm vi nhỏ, chỉ có một tính năng là đặt lịch. Không cần tách tầng hay tách service | Thêm nhiều tính năng độc lập |
| Swashbuckle, bật ở mọi môi trường | Sinh OpenAPI spec và Swagger UI làm client giả lập. Bật cả khi chạy bằng `docker compose` để người chấm gọi thử được | Đưa vào production: chỉ bật ở môi trường nội bộ |
| `TimeProvider` của .NET 8 | Quy tắc thời gian phụ thuộc "bây giờ". Test cần điều khiển được thời gian | Không cần xem lại |
| Docker trong VM, điều khiển qua SSH | VM đã dựng sẵn từ lab trước. Không cài Docker Desktop vì nó cần WSL2 hoặc Hyper-V, làm VMware chậm | Bind mount hoặc kết nối SSH trở thành vấn đề |
| Tách `SchedulingRules` thuần khỏi `BookingService` | Quy tắc nghiệp vụ được unit test nhanh, không cần database. Đọc một file là thấy toàn bộ quy tắc | Không cần xem lại |
| xUnit + PostgreSQL thật cho integration test | Test đồng thời cần hành vi khóa thật, EF Core InMemory không có | Không cần xem lại |
| Testcontainers, kèm database có sẵn qua biến môi trường | Người chấm chỉ cần Docker. Máy phát triển dùng Docker qua SSH nên dùng database có sẵn | Testcontainers hỗ trợ Docker qua SSH |
| GitHub Actions chạy test ở mỗi lần push | Kiểm tra nhánh Testcontainers trên máy sạch, không phải mở Docker của VM ra ngoài | Không cần xem lại |
