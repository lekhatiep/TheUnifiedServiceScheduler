# Test catalog

84 tests: 48 unit tests (`Scheduler.UnitTests`, no database) and 36 integration tests (`Scheduler.IntegrationTests`, the real API on a real PostgreSQL). One row can cover several sets of input.

"Now" is fixed at 18 December 2026, 08:00 (UTC+7) in every test. Tests whose names start with `BookAppointment`, `GetAppointment`, `CorrelationId` or `Get_` are integration tests, the rest are unit tests.

## Booking and choosing resources

| Test | Checks | Input | Expected |
| --- | --- | --- | --- |
| `BookAppointment_WhenRequestIsValid_ReturnsCreatedAndSavesAppointment` | A valid booking | Vehicle 3, Periodic Maintenance, Downtown, 09:00 | `201`; customer, vehicle, technician 1, bay 1 and UTC times are saved |
| `GetAppointment_WhenItExists_ReturnsTheBookedAppointment` | Reading a booking | Id of a new booking | `200`, same content as the booking response |
| `BookAppointment_WhenTechnicianAlreadyHasBookingThatDay_ChoosesTheLessBusyOne` | Work is shared within a day | Two oil changes, 09:00 and 14:00 | Technician 1 first, then technician 2 |
| `ChooseTechnician_WhenSeveralAreFree_ReturnsTheOneWithFewestBookings` | Fewest bookings wins | Three free technicians with 2, 1 and 2 bookings | The one with 1 booking |
| `ChooseTechnician_WhenBookingCountsAreEqual_ReturnsSmallerId` | Smaller id breaks a tie | Technicians 5, 3 and 4 with 1 booking each | Technician 3 |
| `ChooseTechnician_WhenLeastLoadedIsBusy_SkipsToNextFreeTechnician` | Busy technicians are skipped | Technician 1 has fewer bookings but is busy at 09:30 | Technician 2 |
| `ChooseServiceBay_WhenSeveralAreFree_ReturnsSmallestFreeId` | The smallest free bay is chosen | Bay 1 busy, bays 2 and 3 free | Bay 2 |

## No availability and overlaps

| Test | Checks | Input | Expected |
| --- | --- | --- | --- |
| `BookAppointment_WhenAllBaysAreTaken_ReturnsNoAvailability` | No bay left | Riverside (1 bay), two vehicles at 10:00 | `409 NO_AVAILABILITY` |
| `BookAppointment_WhenAllQualifiedTechniciansAreBusy_ReturnsNoAvailability` | No qualified technician left | Engine Diagnostics 09:00–11:00, another vehicle at 10:00 | `409 NO_AVAILABILITY` |
| `BookAppointment_WhenVehicleHasOverlappingBooking_ReturnsVehicleAlreadyBooked` | A vehicle cannot overlap itself | Booked 09:00–10:00, then 09:30 at the same or another dealership | `409 VEHICLE_ALREADY_BOOKED` |
| `BookAppointment_WhenSlotsAreAdjacentInTheOnlyBay_BothSucceed` | Adjacent slots do not conflict | Riverside 10:00 and 10:30, 30 minutes each | Both `201`, same bay |
| `Overlaps_ComparedWithBooking0900To1000_ReturnsExpected` | Half-open intervals | 5 intervals compared with 09:00–10:00 | Adjacent ones do not overlap, the others do |
| `ChooseTechnician_WhenAllAreBusy_ReturnsNull`, `ChooseServiceBay_WhenAllAreBusy_ReturnsNull` | Nobody or nothing is free | All busy at 09:00 | `null` |
| `ChooseTechnician_WhenListIsEmpty_ReturnsNull`, `ChooseServiceBay_WhenListIsEmpty_ReturnsNull` | No candidates | Empty list | `null` |

## Concurrency

The first three rows send 100 requests at once and also check that there is no `500` and no overlap in the database.

| Test | Checks | Input | Expected |
| --- | --- | --- | --- |
| `BookAppointment_When100VehiclesWantTheSameSlot_BooksExactlyTheFreeCapacity` | Technicians are the limit | 100 vehicles, Downtown, Periodic Maintenance (2 technicians, 3 bays) | 2 booked, 98 `409 NO_AVAILABILITY` |
| Same test, second input | The bay is the limit | 100 vehicles, Riverside, Oil Change (2 technicians, 1 bay) | 1 booked, 99 `409 NO_AVAILABILITY` |
| `BookAppointment_WhenOneVehicleIsBookedAtTwoDealershipsAtOnce_BooksItOnce` | The vehicle lock | 1 vehicle, requests split between two dealerships | 1 booked, 99 `409 VEHICLE_ALREADY_BOOKED` |
| `BookAppointment_WhenExclusionConstraintIsViolated_ReturnsServerErrorAndSavesNothing` | The last line of defense in the database (one request) | Inconsistent data written directly to the database | `500`, nothing more is saved |

## Time rules

