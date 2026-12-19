# Unified Service Scheduler

[![ci](https://github.com/lekhatiep/TheUnifiedServiceScheduler/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/lekhatiep/TheUnifiedServiceScheduler/actions/workflows/ci.yml)

Backend for booking vehicle service appointments (Scenario A). A client sends a vehicle, a service type, a dealership and a start time. The API finds a free service bay and a free qualified technician for the whole duration, then saves a confirmed appointment. It does not double-book, even when 100 requests want the same slot at the same time.

Built with ASP.NET Core 8, EF Core and PostgreSQL. The client side is stubbed with Swagger UI, the cURL examples below and the test suite.

| Document | Content |
| --- | --- |
| [System Design Document](docs/en/system_design_document.md) | Architecture, data flow, technology choices, observability, GenAI in the design phase |
| [Test catalog](docs/en/test_catalog.md) | Every test with its input and expected result |
| [docs/vi/](docs/vi/) | Working documents in Vietnamese: plan, decision log, coding rules. They record how the project was built with AI |

## Run

You need Git, and Docker Desktop (Windows/macOS) or Docker Engine with the Compose plugin (Linux). Make sure Docker is running.

```shell
git clone https://github.com/lekhatiep/TheUnifiedServiceScheduler.git
cd TheUnifiedServiceScheduler
```

Then start everything.

macOS/Linux:

```shell
cp .env.example .env && docker compose up --build
```

Windows PowerShell:

```powershell
Copy-Item .env.example .env; docker compose up --build
```

`.env.example` works as is for the demo. Change the password for real use.

Wait until <http://localhost:8080/health> returns `Healthy`, then open <http://localhost:8080/swagger>. The database is created and filled with sample data on the first start.

If port 8080 or 5432 is already in use, set `API_PORT` or `POSTGRES_PORT` in `.env`.

Stop with `docker compose down`. Add `-v` to delete the data as well.

## Try it

`startTime` must be 30 minutes to 30 days ahead, on a 30-minute mark, and include an offset. Dealerships are open 08:00–17:00 (UTC+7) every day. The examples book 09:00 two days from now. Run them in a second terminal.

macOS/Linux:

```shell
DAY=$(date -d "+2 days" +%F 2>/dev/null || date -v+2d +%F)

curl -i http://localhost:8080/api/appointments \
  -H "Content-Type: application/json" \
  -d '{"vehicleId":1,"serviceTypeId":2,"dealershipId":1,"startTime":"'$DAY'T09:00:00+07:00"}'

curl -i http://localhost:8080/api/appointments/1
```

Windows PowerShell:

```powershell
$day = (Get-Date).AddDays(2).ToString("yyyy-MM-dd")
$body = @{ vehicleId = 1; serviceTypeId = 2; dealershipId = 1; startTime = "${day}T09:00:00+07:00" } | ConvertTo-Json
Invoke-RestMethod http://localhost:8080/api/appointments -Method Post -ContentType "application/json" -Body $body
Invoke-RestMethod http://localhost:8080/api/appointments/1
```

The first call returns `201 Created` with the chosen technician and service bay. The second reads appointment 1; use the `id` from the first response if it is different. Times in responses are in UTC, so `09:00+07:00` comes back as `02:00+00:00`.

Change the request to see each kind of rejection:

| Change | Result |
| --- | --- |
| Send the same request again | `409 VEHICLE_ALREADY_BOOKED` |
| Book vehicle 2, then vehicle 3, at dealership 2 with service 1 at the same time | The second gets `409 NO_AVAILABILITY`, because that dealership has one bay |
| `serviceTypeId` 3 at dealership 2 | `422 SERVICE_NOT_OFFERED` |
| `startTime` at 09:15 | `422 INVALID_START_TIME` |
| `vehicleId` 999 | `404 VEHICLE_NOT_FOUND` |
| `startTime` without `+07:00` | `400 INVALID_REQUEST` |

Sample data:

| | Ids |
| --- | --- |
| Vehicles | 1–4 |
| Service types | 1 Oil Change (30 min), 2 Periodic Maintenance (60), 3 Brake Service (90), 4 Engine Diagnostics (120) |
| Dealerships | 1 Downtown (3 bays, all services), 2 Riverside (1 bay, services 1 and 2 only) |

Every response carries an `X-Correlation-Id` header. Use it to find the log lines of a booking in `docker compose logs api`.

## Test

You need a running Docker and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). A newer SDK also works if the ASP.NET Core 8 runtime is installed; check with `dotnet --list-runtimes`. No `.env` is needed: the integration tests start their own PostgreSQL with Testcontainers.

```shell
dotnet test
```

This runs 48 unit tests of the booking rules and 36 integration tests that call the real API on a real PostgreSQL.

Run one part only:

```shell
dotnet test tests/Scheduler.UnitTests
dotnet test tests/Scheduler.IntegrationTests --filter Category=Concurrency
```

To use an existing PostgreSQL instead of Testcontainers, set `TEST_DATABASE_CONNECTION_STRING`. The database must be named `scheduler_test`, because the tests delete data.

## Build and run from source

You need .NET as described in [Test](#test) and the `.env` file from [Run](#run). Start only the database, then give the API its connection string:

```shell
docker compose up -d postgres
dotnet user-secrets set "ConnectionStrings:Scheduler" "Host=localhost;Port=5432;Database=scheduler;Username=scheduler;Password=change_me" --project src/Scheduler.Api
dotnet run --project src/Scheduler.Api
```

Swagger UI is then at <http://localhost:5130/swagger>.

## Project structure

```text
src/Scheduler.Api/
  Appointments/   controller, BookingService (transaction, locks), SchedulingRules (pure business rules)
  Common/         error codes, correlation id
  Data/           entities, DbContext, migrations, sample data
tests/
  Scheduler.UnitTests/          booking rules, no database
  Scheduler.IntegrationTests/   real API on real PostgreSQL, including concurrency
```

## AI Collaboration Narrative

I used two AI tools in two roles. Claude Code wrote most of the code, tests and documents. A second AI cross-reviewed the plans and results to look for mistakes. I set the rules, decided which review comments to accept, chose between options and tried the software myself before committing.

### How I guided the AI

- **Rules in files.** The AI reads [CLAUDE.md](CLAUDE.md) and the [coding rules](docs/vi/coding_rule.md): keep it simple, change only what was asked, state assumptions instead of guessing.
- **Small stages.** Each stage has a task list and a definition of done in the [plan](docs/vi/plan_implement.md). The AI may not work ahead.
- **Two options for every open question.** The AI lists pros and cons and recommends one. I choose, and only then does it write code.
- **I own the history.** The AI shows me the changes before every commit and push. Only I merge.

### How I verified and refined its output

I ran the API and the tests at the end of each stage instead of relying on the AI's report. The second AI then reviewed the result. I passed on the comments I agreed with, and Claude Code had to check each one against the real code and say which were wrong. One comment claimed that a test date in the plan was wrong; the logs showed it was right, so it stayed.

Mistakes the AI made, and what caught them:

| Mistake | Caught by | Fix |
| --- | --- | --- |
| It said every failed request was logged. Only `500` errors were | I ran the API and saw no log | Added log events for booked and rejected requests |
| Some `400` responses had the wrong `Content-Type` | An integration test | Fixed the controller, not the test |
| Every `POST` returned `500` because of a misplaced `[Required]` | Calling the real API | Moved the attribute to the constructor parameters |
| `500` responses lost their correlation id | Stopping the database on purpose | Set the header just before the response is sent |
| The concurrency test was planned around the 4 sample vehicles, so it would have tested the vehicle rule instead of competition for technicians and bays | Cross-review by the second AI | The test creates 100 vehicles |
| The check that protects other databases from the tests ran after the API had already migrated the database | My question about unexpected test output | The check now runs before the API starts |

One problem was stopped before it reached the code. The second AI pointed out that a `startTime` without an offset should be rejected. Claude Code found why this matters: .NET accepts such a value and silently uses the time zone of the machine. On my computer (UTC+7) the result looks right, but in a container (UTC) every booking would be 7 hours off.

### How I ensured the final quality

- **Conditions for every commit:** no build warnings, formatting and tests pass, no passwords, documents match the code, and I have reviewed it.
- **A clean machine.** GitHub Actions runs all tests on every push. It also starts the system with Docker Compose, as described above, and books an appointment.
- **Proof that the tests can fail.** The protection against double booking was switched off, one layer at a time, under 100 simultaneous requests. Without the locks the data stayed correct, but clients got `500` errors. Without both layers, a slot with room for 2 appointments accepted up to 27. The numbers are in the [design document](docs/en/system_design_document.md#34-preventing-double-booking).

### What I learned

- An AI's report needs checking as much as its code.
- An AI rarely sees its own mistakes. A second one finds more, but it can be wrong too, so the final decision stays with me.
- Asking for two options makes the AI name the drawbacks, which gives me a real basis for deciding.
