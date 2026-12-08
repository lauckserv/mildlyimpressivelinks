using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;

namespace MildlyImpressive.Web.Metrics;

/// <summary>In-memory buffer so recording a view or click never waits on the database.</summary>
public sealed class MetricsQueue
{
    private readonly Channel<object> _channel = Channel.CreateBounded<object>(new BoundedChannelOptions(20_000)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    public bool TryEnqueue(PageView v) => _channel.Writer.TryWrite(v);
    public bool TryEnqueue(LinkClick c) => _channel.Writer.TryWrite(c);
    public ChannelReader<object> Reader => _channel.Reader;
}

/// <summary>Builds view/click events from the HTTP request and queues them.</summary>
public sealed class MetricsRecorder(MetricsQueue queue, VisitorHasher hasher, IOptionsMonitor<MetricsOptions> options, ILogger<MetricsRecorder> logger)
{
    public async Task RecordViewAsync(HttpContext ctx, Guid pageId)
    {
        try
        {
            if (!ShouldTrack(ctx, out var ua)) return;
            var now = DateTimeOffset.UtcNow;
            queue.TryEnqueue(new PageView
            {
                PageId = pageId,
                Timestamp = now,
                VisitorHash = await HashAsync(ctx, now),
                ReferrerHost = ReferrerHost(ctx),
                DeviceType = ua.DeviceType,
                Browser = ua.Browser,
                Country = Country(ctx),
            });
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to record page view");
        }
    }

    public async Task RecordClickAsync(HttpContext ctx, Guid pageId, Guid? linkId, Guid? socialLinkId)
    {
        try
        {
            if (!ShouldTrack(ctx, out _)) return;
            var now = DateTimeOffset.UtcNow;
            queue.TryEnqueue(new LinkClick
            {
                PageId = pageId,
                LinkId = linkId,
                SocialLinkId = socialLinkId,
                Timestamp = now,
                VisitorHash = await HashAsync(ctx, now),
            });
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to record click");
        }
    }

