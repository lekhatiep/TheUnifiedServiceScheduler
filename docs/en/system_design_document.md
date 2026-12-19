# System Design Document: Unified Service Scheduler

Scenario A: replace manual booking of vehicle service appointments. This document covers the backend, which is implemented in full. The client side is stubbed with Swagger UI, cURL and automated tests.

**The main design problem** is not storing appointments but handing out scarce resources correctly. An appointment needs a service bay and a qualified technician for its whole duration, and many customers may ask for the same slot at once.

## Scope and assumptions

In scope: book an appointment, read an appointment, check availability while booking, prevent double booking, log with correlation ids.

Out of scope: cancelling or changing appointments, sign-in, payment, notifications, a user interface.

The brief leaves some rules open. These assumptions shape the design:

| Topic | Assumption |
| --- | --- |
| Customer | The client is already signed in. The customer is taken from the vehicle |
| Service | One service per appointment, with a fixed duration that is a multiple of 30 minutes |
| Technician | Qualified means active and having that service type in their skills. The system picks the one with the fewest bookings that day, then the smaller id |
| Service bay | Any bay can handle any service. The system picks the free bay with the smallest id |
| Time | Dealerships are open 08:00–17:00 (UTC+7) every day. Appointments start on a 30-minute mark, 30 minutes to 30 days ahead, and end by 17:00 |
| Overlap | Intervals are half-open, so 09:00–10:00 and 10:00–11:00 do not conflict |
| Vehicle | A vehicle cannot have overlapping appointments, even at different dealerships |

## 1. Architecture diagram

```mermaid
flowchart LR
    subgraph CLIENT["Stubbed client"]
        SW["Swagger UI<br/>(OpenAPI spec)"]
        CURL["cURL"]
        TEST["xUnit tests"]
    end

    subgraph API["Scheduler.Api (ASP.NET Core 8)"]
        MW["Middleware<br/>correlation id, error handling"]
        EP["AppointmentsController"]
        BS["BookingService"]
        RULES["SchedulingRules<br/>(pure logic)"]
        DB_CTX["SchedulerDbContext<br/>(EF Core)"]
    end

    PG[("PostgreSQL<br/>exclusion constraints")]
    LOG["stdout<br/>JSON logs"]

    SW & CURL & TEST -- "HTTP JSON" --> MW
    MW --> EP --> BS --> DB_CTX -- "SQL" --> PG
    BS --> RULES
    MW -. "log" .-> LOG
    BS -. "log" .-> LOG
```

One API and one database, started together with Docker Compose. The API keeps no state, so more instances can be added behind a load balancer. During development, Docker runs in a Linux virtual machine; the Compose file is the same everywhere.

## 2. Components

| Component | Role |
| --- | --- |
| Stubbed client | Swagger UI and cURL for manual calls, xUnit for automated checks |
| Middleware | Gives every request a correlation id and turns unexpected exceptions into a `500` without details |
| `AppointmentsController` | Reads the request, calls `BookingService`, maps the result to HTTP. No business rules |
| `BookingService` | Everything with I/O: loads data, opens the transaction, takes the locks, saves the appointment |
| `SchedulingRules` | Pure business rules: time rules, choice of technician and bay. No database and no system clock, so it can be unit tested |
| `DealershipClock` | The only place that knows the local time zone |
| `SchedulerDbContext` | Data access with EF Core, migrations and sample data |
| PostgreSQL | Stores the data. Its exclusion constraints are the last line of defense against double booking |

## 3. Data flow

### 3.1 Booking an appointment

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant DB as PostgreSQL

    C->>A: POST /api/appointments
    A->>A: Read JSON, required fields, offset in startTime (400)
    A->>DB: Load vehicle, service type, dealership (404)
    A->>A: 30-minute mark, booking window, business hours (422)
    A->>DB: Does the dealership offer this service? (422)
    A->>DB: BEGIN, lock dealership, lock vehicle
    A->>DB: Does the vehicle have an overlapping appointment? (409)
    A->>DB: Choose a free qualified technician (409)
    A->>DB: Choose a free service bay (409)
    A->>DB: INSERT appointment, COMMIT
    A-->>C: 201 Created
