using Microsoft.EntityFrameworkCore;

namespace MildlyImpressive.Web.Data;

public static class Migrator
{
    /// <summary>Applies pending EF migrations, retrying while the database comes up (e.g. as a Kubernetes init container).</summary>
    public static async Task MigrateAsync(IServiceProvider services, ILogger logger, CancellationToken ct)
    {
        var factory = services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var db = await factory.CreateDbContextAsync(ct);
                var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
                if (pending.Count == 0)
                {
                    logger.LogInformation("Database schema is up to date");
                    return;
                }
                logger.LogInformation("Applying {Count} migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
                await db.Database.MigrateAsync(ct);
                logger.LogInformation("Migrations applied");
                return;
            }
            catch (Exception ex) when (attempt < 30 && ex is Npgsql.NpgsqlException or System.Net.Sockets.SocketException or TimeoutException)
            {
                logger.LogWarning("Database not reachable yet (attempt {Attempt}/30): {Message}", attempt, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
    }
}
