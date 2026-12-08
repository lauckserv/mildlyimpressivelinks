using Microsoft.EntityFrameworkCore;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Social;

namespace MildlyImpressive.Web.Metrics;

public sealed record DailyPoint(DateOnly Date, int Views, int Uniques, int Clicks);
public sealed record ClickRow(string Label, string Group, int Clicks, int UniqueClicks);
public sealed record CountRow(string Label, int Count);

public sealed record PageMetrics(
    int Views, int Uniques, int Clicks, double ClickThroughRate,
    IReadOnlyList<DailyPoint> Daily,
    IReadOnlyList<ClickRow> Links,
    IReadOnlyList<CountRow> Referrers,
    IReadOnlyList<CountRow> Devices,
    IReadOnlyList<CountRow> Browsers,
    IReadOnlyList<CountRow> Countries);

public sealed record PageQuickStats(Guid PageId, int Views, int Clicks);

public sealed class MetricsQueryService(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>Metrics for [from, to] inclusive (UTC days). Totals come from daily rollups; breakdowns from raw events.</summary>
    public async Task<PageMetrics> GetAsync(Guid pageId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var pageDays = await db.DailyPageStats.AsNoTracking()
            .Where(s => s.PageId == pageId && s.Date >= from && s.Date <= to)
            .ToDictionaryAsync(s => s.Date, ct);
        var linkDays = await db.DailyLinkStats.AsNoTracking()
            .Where(s => s.PageId == pageId && s.Date >= from && s.Date <= to)
            .ToListAsync(ct);
        var clicksByDay = linkDays.GroupBy(s => s.Date).ToDictionary(g => g.Key, g => g.Sum(s => s.Clicks));

        var daily = new List<DailyPoint>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            pageDays.TryGetValue(d, out var ps);
            daily.Add(new DailyPoint(d, ps?.Views ?? 0, ps?.UniqueVisitors ?? 0, clicksByDay.GetValueOrDefault(d)));
        }

        // Name the clicked items using current links; removed items are still listed.
        var linkNames = await db.Links.AsNoTracking()
            .Join(db.LinkCollections, l => l.CollectionId, c => c.Id, (l, c) => new { l.Id, l.Title, Collection = c.Title, c.PageId })
            .Where(x => x.PageId == pageId)
            .ToDictionaryAsync(x => x.Id, x => (x.Title, x.Collection), ct);
        var socialNames = await db.SocialLinks.AsNoTracking()
            .Where(s => s.PageId == pageId)
            .ToDictionaryAsync(s => s.Id, s => s.Platform, ct);

        var links = linkDays
            .GroupBy(s => (s.LinkId, s.SocialLinkId))
            .Select(g =>
            {
                string label, group;
                if (g.Key.LinkId is { } lid)
                {
                    (label, group) = linkNames.TryGetValue(lid, out var n) ? (n.Title, n.Collection) : ("(deleted link)", "Links");
                }
                else if (g.Key.SocialLinkId is { } sid && socialNames.TryGetValue(sid, out var p))
                {
                    (label, group) = (SocialPlatforms.Get(p).DisplayName, "Social icons");
                }
                else
                {
                    (label, group) = ("(deleted social link)", "Social icons");
                }
                return new ClickRow(label, group, g.Sum(x => x.Clicks), g.Sum(x => x.UniqueClicks));
            })
            .OrderByDescending(r => r.Clicks)
            .ToList();

        var fromTs = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toTs = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var views = db.PageViews.AsNoTracking().Where(v => v.PageId == pageId && v.Timestamp >= fromTs && v.Timestamp < toTs);

        var referrers = await TopAsync(views.GroupBy(v => v.ReferrerHost ?? "(direct)"), 15, ct);
        var devices = await TopAsync(views.GroupBy(v => v.DeviceType), 10, ct);
        var browsers = await TopAsync(views.GroupBy(v => v.Browser), 10, ct);
        var countries = await TopAsync(views.Where(v => v.Country != null).GroupBy(v => v.Country!), 15, ct);

        var totalViews = daily.Sum(d => d.Views);
        var totalClicks = daily.Sum(d => d.Clicks);
        return new PageMetrics(
            totalViews,
            daily.Sum(d => d.Uniques),
            totalClicks,
            totalViews == 0 ? 0 : (double)totalClicks / totalViews,
            daily, links, referrers, devices, browsers, countries);
    }

    private static async Task<List<CountRow>> TopAsync(IQueryable<IGrouping<string, PageView>> groups, int take, CancellationToken ct)
    {
        var rows = await groups
            .Select(g => new { g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count)
            .Take(take)
            .ToListAsync(ct);
        return rows.Select(r => new CountRow(r.Key, r.Count)).ToList();
    }

    public async Task<Dictionary<Guid, PageQuickStats>> GetQuickStatsAsync(IReadOnlyCollection<Guid> pageIds, int days, CancellationToken ct = default)
    {
        var from = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-(days - 1));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var views = await db.DailyPageStats.Where(s => pageIds.Contains(s.PageId) && s.Date >= from)
            .GroupBy(s => s.PageId).Select(g => new { g.Key, Views = g.Sum(x => x.Views) })
            .ToDictionaryAsync(x => x.Key, x => x.Views, ct);
        var clicks = await db.DailyLinkStats.Where(s => pageIds.Contains(s.PageId) && s.Date >= from)
            .GroupBy(s => s.PageId).Select(g => new { g.Key, Clicks = g.Sum(x => x.Clicks) })
            .ToDictionaryAsync(x => x.Key, x => x.Clicks, ct);
        return pageIds.ToDictionary(id => id, id => new PageQuickStats(id, views.GetValueOrDefault(id), clicks.GetValueOrDefault(id)));
    }
}