```

### 3.2 API

| Endpoint | Purpose | Results |
| --- | --- | --- |
| `POST /api/appointments` | Book | `201`, `400`, `404`, `422`, `409` |
| `GET /api/appointments/{id}` | Read | `200`, `404` |
| `GET /health` | API and database status | `200`, `503` |

Checks always run in the order **400 → 404 → 422 → 409** and stop at the first failure, so a request with several problems always gets the same answer. Errors use the standard ProblemDetails format with a `code` for each reason:

| HTTP | Meaning | Codes |
| --- | --- | --- |
| 400 | The request cannot be read | `INVALID_REQUEST` |
| 404 | Something does not exist | `VEHICLE_NOT_FOUND`, `SERVICE_TYPE_NOT_FOUND`, `DEALERSHIP_NOT_FOUND`, `APPOINTMENT_NOT_FOUND` |
| 422 | The request breaks a booking rule | `INVALID_START_TIME`, `OUTSIDE_BOOKING_WINDOW`, `OUTSIDE_BUSINESS_HOURS`, `SERVICE_NOT_OFFERED` |
| 409 | The slot is taken | `VEHICLE_ALREADY_BOOKED`, `NO_AVAILABILITY` |

`SERVICE_NOT_OFFERED` and `NO_AVAILABILITY` are separate because the client should react differently: choose another dealership, or choose another time.

A `startTime` without an offset is rejected. .NET would otherwise read it in the time zone of the server, and a booking could silently move by 7 hours. Times are stored and returned in UTC.

### 3.3 Data model

```mermaid
erDiagram
    customers ||--o{ vehicles : "own"
    dealerships ||--o{ technicians : "employ"
    dealerships ||--o{ service_bays : "have"
    technicians ||--o{ technician_service_types : ""
    service_types ||--o{ technician_service_types : ""
    appointments }o--|| customers : ""
    appointments }o--|| vehicles : ""
    appointments }o--|| service_types : ""
    appointments }o--|| dealerships : ""
    appointments }o--|| technicians : ""
    appointments }o--|| service_bays : ""
