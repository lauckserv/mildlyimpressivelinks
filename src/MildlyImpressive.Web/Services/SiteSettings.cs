using Microsoft.EntityFrameworkCore;
using MildlyImpressive.Web.Data;

namespace MildlyImpressive.Web.Services;

/// <summary>Small key/value store in the database for values that must be shared across replicas.</summary>
public sealed class SiteSettings(IDbContextFactory<AppDbContext> dbFactory)
{
    public async Task<string> GetOrCreateAsync(string key, Func<string> factory, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var existing = await db.SiteSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        if (existing is not null) return existing.Value;

        db.SiteSettings.Add(new SiteSetting { Key = key, Value = factory() });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another replica created it first; fall through and read theirs.
        }
        await using var db2 = await dbFactory.CreateDbContextAsync(ct);
        return (await db2.SiteSettings.AsNoTracking().FirstAsync(s => s.Key == key, ct)).Value;
    }

    public async Task DeleteWherePrefixAsync(string prefix, Func<string, bool> predicate, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var keys = await db.SiteSettings.Where(s => s.Key.StartsWith(prefix)).Select(s => s.Key).ToListAsync(ct);
        var doomed = keys.Where(predicate).ToList();
        if (doomed.Count > 0) await db.SiteSettings.Where(s => doomed.Contains(s.Key)).ExecuteDeleteAsync(ct);
    }
}
