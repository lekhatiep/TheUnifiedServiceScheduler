# Danh mục test

84 test: 48 unit test (`Scheduler.UnitTests`, không cần database) và 36 integration test (`Scheduler.IntegrationTests`, gọi API thật trên PostgreSQL thật). Một dòng có thể gồm nhiều bộ dữ liệu.

"Bây giờ" trong mọi test cố định là 18/12/2026 08:00 (UTC+7). Tên test bắt đầu bằng `BookAppointment`, `GetAppointment`, `CorrelationId` hoặc `Get_` là integration test, còn lại là unit test.

## Đặt lịch và chọn tài nguyên

| Test | Mô tả | Input | Kết quả mong đợi |
| --- | --- | --- | --- |
| `BookAppointment_WhenRequestIsValid_ReturnsCreatedAndSavesAppointment` | Đặt lịch hợp lệ | Xe 3, Periodic Maintenance, Downtown, 09:00 | `201`, lưu đúng khách hàng, xe, technician 1, bay 1, giờ UTC |
| `GetAppointment_WhenItExists_ReturnsTheBookedAppointment` | Xem lịch đã đặt | Id vừa đặt | `200`, trùng với response lúc đặt |
| `BookAppointment_WhenTechnicianAlreadyHasBookingThatDay_ChoosesTheLessBusyOne` | Chia đều việc trong ngày | Hai lịch Oil Change, 09:00 và 14:00 | Lịch đầu technician 1, lịch sau technician 2 |
| `ChooseTechnician_WhenSeveralAreFree_ReturnsTheOneWithFewestBookings` | Chọn người ít lịch nhất | Ba người trống, có 2, 1, 2 lịch | Người có 1 lịch |
| `ChooseTechnician_WhenBookingCountsAreEqual_ReturnsSmallerId` | Bằng nhau thì Id nhỏ hơn | Technician 5, 3, 4, mỗi người 1 lịch | Technician 3 |
| `ChooseTechnician_WhenLeastLoadedIsBusy_SkipsToNextFreeTechnician` | Bỏ qua người đang bận | Technician 1 ít lịch hơn nhưng bận 09:30 | Technician 2 |
| `ChooseServiceBay_WhenSeveralAreFree_ReturnsSmallestFreeId` | Chọn bay trống Id nhỏ nhất | Bay 1 bận, bay 2 và 3 trống | Bay 2 |

## Hết chỗ và chồng giờ

| Test | Mô tả | Input | Kết quả mong đợi |
| --- | --- | --- | --- |
| `BookAppointment_WhenAllBaysAreTaken_ReturnsNoAvailability` | Hết bay | Riverside (1 bay), hai xe cùng 10:00 | `409 NO_AVAILABILITY` |
| `BookAppointment_WhenAllQualifiedTechniciansAreBusy_ReturnsNoAvailability` | Hết technician đủ trình độ | Engine Diagnostics 09:00–11:00, xe khác đặt 10:00 | `409 NO_AVAILABILITY` |
| `BookAppointment_WhenVehicleHasOverlappingBooking_ReturnsVehicleAlreadyBooked` | Một xe không có hai lịch chồng giờ | Lịch 09:00–10:00, đặt thêm 09:30 ở cùng hoặc khác đại lý | `409 VEHICLE_ALREADY_BOOKED` |
| `BookAppointment_WhenSlotsAreAdjacentInTheOnlyBay_BothSucceed` | Lịch sát nhau không chồng giờ | Riverside 10:00 và 10:30, mỗi lịch 30 phút | Cả hai `201`, cùng bay |
| `Overlaps_ComparedWithBooking0900To1000_ReturnsExpected` | So sánh khoảng giờ nửa mở | 5 khoảng so với 09:00–10:00 | Sát nhau là không chồng, còn lại là chồng |
| `ChooseTechnician_WhenAllAreBusy_ReturnsNull`, `ChooseServiceBay_WhenAllAreBusy_ReturnsNull` | Không còn ai hoặc bay nào trống | Tất cả bận lúc 09:00 | `null` |
| `ChooseTechnician_WhenListIsEmpty_ReturnsNull`, `ChooseServiceBay_WhenListIsEmpty_ReturnsNull` | Không có ứng viên | Danh sách rỗng | `null` |

## Đồng thời

Mỗi test gửi 100 request cùng lúc, và kiểm tra thêm: không có `500`, không có lịch chồng giờ trong database.

| Test | Mô tả | Input | Kết quả mong đợi |
| --- | --- | --- | --- |
| `BookAppointment_When100VehiclesWantTheSameSlot_BooksExactlyTheFreeCapacity` | Giới hạn do technician | 100 xe, Downtown, Periodic Maintenance (2 technician, 3 bay) | 2 lịch, 98 `409 NO_AVAILABILITY` |
| Như trên | Giới hạn do bay | 100 xe, Riverside, Oil Change (2 technician, 1 bay) | 1 lịch, 99 `409 NO_AVAILABILITY` |
| `BookAppointment_WhenOneVehicleIsBookedAtTwoDealershipsAtOnce_BooksItOnce` | Khóa theo xe | 1 xe, chia đều cho hai đại lý | 1 lịch, 99 `409 VEHICLE_ALREADY_BOOKED` |
| `BookAppointment_WhenExclusionConstraintIsViolated_ReturnsServerErrorAndSavesNothing` | Lớp chặn cuối của database (một request) | Dữ liệu sai chèn thẳng vào database | `500`, không lưu thêm lịch |

## Quy tắc thời gian

