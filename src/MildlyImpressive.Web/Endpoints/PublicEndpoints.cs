using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Metrics;
using MildlyImpressive.Web.Services;

namespace MildlyImpressive.Web.Endpoints;

public static class PublicEndpoints
{
    public static void MapPublicEndpoints(this WebApplication app)
    {
        // Click tracking redirect. Only ids of live links and social icons on published pages are accepted,
        // so /go is never an open redirect.
        app.MapGet("/go/{id:guid}", async (Guid id, HttpContext ctx, IDbContextFactory<AppDbContext> dbFactory, MetricsRecorder metrics) =>
        {
            await using var db = await dbFactory.CreateDbContextAsync(ctx.RequestAborted);
            var now = DateTimeOffset.UtcNow;
            var link = await (
                    from l in db.Links.AsNoTracking()
                    join c in db.LinkCollections on l.CollectionId equals c.Id
                    join p in db.Pages on c.PageId equals p.Id
                    where l.Id == id && p.IsPublished
                    select new { Link = l, c.PageId })
                .FirstOrDefaultAsync(ctx.RequestAborted);

            string? target = null;
            if (link is not null && link.Link.IsLive(now))
            {
                target = link.Link.Url;
                await metrics.RecordClickAsync(ctx, link.PageId, link.Link.Id, null);
            }
            else if (link is null)
            {
                var social = await (
                        from s in db.SocialLinks.AsNoTracking()
                        join p in db.Pages on s.PageId equals p.Id
                        where s.Id == id && p.IsPublished
                        select s)
                    .FirstOrDefaultAsync(ctx.RequestAborted);
                if (social is not null)
                {
                    target = social.Url;
                    await metrics.RecordClickAsync(ctx, social.PageId, null, social.Id);
                }
            }

            if (target is null || !UrlRules.IsAllowed(target)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers["X-Robots-Tag"] = "noindex";
            ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            return Results.Redirect(target, permanent: false);
        });

        app.MapGet("/media/{id:guid}", async (Guid id, HttpContext ctx, MediaStore media) =>
        {
            var asset = await media.GetAsync(id, ctx.RequestAborted);
            if (asset is null) return Results.NotFound();

            var path = media.FullPath(asset.StoredFileName);
            if (!File.Exists(path)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            ctx.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
            return Results.File(path, asset.ContentType, enableRangeProcessing: false);
        });

        // Pages set their own favicon with <link rel="icon">; answer the browser's default probe cheaply.
        app.MapGet("/favicon.ico", () => Results.NotFound());

        app.MapGet("/robots.txt", () => Results.Text(
            "User-agent: *\nAllow: /\nDisallow: /admin\nDisallow: /account\nDisallow: /go/\n", "text/plain"));
    }
}