    private static bool ShouldTrack(HttpContext ctx, out UserAgentInfo ua)
    {
        ua = UserAgentInfo.Parse(ctx.Request.Headers.UserAgent);
        if (ua.IsBot) return false;
        if (!HttpMethods.IsGet(ctx.Request.Method)) return false;
        // Don't count speculative prefetch/prerender requests.
        var purpose = ctx.Request.Headers["Sec-Purpose"].ToString() + ctx.Request.Headers["Purpose"].ToString();
        if (purpose.Contains("prefetch", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private Task<string> HashAsync(HttpContext ctx, DateTimeOffset now) =>
        hasher.HashAsync(now, ctx.Connection.RemoteIpAddress?.ToString(), ctx.Request.Headers.UserAgent.ToString(), ctx.RequestAborted);

    private static string? ReferrerHost(HttpContext ctx)
    {
        if (!Uri.TryCreate(ctx.Request.Headers.Referer.ToString(), UriKind.Absolute, out var r)) return null;
        var host = r.Host.ToLowerInvariant();
        if (host.Length == 0 || host == ctx.Request.Host.Host.ToLowerInvariant()) return null;
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    private string? Country(HttpContext ctx)
    {
        var header = options.CurrentValue.CountryHeader;
        if (string.IsNullOrWhiteSpace(header)) return null;
        var v = ctx.Request.Headers[header].ToString().Trim().ToUpperInvariant();
        return v.Length is >= 2 and <= 8 && v.All(char.IsAsciiLetterOrDigit) ? v : null;
    }
}

/// <summary>Drains the queue and batch-inserts events.</summary>
public sealed class MetricsWriter(MetricsQueue queue, IDbContextFactory<AppDbContext> dbFactory, ILogger<MetricsWriter> logger) : BackgroundService
{
    private const int BatchSize = 500;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<object>(BatchSize);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await queue.Reader.WaitToReadAsync(stoppingToken)) break;
                // Small delay lets bursts coalesce into one insert.
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                while (batch.Count < BatchSize && queue.Reader.TryRead(out var item)) batch.Add(item);
                await FlushAsync(batch, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to write {Count} metrics events; dropping them", batch.Count);
            }
            finally
            {
                batch.Clear();
            }
        }

        // Best effort flush on shutdown.
        while (queue.Reader.TryRead(out var item)) batch.Add(item);
        if (batch.Count > 0)
        {
            try { await FlushAsync(batch, CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning(ex, "Failed to flush metrics on shutdown"); }
        }
    }

    private async Task FlushAsync(List<object> batch, CancellationToken ct)
    {
        if (batch.Count == 0) return;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.PageViews.AddRange(batch.OfType<PageView>());
        db.LinkClicks.AddRange(batch.OfType<LinkClick>());
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Periodically aggregates raw events into daily tables and prunes old raw events and salts.
/// A Postgres advisory lock keeps multiple replicas from doing this at the same time.
/// </summary>
public sealed class MetricsRollupService(
    IDbContextFactory<AppDbContext> dbFactory,
    Services.SiteSettings settings,
    IOptionsMonitor<MetricsOptions> options,
    ILogger<MetricsRollupService> logger) : BackgroundService
{
    private const long AdvisoryLockKey = 0x6D696C646C79; // "mildly" in ASCII

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // First pass covers the whole retention window, so a fresh replica backfills any gaps.
        var firstRun = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                var days = firstRun ? options.CurrentValue.RawRetentionDays : 1;
                await RollupAsync(today.AddDays(-days), today, stoppingToken);
                firstRun = false;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Metrics rollup failed");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, options.CurrentValue.RollupIntervalMinutes)), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Recomputes daily stats for [fromDay, toDay] inclusive from raw events.</summary>
    public async Task RollupAsync(DateOnly fromDay, DateOnly toDay, CancellationToken ct)
    {
        var from = new DateTimeOffset(fromDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = new DateTimeOffset(toDay.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var locked = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock({AdvisoryLockKey}) AS \"Value\"").SingleAsync(ct);
        if (!locked)
        {
            logger.LogDebug("Another replica holds the rollup lock; skipping");
            return;
        }

        // Only rebuild days we still have raw data for, so pruned history is kept.
        var oldestRaw = await db.PageViews.MinAsync(v => (DateTimeOffset?)v.Timestamp, ct);
        var oldestClick = await db.LinkClicks.MinAsync(c => (DateTimeOffset?)c.Timestamp, ct);
        var oldest = new[] { oldestRaw, oldestClick }.Min();
        var floor = oldest is null
            ? new DateTimeOffset(toDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)
            : new DateTimeOffset(oldest.Value.UtcDateTime.Date, TimeSpan.Zero);
        if (floor > from) from = floor;
        var fromDate = DateOnly.FromDateTime(from.UtcDateTime);
        var toDate = toDay;

        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "DailyPageStats" WHERE "Date" >= {fromDate} AND "Date" <= {toDate};
            """, ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "DailyPageStats" ("PageId", "Date", "Views", "UniqueVisitors")
            SELECT "PageId", ("Timestamp" AT TIME ZONE 'UTC')::date, count(*), count(DISTINCT "VisitorHash")
            FROM "PageViews"
            WHERE "Timestamp" >= {from} AND "Timestamp" < {to}
            GROUP BY 1, 2;
            """, ct);
        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "DailyLinkStats" WHERE "Date" >= {fromDate} AND "Date" <= {toDate};
            """, ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "DailyLinkStats" ("PageId", "Date", "LinkId", "SocialLinkId", "Clicks", "UniqueClicks")
            SELECT "PageId", ("Timestamp" AT TIME ZONE 'UTC')::date, "LinkId", "SocialLinkId", count(*), count(DISTINCT "VisitorHash")
            FROM "LinkClicks"
            WHERE "Timestamp" >= {from} AND "Timestamp" < {to}
            GROUP BY 1, 2, 3, 4;
            """, ct);

        // Prune on whole-day boundaries so the oldest remaining raw day is always complete.
        var cutoff = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-Math.Max(1, options.CurrentValue.RawRetentionDays)), TimeSpan.Zero);
        var prunedViews = await db.PageViews.Where(v => v.Timestamp < cutoff).ExecuteDeleteAsync(ct);
        var prunedClicks = await db.LinkClicks.Where(c => c.Timestamp < cutoff).ExecuteDeleteAsync(ct);

        await tx.CommitAsync(ct);

        await settings.DeleteWherePrefixAsync(VisitorHasher.SaltPrefix,
            k => VisitorHasher.IsExpiredSaltKey(k, DateOnly.FromDateTime(DateTime.UtcNow)), ct);

        if (prunedViews + prunedClicks > 0)
            logger.LogInformation("Pruned {Views} views and {Clicks} clicks older than {Cutoff}", prunedViews, prunedClicks, cutoff);
    }
}
