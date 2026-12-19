using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Scheduler.Api.Data;
using Testcontainers.PostgreSql;

namespace Scheduler.IntegrationTests;

/// <summary>
/// Runs the real API against a real PostgreSQL, with a fixed clock.
/// Uses the database in TEST_DATABASE_CONNECTION_STRING when it is set, otherwise starts a container.
/// </summary>
public class SchedulerApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    // Vehicles created by tests use this prefix so they can be removed without touching the seed data
    public const string TestLicensePlatePrefix = "TEST-";

    private const string ConnectionStringVariable = "TEST_DATABASE_CONNECTION_STRING";
    private const string TestDatabaseName = "scheduler_test";

    // Keep in step with docker-compose.yml
    private const string PostgresImage = "postgres:18.7";

    // PostgreSQL accepts 100 connections by default. Without a limit the concurrency tests could use all of them.
    private const int MaxTestConnections = 20;

    // 2026-12-18 08:00 local time, so booking days in the tests never depend on the real date
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 1, 0, 0, TimeSpan.Zero);

    private PostgreSqlContainer? _container;
    private string _connectionString = string.Empty;

    public async Task InitializeAsync()
    {
        string? connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            _container = new PostgreSqlBuilder(PostgresImage).WithDatabase(TestDatabaseName).Build();
            await _container.StartAsync();
            connectionString = _container.GetConnectionString();
        }

        var connection = new NpgsqlConnectionStringBuilder(connectionString)
        {
            MaxPoolSize = MaxTestConnections,
        };

        // Checked before the API starts, because the API runs migrations on startup and the tests delete data
        if (connection.Database != TestDatabaseName)
        {
            throw new InvalidOperationException(
                $"Integration tests delete data and only run on database '{TestDatabaseName}', not '{connection.Database}'.");
        }

        _connectionString = connection.ConnectionString;
    }

    public async Task ResetDataAsync()
    {
        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();

        // Checked again on the connection the API really uses, because the next lines delete data
        string databaseName = dbContext.Database.GetDbConnection().Database;
        if (databaseName != TestDatabaseName)
        {
            throw new InvalidOperationException(
                $"Integration tests delete data and only run on database '{TestDatabaseName}', not '{databaseName}'.");
        }

        await dbContext.Appointments.ExecuteDeleteAsync();
        await dbContext.Vehicles.Where(v => v.LicensePlate.StartsWith(TestLicensePlatePrefix)).ExecuteDeleteAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Scheduler", _connectionString);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now)));
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}
