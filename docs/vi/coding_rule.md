# Quy tắc viết code

Mục tiêu là code dễ đọc, đúng nghiệp vụ và người khác review được dễ dàng.

## 1. Nguyên tắc chung

1. **Đơn giản trước.** Không thêm interface, tầng hay thư viện khi chưa có nhu cầu thật.
2. **Chỉ tách code dùng chung khi đã lặp thật**, không tách vì đoán sẽ cần.
3. **Ưu tiên dễ đọc hơn ngắn gọn hay khéo léo.**
4. **Không tối ưu sớm.**
5. **Chỉ làm đúng yêu cầu.** Không sửa code không liên quan, không viết lại code đang chạy tốt khi không có lý do rõ ràng.
6. **Không tự đoán nghiệp vụ.** Quy tắc nghiệp vụ lấy từ [system_design.md](system_design.md). Chưa rõ thì hỏi lại.
7. **Có nhiều cách thì chọn cách đơn giản nhất đáp ứng yêu cầu.**

## 2. Ngôn ngữ

| Nội dung | Ngôn ngữ |
| --- | --- |
| Tên class, hàm, biến, bảng, cột | Tiếng Anh |
| Log, mã lỗi, thông báo lỗi trả cho client | Tiếng Anh |
| Commit message | Tiếng Anh |
| Tài liệu trong `docs/vi` | Tiếng Việt |
| Tài liệu trong `docs/en` | Tiếng Anh |
| Comment | tiếng Anh, thống nhất trong một file |

Comment giải thích **vì sao**, như quy tắc nghiệp vụ hoặc quyết định khó thấy. Không lặp lại điều code đã nói.

## 3. C# và .NET

- Target `net8.0`, bật `Nullable`, `ImplicitUsings` và `TreatWarningsAsErrors`.
- Định dạng theo `.editorconfig`. Chạy `dotnet format` trước khi commit.
- Mỗi file một type chính, dùng file-scoped namespace.

| Loại | Kiểu đặt tên | Ví dụ |
| --- | --- | --- |
| Class, method, property | PascalCase | `BookAppointmentAsync` |
| Interface | Có `I` ở đầu | `I<Tên>` |
| Biến, tham số | camelCase | `dealershipId` |
| Field private | `_camelCase` | `_dbContext` |
| Hằng số, field `static readonly` | PascalCase | `SlotLength`, `StartTimeFormats` |
| Method bất đồng bộ | Có `Async` ở cuối | `GetAppointmentAsync` |
| Biến boolean | Đọc lên thành câu đúng/sai | `isActive`, `hasOverlap` |

Tên phải nói rõ mục đích. Tránh viết tắt khó hiểu.