| Test | Checks | Input | Expected |
| --- | --- | --- | --- |
| `CheckTimeRules_WhenAllRulesPass_ReturnsNull` | Valid times and boundaries | 6 times, including 08:00, ending exactly at 17:00, exactly 30 minutes and exactly 30 days ahead | No error |
| `CheckTimeRules_WhenStartIsNotOnSlotBoundary_ReturnsInvalidStartTime` | 30-minute marks | 09:15, 09:01, 09:00:30 | `INVALID_START_TIME` |
| `CheckTimeRules_WhenStartIsOutsideBookingWindow_ReturnsOutsideBookingWindow`, `CheckTimeRules_WhenStartIsLessThan30MinutesAhead_ReturnsOutsideBookingWindow` | 30 minutes to 30 days ahead | Now, the past, under 30 minutes, over 30 days | `OUTSIDE_BOOKING_WINDOW` |
| `CheckTimeRules_WhenOutsideBusinessHours_ReturnsOutsideBusinessHours` | Open 08:00–17:00 | 5 times, including 07:30, ending at 17:30, crossing midnight | `OUTSIDE_BUSINESS_HOURS` |
| `BookAppointment_WhenTimeRuleIsBroken_ReturnsUnprocessableEntity` | The same rules through the API | 09:15, 1 March 2027, 16:30 for a 60-minute service | `422` with the matching `code` |
| `BookAppointment_WhenItEndsExactlyAtClosingTime_Succeeds` | Ending at closing time | 16:00, 60-minute service | `201` |
| `LocalDayStartUtc_WhenUtcDateDiffersFromLocalDate_ReturnsLocalMidnightInUtc` | Days follow local time | 00:30 on 20 December (UTC+7) | 17:00Z on 19 December |

## Invalid requests

| Test | Checks | Input | Expected |
| --- | --- | --- | --- |
| `BookAppointment_WhenRequestCannotBeRead_ReturnsInvalidRequest` | Unreadable requests | 7 bodies: broken JSON, text as an id, each field missing, time without an offset | `400 INVALID_REQUEST` |
| `TryParseStartTime_WhenOffsetIsPresent_ReturnsSameInstantInUtc` | Times with an offset | 4 forms with `+07:00` or `Z` | The same moment in UTC |
| `TryParseStartTime_WhenOffsetIsNotLocalOffset_UsesOffsetFromRequest` | The offset in the request is used | `09:00+09:00` | `00:00Z` |
| `TryParseStartTime_WhenOffsetIsMissingOrFormatIsWrong_ReturnsFalse` | Missing offset or wrong format | 9 values | Rejected |
| `BookAppointment_WhenReferencedIdDoesNotExist_ReturnsNotFound` | Unknown ids | Vehicle 999999, vehicle 0, service type 999999, dealership 999999 | `404` with the matching `code` |
| `GetAppointment_WhenItDoesNotExist_ReturnsAppointmentNotFound` | Unknown appointment | Id 999999 | `404 APPOINTMENT_NOT_FOUND` |
| `BookAppointment_WhenDealershipHasNoQualifiedTechnician_ReturnsServiceNotOffered` | The dealership does not offer the service | Brake Service at Riverside | `422 SERVICE_NOT_OFFERED` |

## Order of checks: 400 → 404 → 422 → 409

| Test | Problems in one request | Expected |
| --- | --- | --- |
| `BookAppointment_WhenStartTimeIsUnreadableAndVehicleIsUnknown_ReturnsInvalidRequestFirst` | Unreadable time, unknown vehicle | `400 INVALID_REQUEST` |
| `BookAppointment_WhenVehicleIsUnknownAndTimeRuleIsBroken_ReturnsNotFoundFirst` | Unknown vehicle, 09:15 | `404 VEHICLE_NOT_FOUND` |
| `BookAppointment_WhenTimeRuleIsBrokenAndVehicleIsBooked_ReturnsUnprocessableEntityFirst` | 09:15, vehicle already booked | `422 INVALID_START_TIME` |
| `CheckTimeRules_WhenSlotAndWindowAreBothWrong_ReturnsInvalidStartTimeFirst` | Not on a 30-minute mark, outside the booking window | `INVALID_START_TIME` |
| `CheckTimeRules_WhenWindowAndBusinessHoursAreBothWrong_ReturnsOutsideBookingWindowFirst` | Outside the booking window, outside business hours | `OUTSIDE_BOOKING_WINDOW` |

## Platform

| Test | Checks | Input | Expected |
| --- | --- | --- | --- |
| `Get_WhenApiIsRunning_ReturnsOk` | The API and its OpenAPI document are available | `/health`, `/swagger/v1/swagger.json` | `200` |
| `CorrelationId_WhenClientSendsSafeId_IsReturned` | A safe client id is kept | `client-id_123` | The same id |
| `CorrelationId_WhenClientSendsUnsafeId_IsReplaced` | An unsafe client id is replaced | `bad id {with} symbols` | A new GUID |
