using Microsoft.EntityFrameworkCore;
using Scheduler.Api.Data;

const string ConnectionStringName = "Scheduler";

var builder = WebApplication.CreateBuilder(args);

// Fail fast at startup instead of running with a missing connection string
var connectionString = builder.Configuration.GetConnectionString(ConnectionStringName);
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        $"Connection string '{ConnectionStringName}' is missing. Set ConnectionStrings__{ConnectionStringName}.");
}

builder.Services.AddDbContext<SchedulerDbContext>(options =>
    options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

builder.Services.AddHealthChecks().AddDbContextCheck<SchedulerDbContext>();

var app = builder.Build();

// The API applies migrations on startup so "docker compose up" is the only step needed.
// Limitation: several instances starting together could run migrations concurrently (see architecture.md).
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.MapHealthChecks("/health");

app.Run();

// Lets WebApplicationFactory in integration tests reference Program
public partial class Program
{
}
