using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MildlyImpressive.Web.Data;
using Npgsql;
using Testcontainers.PostgreSql;

namespace MildlyImpressive.Tests;

/// <summary>
/// Runs the real app against a throwaway Postgres database.
/// Uses TEST_PG_CONNECTION (a server the tests may create databases on) when set,
/// otherwise starts a Postgres container with Testcontainers.
/// </summary>
public sealed class AppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _serverConnection = "";
    private readonly string _database = "mildlyimpressive_test_" + Guid.NewGuid().ToString("N")[..12];
    private readonly string _mediaPath = Path.Combine(Path.GetTempPath(), "mildlyimpressive-test-media-" + Guid.NewGuid().ToString("N"));

    public string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        _serverConnection = Environment.GetEnvironmentVariable("TEST_PG_CONNECTION") ?? "";
        if (string.IsNullOrEmpty(_serverConnection))
        {
            _container = new PostgreSqlBuilder("postgres:17").Build();
            await _container.StartAsync();
            _serverConnection = _container.GetConnectionString();
        }

        await using (var conn = new NpgsqlConnection(_serverConnection))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{_database}\"", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        ConnectionString = new NpgsqlConnectionStringBuilder(_serverConnection) { Database = _database }.ConnectionString;

        // Building the host applies migrations (Database:MigrateOnStartup).
        _ = Services;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("App:TrustAllProxies", "false");
        builder.UseSetting("Media:Path", _mediaPath);
        builder.UseSetting("Metrics:RollupIntervalMinutes", "60");
    }

    public HttpClient Client() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });

    public async Task<AppUser> CreateUserAsync(string email, bool siteAdmin = false)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = email, Email = email, IsSiteAdmin = siteAdmin };
        var result = await users.CreateAsync(user, "test-password-123");
        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Description)));
        return user;
    }

    public AppDbContext Db() => Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        try
        {
            await using var conn = new NpgsqlConnection(_serverConnection);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        catch (NpgsqlException)
        {
        }
        if (_container is not null) await _container.DisposeAsync();
        try { Directory.Delete(_mediaPath, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