```

An appointment stores the customer, vehicle, service type, dealership, technician, service bay, start, end and status. The customer is copied from the vehicle so the record still shows who owned it at booking time.

### 3.4 Preventing double booking

Two layers work together:

1. **Advisory locks.** Each booking runs in a transaction that first locks the dealership, then the vehicle. Bookings at one dealership run one after another, so each sees what the previous one saved. The vehicle lock stops one vehicle from being booked at two dealerships at once. The order is always the same, so the locks cannot deadlock.
2. **Exclusion constraints.** PostgreSQL itself rejects overlapping appointments for the same technician, bay or vehicle. A violation means the locking has a bug, so the API returns `500` and logs an error instead of hiding it behind a `409`.

**Evidence.** 100 simultaneous requests were sent with the layers switched off one at a time. Each case ran 3 times on 18 December 2026, and ranges show the 3 runs:

| Case | Correct result | Both layers | Locks off | Locks and constraints off |
| --- | --- | --- | --- | --- |
| Downtown: 2 qualified technicians, 3 bays | 2 booked | 2 booked, no `500` | 2 booked, 12–23 `500` errors | **25–27 booked**, 156–169 overlapping pairs |
| Riverside: 2 qualified technicians, 1 bay | 1 booked | 1 booked, no `500` | 1 booked, 13–19 `500` errors | **7–19 booked**, 21–171 overlapping pairs |
| One vehicle, two dealerships | 1 booked | 1 booked, no `500` | 1 booked, 19 `500` errors | **20 booked**, 190 overlapping pairs |

The constraints keep the data correct on their own. The locks give every client a clear answer: `201` or `409`.

## 4. Technologies and decisions

| Choice | Why | Reconsider when |
| --- | --- | --- |
| ASP.NET Core 8 with controllers | Familiar and easy to review. Validation and `400` responses are built in. .NET 8 left support in November 2026, which is accepted for a demo | Going to production: move to .NET 10 LTS |
| PostgreSQL | Exclusion constraints and advisory locks prevent overlaps inside the database | Not expected within this scope |
| EF Core with Npgsql | Migrations and sample data are built in. Locks and constraints are written in SQL | Queries become hard to express in LINQ |
| One advisory lock per dealership | Simple, correct with the "fewest bookings" rule, and dealerships do not block each other | One dealership is busy enough for the lock to become a bottleneck |
| Pure `SchedulingRules` | All rules in one file, tested quickly without a database | Not expected |
| One API project, folders by feature | There is one feature, so layers or separate services would add work without benefit | Several independent features appear |
| Fixed UTC+7 offset in one class | All dealerships are in Vietnam, which has no daylight saving time | A dealership opens in another time zone: store an IANA time zone id per dealership |
| Migrations at API startup | `docker compose up` is the only step | Running several instances: make migration a separate deployment step |
| xUnit with Testcontainers | Concurrency must be tested on a real PostgreSQL. The EF Core in-memory database has no locks or constraints | Not expected |
| GitHub Actions | Every push is checked on a clean machine, including `docker compose up` | Not expected |

## 5. Observability

### Implemented

- **Structured JSON logs** on stdout, with UTC timestamps.
- **Correlation id** for every request: taken from `X-Correlation-Id` or generated, returned in the response header and in error bodies, and attached to every log line of the request.
- **Business events:** appointment booked (with appointment, dealership, technician and bay ids), booking rejected with `404`, `422` or `409` (with its `code`), and exclusion constraint violated (as an error).
- **Privacy:** logs contain ids only, never customer names, phone numbers, addresses or passwords.
- **`/health`** checks the database connection.

### Strategy for production (not implemented)

The design has one known bottleneck: bookings at the same dealership wait for each other. Metrics and traces focus on it. The tool is OpenTelemetry with the ASP.NET Core and Npgsql instrumentation, exporting to a backend such as Grafana.

| Metric | What it tells | Alert |
| --- | --- | --- |
| `appointments.lock_wait.duration` by dealership | **The most important one.** When it grows, the lock has become a bottleneck and the first step in [section 7](#next-steps) is due | p95 above 500 ms for 5 minutes |
| `appointments.constraint_violations` | Must always be 0, because the locks come first | Above 0: alert at once, the locking has a bug |
| `appointments.booked` by dealership | Booking volume | Unusual drop compared with the same hour last week |
| `appointments.rejected` by `code` and dealership | Many `NO_AVAILABILITY` results mean the dealership lacks technicians or bays | None, used for planning |
| `http.server.request.duration` | Latency and error rate per endpoint | More than 1% `5xx` for 5 minutes |
| Database connections in use | A request waiting for a lock holds a connection, so slow locks could exhaust the pool for every dealership | Above 80% of the pool |

The thresholds are starting points and have not been measured. Vehicle and correlation ids are never metric labels, because they have too many values.

**Traces** have one span for the request, one for waiting on the locks and one for each SQL statement, so a slow booking shows whether it waited or the query was slow.

**From alert to cause:** a metric shows that something is wrong. Filtering traces by time and dealership shows the slow step. Logs already carry the trace id, so a trace leads straight to the log lines of that request.

## 6. How GenAI was used in the design phase

I did not ask AI to "design the system" in one step. Claude Code proposed the design in stages. For open questions it had to present two options with pros and cons, and I chose. A second AI then cross-reviewed the design, and I decided which comments to accept.

| Question | What Claude Code proposed | What I decided |
| --- | --- | --- |
| Double booking | Advisory locks, with exclusion constraints behind them | Accepted, with tests that prove what each layer does |
| Endpoint listing free slots | Part of the first design | Removed. The brief asks for a check before confirming, and the booking call does that |
| Error codes | One general code for several kinds of invalid request | Followed the cross-review: one code per reason, `SERVICE_NOT_OFFERED` added, fixed order of checks |
| Time zones | The first API design did not say what happens without an offset | Followed the cross-review: reject a missing offset instead of guessing. The UTC+7 offset lives in one class |
| API style | Minimal API | Changed to controllers, which are familiar and easier to review |
| Several services per appointment | My idea. The AI worked out what it would cost | Left as an extension: it is unclear whether one technician must do everything |
| Checking the Testcontainers setup | An SSH tunnel to Docker in the development virtual machine | Replaced with GitHub Actions, a clean machine on every push |

The [README](../../README.md#ai-collaboration-narrative) describes how the AI was guided and checked during implementation.

## 7. Building for the future

### Known limits

- **Bookings at one dealership run one at a time.** Each takes a few short queries, which suits the volume of a single dealership.
- **A repeated request can mislead the client.** If a response is lost and the client sends the request again, it gets `409 VEHICLE_ALREADY_BOOKED` although the first attempt succeeded.
- **Some rules live only in the code.** The database does not check that the technician and bay belong to the dealership, or that the technician has the skill. The API guarantees this, but data written directly to the database is not checked.

### Next steps

| Need | Change |
| --- | --- |
| A very busy dealership | Lock by dealership **and day**. Appointments never cross midnight and "fewest bookings" counts within a day, so different days can be booked in parallel and stay correct |
| Safe retries | An `Idempotency-Key` header, stored with the response in the same transaction as the appointment |
| More API instances | Already possible, because the locks are in PostgreSQL. Run migrations as a separate step |
| Cancelling | Add a `cancelled` status. The exclusion constraints already apply to confirmed appointments only |
| Several services per appointment | A list of service types in a new table, once the rule for technicians is clear |
| Heavy reading | A read replica for viewing appointments |
