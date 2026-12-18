using Microsoft.EntityFrameworkCore;
using Scheduler.Api.Appointments;
using Scheduler.Api.Common;
using Scheduler.Api.Data;

const string ConnectionStringName = "Scheduler";

var builder = WebApplication.CreateBuilder(args);

// Structured JSON logs on stdout; scopes carry the correlation id into every log line of a request
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

// Fail fast at startup instead of running with a missing connection string
var connectionString = builder.Configuration.GetConnectionString(ConnectionStringName);
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        $"Connection string '{ConnectionStringName}' is missing. Set ConnectionStrings__{ConnectionStringName}.");
}

builder.Services.AddDbContext<SchedulerDbContext>(options =>
    options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<BookingService>();

builder.Services.AddControllers();
builder.Services.AddApiErrors();
builder.Services.AddHealthChecks().AddDbContextCheck<SchedulerDbContext>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// The API applies migrations on startup so "docker compose up" is the only step needed.
// Limitation: several instances starting together could run migrations concurrently (see architecture.md).
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
    await dbContext.Database.MigrateAsync();
}

// Correlation id first, so error responses and logs written by later middleware carry it
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();

// Swagger UI is the stubbed client of this backend, so it is enabled in every environment
app.UseSwagger();
app.UseSwaggerUI();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();

// Lets WebApplicationFactory in integration tests reference Program
public partial class Program
{
}
