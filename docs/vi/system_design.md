# Mục tiêu và phạm vi

Đề bài: [challenge_structure.md](../challenge_structure.md), Scenario A: The Unified Service Scheduler.
Thiết kế chi tiết, API và dữ liệu: [architecture.md](architecture.md).

## 1. Mục tiêu

Xây backend đặt lịch bảo dưỡng xe thay cho cách đặt lịch thủ công. Khách chọn xe, loại dịch vụ, đại lý và giờ bắt đầu. Hệ thống tự tìm một service bay và một technician đủ trình độ còn trống trong suốt thời gian làm dịch vụ, rồi lưu lịch hẹn.

Phía client được giả lập bằng Swagger UI (sinh từ OpenAPI spec), ví dụ cURL và bộ test xUnit.

## 2. Giả định

**Người dùng và dữ liệu**

1. Client đã đăng nhập, chỉ cần gọi API.
2. Dữ liệu khách hàng, xe, đại lý, technician, bay và loại dịch vụ có sẵn từ seed data.
3. Mỗi xe thuộc một khách hàng. Request chỉ cần `vehicleId`, hệ thống lấy khách hàng từ xe.
4. Mỗi lịch hẹn chỉ có một dịch vụ chính. Xe cần nhiều dịch vụ thì đặt nhiều lịch nối tiếp nhau, không chồng giờ.

**Dịch vụ, technician và bay**

5. Mỗi loại dịch vụ có thời lượng cố định, là bội số của 30 phút (ví dụ 60 phút).
6. Technician "đủ trình độ" là technician đang hoạt động và có loại dịch vụ đó trong danh sách dịch vụ mình làm được.
7. Bay không phân theo loại dịch vụ. Bay nào cũng làm được mọi dịch vụ.
8. Mỗi technician và mỗi bay thuộc một đại lý, làm theo giờ của đại lý đó.
9. Người dùng không chọn technician hay bay. Hệ thống tự chọn:
   - Technician: người có ít lịch nhất trong ngày đó (theo giờ địa phương), bằng nhau thì lấy Id nhỏ hơn.
   - Bay: bay trống có Id nhỏ nhất.

**Thời gian**

10. Mọi dealership dùng giờ Việt Nam (UTC+7, không có giờ mùa hè), nên dùng offset cố định. Khi có dealership ở múi giờ khác hoặc có giờ mùa hè, chuyển sang lưu id múi giờ (IANA) cho từng dealership. Mọi đại lý mở cửa 8:00–17:00 tất cả các ngày.
11. Client gửi giờ có kèm offset, ví dụ `2026-12-20T09:00:00+07:00`. Thiếu offset thì từ chối, không tự đoán múi giờ. Database lưu UTC, response trả về UTC.
12. Giờ bắt đầu ở mốc 30 phút (8:00, 8:30…), dễ hiển thị và dễ test.
13. Lịch phải kết thúc trước hoặc đúng 17:00. Dịch vụ 2 giờ thì bắt đầu muộn nhất lúc 15:00.
14. Chỉ đặt lịch ở tương lai: bắt đầu sau thời điểm đặt ít nhất 30 phút và không quá 30 ngày.
15. Khoảng thời gian là nửa mở `[bắt đầu, kết thúc)`: 9:00–10:00 và 10:00–11:00 không xung đột.
16. Không có thời gian đệm giữa các lịch.
17. Một xe không được có hai lịch chồng giờ, ở bất kỳ đại lý nào, vì xe không thể ở hai nơi cùng lúc.
18. Đại lý không có technician đang hoạt động nào làm được dịch vụ được yêu cầu thì từ chối, vì đặt giờ nào cũng không được. Trường hợp này tách khỏi trường hợp hết chỗ, để client biết nên đổi đại lý hay đổi giờ.

## 3. Yêu cầu chức năng

1. Client gửi yêu cầu đặt lịch gồm xe, loại dịch vụ, đại lý và giờ bắt đầu.
2. Server kiểm tra theo thứ tự cố định, gặp lỗi đầu tiên thì dừng:
   1. Request đọc được: JSON đúng, đủ trường, giờ có offset. Sai thì trả `400`.
   2. Xe, loại dịch vụ, đại lý có tồn tại. Không có thì trả `404`.
   3. Đúng quy tắc đặt lịch: mốc 30 phút, cửa sổ 30 phút đến 30 ngày, giờ mở cửa, đại lý có làm dịch vụ này. Sai thì trả `422`.
   4. Xe chưa có lịch chồng giờ, và còn ít nhất một bay cùng một technician đủ trình độ trống trong suốt thời gian làm dịch vụ. Không đạt thì trả `409`.

   Mỗi lý do có mã lỗi riêng, xem [architecture.md](architecture.md#6-api).
3. Server lưu lịch hẹn gắn với khách hàng, xe, technician và bay, trạng thái `confirmed`.
4. Trả `201 Created` kèm thông tin lịch hẹn.
5. Client xem lại được lịch hẹn theo Id.

## 4. Trong phạm vi

1. API đặt lịch và xem lịch hẹn.
2. Kiểm tra bay và technician còn trống.
3. Chống đặt trùng khi nhiều request đến cùng lúc.
4. Lưu PostgreSQL và trả kết quả.
5. Log có cấu trúc kèm correlation id.
6. OpenAPI spec và Swagger UI, ví dụ cURL, bộ test xUnit.

## 5. Ngoài phạm vi

1. Thanh toán, gửi thông báo, báo cáo.
2. Hủy hoặc đổi lịch. Cột `status` được giữ để thêm sau.
3. Đăng nhập, phân quyền admin, UI.
4. Bay phân theo loại dịch vụ, thời gian đệm giữa các lịch, ngày nghỉ, nhiều dịch vụ trong một lịch hẹn (hướng mở rộng ở [architecture.md](architecture.md#9-cách-mở-rộng-sau-này)).
5. Metrics và tracing đầy đủ: chỉ mô tả cách làm trong tài liệu thiết kế.
6. Đo tải bằng k6 và mục tiêu hiệu năng.

## 6. Yêu cầu phi chức năng

**Toàn vẹn dữ liệu khi đồng thời:** không bay, technician hay xe nào bị đặt chồng giờ. Khi 100 request cùng đặt một khung giờ ở một đại lý, số lịch thành công đúng bằng số nhỏ hơn giữa số bay trống và số technician đủ trình độ còn trống, các request còn lại nhận `409`, không có `500`. Kiểm chứng bằng test xUnit bắn 100 request song song vào PostgreSQL thật.