| Test | Mô tả | Input | Kết quả mong đợi |
| --- | --- | --- | --- |
| `CheckTimeRules_WhenAllRulesPass_ReturnsNull` | Giờ hợp lệ và các mốc biên | 6 giờ, gồm 08:00, kết thúc đúng 17:00, đúng 30 phút tới, đúng 30 ngày tới | Không có lỗi |
| `CheckTimeRules_WhenStartIsNotOnSlotBoundary_ReturnsInvalidStartTime` | Phải ở mốc 30 phút | 09:15, 09:01, 09:00:30 | `INVALID_START_TIME` |
| `CheckTimeRules_WhenStartIsOutsideBookingWindow_ReturnsOutsideBookingWindow`, `CheckTimeRules_WhenStartIsLessThan30MinutesAhead_ReturnsOutsideBookingWindow` | Từ 30 phút đến 30 ngày tới | Bây giờ, quá khứ, dưới 30 phút, quá 30 ngày | `OUTSIDE_BOOKING_WINDOW` |
| `CheckTimeRules_WhenOutsideBusinessHours_ReturnsOutsideBusinessHours` | Trong giờ 08:00–17:00 | 5 giờ, gồm 07:30, kết thúc 17:30, qua nửa đêm | `OUTSIDE_BUSINESS_HOURS` |
| `BookAppointment_WhenTimeRuleIsBroken_ReturnsUnprocessableEntity` | Các quy tắc trên khi gọi qua API | 09:15, 01/03/2027, 16:30 với dịch vụ 60 phút | `422` kèm đúng `code` |
| `BookAppointment_WhenItEndsExactlyAtClosingTime_Succeeds` | Kết thúc đúng giờ đóng cửa | 16:00, dịch vụ 60 phút | `201` |
| `LocalDayStartUtc_WhenUtcDateDiffersFromLocalDate_ReturnsLocalMidnightInUtc` | Ngày tính theo giờ địa phương | 00:30 ngày 20/12 (UTC+7) | 17:00Z ngày 19/12 |

## Request không hợp lệ

| Test | Mô tả | Input | Kết quả mong đợi |
| --- | --- | --- | --- |
| `BookAppointment_WhenRequestCannotBeRead_ReturnsInvalidRequest` | Request không đọc được | 7 body: JSON hỏng, Id là chữ, thiếu từng trường, giờ thiếu offset | `400 INVALID_REQUEST` |
| `TryParseStartTime_WhenOffsetIsPresent_ReturnsSameInstantInUtc` | Giờ có offset | 4 dạng `+07:00` và `Z` | Cùng thời điểm, đổi sang UTC |
| `TryParseStartTime_WhenOffsetIsNotLocalOffset_UsesOffsetFromRequest` | Dùng offset của request | `09:00+09:00` | `00:00Z` |
| `TryParseStartTime_WhenOffsetIsMissingOrFormatIsWrong_ReturnsFalse` | Giờ thiếu offset hoặc sai dạng | 9 chuỗi | Từ chối |
| `BookAppointment_WhenReferencedIdDoesNotExist_ReturnsNotFound` | Id không tồn tại | Xe 999999, xe 0, dịch vụ 999999, đại lý 999999 | `404` kèm đúng `code` |
| `GetAppointment_WhenItDoesNotExist_ReturnsAppointmentNotFound` | Lịch không tồn tại | Id 999999 | `404 APPOINTMENT_NOT_FOUND` |
| `BookAppointment_WhenDealershipHasNoQualifiedTechnician_ReturnsServiceNotOffered` | Đại lý không có dịch vụ | Brake Service ở Riverside | `422 SERVICE_NOT_OFFERED` |

## Thứ tự kiểm tra 400 → 404 → 422 → 409

| Test | Request sai cùng lúc | Kết quả mong đợi |
| --- | --- | --- |
| `BookAppointment_WhenStartTimeIsUnreadableAndVehicleIsUnknown_ReturnsInvalidRequestFirst` | Giờ không đọc được, xe không tồn tại | `400 INVALID_REQUEST` |
| `BookAppointment_WhenVehicleIsUnknownAndTimeRuleIsBroken_ReturnsNotFoundFirst` | Xe không tồn tại, giờ 09:15 | `404 VEHICLE_NOT_FOUND` |
| `BookAppointment_WhenTimeRuleIsBrokenAndVehicleIsBooked_ReturnsUnprocessableEntityFirst` | Giờ 09:15, xe đã có lịch | `422 INVALID_START_TIME` |
| `CheckTimeRules_WhenSlotAndWindowAreBothWrong_ReturnsInvalidStartTimeFirst` | Sai mốc 30 phút, ngoài khoảng đặt | `INVALID_START_TIME` |
| `CheckTimeRules_WhenWindowAndBusinessHoursAreBothWrong_ReturnsOutsideBookingWindowFirst` | Ngoài khoảng đặt, ngoài giờ mở cửa | `OUTSIDE_BOOKING_WINDOW` |

## Hạ tầng

| Test | Mô tả | Input | Kết quả mong đợi |
| --- | --- | --- | --- |
| `Get_WhenApiIsRunning_ReturnsOk` | API và tài liệu OpenAPI hoạt động | `/health`, `/swagger/v1/swagger.json` | `200` |
| `CorrelationId_WhenClientSendsSafeId_IsReturned` | Giữ id hợp lệ của client | `client-id_123` | Trả lại đúng id |
| `CorrelationId_WhenClientSendsUnsafeId_IsReplaced` | Thay id không an toàn | `bad id {with} symbols` | Id mới dạng GUID |
