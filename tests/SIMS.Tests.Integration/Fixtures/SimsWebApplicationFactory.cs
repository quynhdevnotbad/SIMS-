// SIMS.Tests.Integration/Fixtures/SimsWebApplicationFactory.cs
// Provides an isolated WebApplicationFactory<Program> backed by a dedicated SQLite In-Memory connection per test.

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SIMS.Infrastructure.Email;
using SIMS.Infrastructure.Persistence.Ef;
using SIMS.Infrastructure.Services;

namespace SIMS.Tests.Integration.Fixtures;

public sealed class MutableFakeClock : IClock
{
    public DateTime UtcNow { get; set; }

    public MutableFakeClock(DateTime? initialUtc = null)
    {
        UtcNow = initialUtc ?? DateTime.UtcNow;
    }

    public void SetVietnamDate(int year, int month, int day, int hour = 10, int minute = 0)
    {
        // GMT+7 -> UTC is -7 hours
        UtcNow = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);
    }
}

public class SimsWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly SqliteConnection _keepAliveConnection;
    private readonly bool _seedData;
    private readonly IClock? _customClock;
    public FakeEmailSender FakeEmailSender { get; } = new();

    public SimsWebApplicationFactory(bool seedData = true, IClock? customClock = null)
    {
        _seedData = seedData;
        _customClock = customClock;
        _connectionString = $"Data Source=sims_test_{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        _keepAliveConnection = new SqliteConnection(_connectionString);
        _keepAliveConnection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["Database:SeedData"] = _seedData ? "true" : "false",
                ["ConnectionStrings:Sqlite"] = _connectionString,
                ["Email:EnableBackgroundWorker"] = "false",
                ["Email:DelayBetweenEmailsMs"] = "0",
                ["Email:Password"] = "",
                ["Authentication:Google:ClientId"] = "",
                ["Authentication:Google:ClientSecret"] = "",
                ["RateLimiting:AuthPermitLimit"] = "1000"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<SimsDbContext>>();
            services.RemoveAll<SimsDbContext>();

            services.AddDbContext<SimsDbContext>(options =>
            {
                options.UseSqlite(_connectionString);
            });

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(FakeEmailSender);

            if (_customClock != null)
            {
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(_customClock);
            }
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _keepAliveConnection.Close();
            _keepAliveConnection.Dispose();
        }
    }
}