Cú pháp dễ đọc (người review không cần tra cú pháp C# mới hiểu được code):

- Ưu tiên cú pháp tường minh hơn cú pháp rút gọn.
- Tránh `..`, `^` và pattern matching phức tạp khi chúng làm code khó đọc.
- Dùng vòng lặp và `if` thông thường khi logic dễ theo dõi hơn. Không dồn nhiều thao tác vào một câu LINQ dài.
- Không lồng nhiều toán tử ba ngôi `? :`.
- Chỉ dùng expression-bodied member (`=>`) khi nội dung hiểu được ngay.

Method:

- Mỗi method làm một việc rõ ràng, ngắn và ít tham số.
- Trả về sớm (early return) thay cho `if/else` lồng sâu.
- Tách logic phức tạp thành private method khi giúp dễ đọc hơn. Không tách thao tác một dòng đơn giản, không giấu nghiệp vụ sau quá nhiều method phụ.
- Không viết trực tiếp số hoặc chuỗi có ý nghĩa đặc biệt trong logic. Đặt tên bằng hằng số, ví dụ `OpeningHour`, `SlotMinutes`, `MinimumLeadTime`.

Bất đồng bộ:

- Dùng `async/await` xuyên suốt cho I/O. Không dùng `.Result`, `.Wait()` hay `async void`.
- Nhận và truyền tiếp `CancellationToken`.
- Không đánh dấu `async` khi method không có thao tác bất đồng bộ.

Kiểu dữ liệu và thời gian:

- Thời gian dùng `DateTimeOffset`, lưu và trả về theo UTC.
- Lấy "bây giờ" qua `TimeProvider` được inject. Không gọi `DateTime.Now` hay `DateTimeOffset.UtcNow` trực tiếp, để test điều khiển được thời gian.
- Giờ địa phương của dealership là UTC+7, khai báo **ở một chỗ duy nhất**: `DealershipClock.Offset = TimeSpan.FromHours(7)`. Mọi phép đổi giữa UTC và giờ địa phương (giờ mở cửa, ranh giới "trong ngày") đều đi qua `DealershipClock`. Không viết `+7` hay `FromHours(7)` ở chỗ khác.
- Request và response dùng `record`. Không trả thẳng entity ra API.

## 4. Tổ chức code

Cấu trúc thư mục:

```text
src/Scheduler.Api/
  Program.cs
  Data/                          DbContext, entity, migration, seed data
  Appointments/
    AppointmentsController.cs    nhận request, đổi kết quả sang HTTP
    BookingService.cs            transaction, khóa, tải ứng viên, lưu lịch hẹn
    SchedulingRules.cs           quy tắc thuần: giờ mở cửa, mốc 30 phút, 30 ngày, chọn technician và bay
    (request, response, kết quả đặt lịch)
  Common/                        xử lý lỗi chung, correlation id, log
tests/
  Scheduler.UnitTests/           test SchedulingRules, không cần database
  Scheduler.IntegrationTests/    test API và test đồng thời với PostgreSQL thật
```

- Controller chỉ đọc request, gọi xử lý và đổi kết quả sang HTTP. Không viết nghiệp vụ trong controller.
- `SchedulingRules` chỉ chứa logic thuần: không truy cập database, không đọc giờ hệ thống. Thời điểm hiện tại và danh sách ứng viên (khoảng giờ đã bận, số lịch trong ngày) được truyền vào làm tham số.
- `BookingService` lo phần có I/O: mở transaction, lấy khóa, tải dữ liệu, gọi `SchedulingRules`, lưu lịch hẹn. Không tự viết lại quy tắc đã có trong `SchedulingRules`.
- Lỗi vi phạm exclusion constraint (`23P01`) không được bắt trong `BookingService`. Nó đi theo đường xử lý lỗi chung trong `Common/` và trả `500`, vì khi đã có khóa thì lỗi này nghĩa là code có bug.
- Dùng `DbContext` trực tiếp, không bọc thêm repository.
- API dùng controller có `[ApiController]`. Request có đủ trường hay không được kiểm tra bằng `[Required]` trên request record. Các trường Id khai báo kiểu `int?`, để request thiếu trường trả `400` thay vì bị gán `0` rồi thành `404`.
- Dùng constructor injection và đăng ký dependency tại `Program.cs`. Không dùng service locator.
- Chỉ tạo interface khi có nhiều cách cài đặt thật.
- Không đổi API công khai khi không có lý do rõ ràng. Đổi thì cập nhật [architecture.md](architecture.md#6-api) cùng lúc.

## 5. Database

- Tên bảng và cột dùng `snake_case`, tên bảng số nhiều, khóa chính `id`, khóa ngoại `<bảng số ít>_id`.
- Đổi schema bằng EF Core migration, không sửa tay trong database. Exclusion constraint và extension viết bằng `migrationBuilder.Sql`.
- Không sửa migration đã commit. Tạo migration mới.
- Chỉ đổi schema khi yêu cầu nêu rõ.
- Tránh truy vấn thừa và N+1. Dùng `AsNoTracking()` cho truy vấn chỉ đọc.
- SQL thuần phải truyền giá trị bằng tham số. Không ghép chuỗi.

```csharp
// Đúng: EF Core đổi giá trị nội suy thành tham số
await db.Database.ExecuteSqlAsync(
    $"SELECT pg_advisory_xact_lock({DealershipLockKey}, {dealershipId})", cancellationToken);

// Sai: ghép chuỗi, có nguy cơ SQL injection
await db.Database.ExecuteSqlRawAsync(
    "SELECT pg_advisory_xact_lock(1, " + dealershipId + ")", cancellationToken);
```

## 6. Lỗi và log

- Tình huống nghiệp vụ dự kiến được, như hết chỗ hay xe đã có lịch, trả về bằng kiểu kết quả. Không ném exception.
- Exception dành cho lỗi ngoài dự kiến và được xử lý ở một chỗ chung. Không `catch` rồi bỏ qua.
- Chỉ dùng `try/catch` khi xử lý được lỗi hoặc bổ sung được thông tin có ích.
- Không trả chi tiết exception hay stack trace cho client.
- Kiểm tra mọi dữ liệu từ bên ngoài gửi vào.
- Lỗi API theo ProblemDetails và có `code`, theo [bảng mã lỗi](architecture.md#6-api).
- Log có cấu trúc, không nội suy chuỗi:

```csharp
_logger.LogInformation("Booking rejected with {Code} for dealership {DealershipId}", code, dealershipId);
```

- Không log mật khẩu, connection string hay thông tin cá nhân của khách (tên, số điện thoại, địa chỉ). Log Id thay vì nội dung.

## 7. Cấu hình

- Giá trị thay đổi theo môi trường đọc từ cấu hình hoặc biến môi trường, không viết cứng.
- Quy tắc nghiệp vụ cố định (giờ mở cửa, mốc 30 phút, múi giờ) là hằng số trong code, không đưa ra cấu hình.
- Kiểm tra cấu hình khi khởi động. Thiếu connection string thì dừng ngay.
- Không viết cứng hay commit mật khẩu. `.env.example` chỉ chứa tên biến và giá trị mẫu.
- Image Docker ghi rõ phiên bản, không dùng `latest`.

## 8. Test

| Project | Công cụ | Dùng để |
| --- | --- | --- |
| `Scheduler.UnitTests` | xUnit | Test `SchedulingRules`: quy tắc thời gian, cách chọn technician và bay. Không cần database |
| `Scheduler.IntegrationTests` | xUnit, `WebApplicationFactory`, PostgreSQL thật | Gọi API như client thật, kiểm tra mã lỗi, dữ liệu lưu xuống và test đồng thời |

Nguồn PostgreSQL cho integration test, chọn khi bắt đầu chạy:

1. Có biến môi trường `TEST_DATABASE_CONNECTION_STRING`: dùng PostgreSQL có sẵn đó. Đây là cách dùng trên máy phát triển, với PostgreSQL trong VM.
2. Không có: dùng Testcontainers tự khởi động một container PostgreSQL và tự xóa khi xong. Người chấm chỉ cần Docker và chạy `dotnet test`. GitHub Actions cũng chạy theo cách này ở mỗi lần push.

Đặt biến trên máy phát triển (PowerShell, dùng lại connection string trong user-secrets; database `scheduler_test` tự được tạo):

```powershell
$env:TEST_DATABASE_CONNECTION_STRING = (dotnet user-secrets list --project src/Scheduler.Api) -replace '^ConnectionStrings:Scheduler = ', '' -replace 'Database=scheduler;', 'Database=scheduler_test;'
dotnet test
```

Quy tắc chung:

- Quy tắc nghiệp vụ được test chủ yếu ở unit test. Integration test kiểm tra phần nối: mã HTTP, khóa, constraint, dữ liệu lưu xuống.
- Test bao phủ trường hợp thường, trường hợp biên và trường hợp lỗi của mọi quy tắc trong [system_design.md](system_design.md#2-giả-định).
- Test độc lập với nhau và cho kết quả ổn định. Mỗi integration test tự dọn dữ liệu lịch hẹn của mình, vì database có sẵn được dùng lại giữa các lần chạy.
- Thời gian trong test cố định bằng `FakeTimeProvider`, không phụ thuộc ngày chạy test.
- Không dùng EF Core InMemory, vì nó không có exclusion constraint và advisory lock.
- Database có sẵn dùng cho test phải là database riêng `scheduler_test`, không dùng database của API. Test có xóa dữ liệu nên từ chối chạy nếu tên database khác, trước cả khi API khởi động và chạy migration.
- Comment trong test chỉ giải thích dữ liệu khó thấy, ví dụ vì sao mong đợi 2 lịch. Không lặp lại tên test hay `InlineData`.
- Image PostgreSQL của Testcontainers dùng cùng phiên bản với `docker-compose.yml`.
- Tên test theo dạng `<Hành động>_<Điều kiện>_<Kết quả>`, ví dụ `BookAppointment_WhenAllBaysTaken_ReturnsNoAvailability`.
- Test đồng thời gắn `[Trait("Category", "Concurrency")]` để lọc được.
- Không sửa hay nới lỏng test có sẵn chỉ để code mới được đạt.
- Chạy các test liên quan sau khi viết code. Không nói test đạt khi chưa chạy.

## 9. Git

- `main` luôn build và chạy được. **Chỉ chủ repo quyết định và thực hiện merge vào `main`.**
- `development` là nhánh làm việc chung.
- Mỗi giai đoạn một nhánh, tên `stage_<số>`, tạo từ `development`. Xong giai đoạn, chủ repo merge vào `development`.
- **Claude không tự commit hay push.** Trước mỗi commit, Claude trình bày danh sách file và nội dung thay đổi để chủ repo review, chỉ commit khi được đồng ý.
- Commit nhỏ, một mục đích.
- Commit message bằng tiếng Anh, theo dạng `dd/mm/yyyy/hhmmss Content`, giờ 24h, tối đa 500 ký tự, ngắn gọn và dễ hiểu:

```text
18/12/2026/092000 Stage 1: create solution and database
```

## 10. Trước khi commit

- [ ] Build không có cảnh báo
- [ ] Đã chạy `dotnet format`
- [ ] Test đạt
- [ ] Không có mật khẩu trong thay đổi
- [ ] Tài liệu khớp với code
- [ ] Không có thay đổi ngoài yêu cầu hoặc phức tạp không cần thiết
- [ ] Chủ repo đã review

## 11. Quy trình làm một thay đổi

Khi bắt đầu mỗi giai đoạn, trước khi viết code, Claude trình bày:

1. **Cần làm gì:** các việc của giai đoạn, lấy từ [plan_implement.md](plan_implement.md).
2. **Cách làm:** các bước và cách kiểm tra từng bước.
3. **Vướng mắc:** mỗi điểm cần quyết định có 2 phương án, kèm ưu điểm, nhược điểm và phương án Claude đề xuất. Chủ repo chọn rồi mới bắt đầu.

Trước khi viết code:

1. Đọc cấu trúc dự án và code liên quan.
2. Hiểu yêu cầu nghiệp vụ.
3. Xác định các file cần đổi.
4. Với việc không đơn giản, nêu hướng làm trước.

Khi viết code, thay đổi nhỏ và tập trung, dùng lại code có sẵn khi phù hợp.

Khi báo cáo xong việc, trình bày ngắn gọn:

- **File thay đổi:** file đã sửa và file mới.
- **Cách làm:** logic chính và luồng nghiệp vụ.
- **Quyết định thiết kế:** các quyết định kỹ thuật quan trọng và lý do.
- **Test:** test đã chạy và kết quả.
- **Vấn đề còn lại:** giới hạn hoặc điểm cần lưu ý.
