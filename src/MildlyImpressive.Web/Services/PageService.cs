using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Routing;
using MildlyImpressive.Web.Social;
using Npgsql;

namespace MildlyImpressive.Web.Services;

public sealed class PageValidationException(IReadOnlyList<string> errors)
    : Exception(string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

/// <summary>Someone else saved the page after it was loaded into the editor.</summary>
public sealed class PageConflictException()
    : Exception("This page was changed by someone else after you opened it. Reload to see their changes.");

public sealed record MemberInfo(Guid UserId, string Email, string? DisplayName, PageRole Role);

public sealed class PageService(IDbContextFactory<AppDbContext> dbFactory, IMemoryCache cache)
{
    private static readonly TimeSpan PublicCacheTtl = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SlugCacheTtl = TimeSpan.FromSeconds(60);

    // ---------- Reading ----------

    /// <summary>Loads the full page graph (collections, links, socials) without tracking, ordered for display.</summary>
    public async Task<Page?> LoadAsync(Guid pageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Pages.AsNoTracking().AsSplitQuery()
            .Include(p => p.Collections.OrderBy(c => c.SortOrder))
                .ThenInclude(c => c.Links.OrderBy(l => l.SortOrder))
            .Include(p => p.SocialLinks.OrderBy(s => s.SortOrder))
            .FirstOrDefaultAsync(p => p.Id == pageId, ct);
    }

    /// <summary>Cached read used by the public page. Returns null for missing or unpublished pages.</summary>
    public async Task<Page?> GetPublicAsync(Guid pageId, CancellationToken ct = default)
    {
        var key = CacheKey(pageId);
        if (!cache.TryGetValue(key, out Page? page))
        {
            page = await LoadAsync(pageId, ct);
            cache.Set(key, page, PublicCacheTtl);
        }
        return page is { IsPublished: true } ? page : null;
    }

    /// <summary>Cached public read by address. <paramref name="slug"/> must already be normalized.</summary>
    public async Task<Page?> GetPublicBySlugAsync(string slug, CancellationToken ct = default)
    {
        var key = SlugKey(slug);
        if (!cache.TryGetValue(key, out Guid? pageId))
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            pageId = await db.Pages.Where(p => p.Slug == slug).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
            cache.Set(key, pageId, SlugCacheTtl);
        }
        return pageId is { } id ? await GetPublicAsync(id, ct) : null;
    }

    public void InvalidateCache(Guid pageId) => cache.Remove(CacheKey(pageId));

    private static string CacheKey(Guid id) => "page:" + id;
    private static string SlugKey(string slug) => "slug:" + slug;

    // ---------- Creating / deleting ----------

    public async Task<Page> CreateAsync(string name, string title, Guid ownerUserId, string slug, CancellationToken ct = default)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(name)) errors.Add("Name is required.");
        var (normalized, slugError) = Slugs.Validate(slug);
        if (slugError is not null) errors.Add(slugError);
        if (errors.Count > 0) throw new PageValidationException(errors);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await EnsureSlugAvailableAsync(db, normalized!, null, ct);

        var page = new Page
        {
            Name = name.Trim(),
            Slug = normalized!,
            Title = string.IsNullOrWhiteSpace(title) ? name.Trim() : title.Trim(),
        };
        page.Members.Add(new PageMember { UserId = ownerUserId, Role = PageRole.Owner });
        page.Collections.Add(new LinkCollection { Title = "Links", SortOrder = 0 });
        db.Pages.Add(page);
        await SaveSlugChangeAsync(db, ct);
        cache.Remove(SlugKey(page.Slug));
        return page;
    }

    public async Task DeleteAsync(Guid pageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var slug = await db.Pages.Where(p => p.Id == pageId).Select(p => p.Slug).FirstOrDefaultAsync(ct);
        await db.Pages.Where(p => p.Id == pageId).ExecuteDeleteAsync(ct);
        await db.MediaAssets.Where(m => m.PageId == pageId).ExecuteDeleteAsync(ct);
        if (slug is not null) cache.Remove(SlugKey(slug));
        InvalidateCache(pageId);
    }

    // ---------- Address ----------

    /// <summary>Moves the page to a new address. The old one stops working immediately (and can be claimed by another page).</summary>
    public async Task<string> ChangeSlugAsync(Guid pageId, string slug, CancellationToken ct = default)
    {
        var (normalized, error) = Slugs.Validate(slug);
        if (error is not null) throw new PageValidationException([error]);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var page = await db.Pages.FirstOrDefaultAsync(p => p.Id == pageId, ct)
            ?? throw new PageValidationException(["The page no longer exists."]);
        if (page.Slug == normalized) return page.Slug;

        await EnsureSlugAvailableAsync(db, normalized!, pageId, ct);
        var old = page.Slug;
        page.Slug = normalized!;
        await SaveSlugChangeAsync(db, ct);
        cache.Remove(SlugKey(old));
        cache.Remove(SlugKey(page.Slug));
        InvalidateCache(pageId);
        return page.Slug;
    }

    private static async Task EnsureSlugAvailableAsync(AppDbContext db, string slug, Guid? exceptPageId, CancellationToken ct)
    {
        if (await db.Pages.AnyAsync(p => p.Slug == slug && p.Id != exceptPageId, ct))
            throw new PageValidationException([$"\"{slug}\" is already taken by another page."]);
    }

    /// <summary>Saves, turning a lost race on the unique slug index into a friendly validation error.</summary>
    private static async Task SaveSlugChangeAsync(AppDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new PageValidationException(["That address was just taken by another page."]);
        }
    }

    // ---------- Saving the editor graph ----------

    /// <summary>
    /// Persists profile, theme, collections, links and social links from an edited (detached) graph.
    /// Items are matched by Id: new Ids are inserted, missing ones deleted, sort order follows list order.
    /// </summary>
    public async Task SaveContentAsync(Page edited, bool allowCustomCss, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var mediaIds = (await db.MediaAssets.Where(m => m.PageId == edited.Id).Select(m => m.Id).ToListAsync(ct)).ToHashSet();
        Validate(edited, mediaIds);

        var page = await db.Pages.AsSplitQuery()
            .Include(p => p.Collections).ThenInclude(c => c.Links)
            .Include(p => p.SocialLinks)
            .FirstOrDefaultAsync(p => p.Id == edited.Id, ct)
            ?? throw new PageValidationException(["The page no longer exists."]);

        if (page.UpdatedAt != edited.UpdatedAt)
            throw new PageConflictException();

        page.Name = edited.Name.Trim();
        page.Title = edited.Title.Trim();
        page.Bio = Blank(edited.Bio);
        page.AvatarMediaId = edited.AvatarMediaId;
        page.HeaderMediaId = edited.HeaderMediaId;
        page.MetaTitle = Blank(edited.MetaTitle);
        page.MetaDescription = Blank(edited.MetaDescription);
        page.OgImageMediaId = edited.OgImageMediaId;
        page.FaviconMediaId = edited.FaviconMediaId;
        page.IsPublished = edited.IsPublished;
        page.UpdatedAt = DateTimeOffset.UtcNow;

        var theme = edited.Theme.Clone();
        if (!allowCustomCss) theme.CustomCss = page.Theme.CustomCss;
        page.Theme = theme;

        // Links can move between collections, so index existing links across the whole page.
        var existingLinks = page.Collections.SelectMany(c => c.Links).ToDictionary(l => l.Id);
        var keptLinkIds = new HashSet<Guid>();

        for (var ci = 0; ci < edited.Collections.Count; ci++)
        {
            var ec = edited.Collections[ci];
            var c = page.Collections.FirstOrDefault(x => x.Id == ec.Id);
            if (c is null)
            {
                // Add explicitly: with a client-generated key EF would otherwise assume it already exists.
                c = new LinkCollection { Id = ec.Id, PageId = page.Id };
                db.LinkCollections.Add(c);
                page.Collections.Add(c);
            }
            c.Title = ec.Title.Trim();
            c.Description = Blank(ec.Description);
            c.IsVisible = ec.IsVisible;
            c.IsCollapsible = ec.IsCollapsible;
            c.SortOrder = ci;

            for (var li = 0; li < ec.Links.Count; li++)
            {
                var el = ec.Links[li];
                if (!existingLinks.TryGetValue(el.Id, out var l))
                {
                    l = new Link { Id = el.Id };
                    db.Links.Add(l);
                }
                l.CollectionId = c.Id;
                l.Title = el.Title.Trim();
                l.Subtitle = Blank(el.Subtitle);
                l.Url = UrlRules.NormalizeLinkUrl(el.Url)!;
                l.ThumbnailMediaId = el.ThumbnailMediaId;
                l.IsEnabled = el.IsEnabled;
                l.StartsAt = el.StartsAt?.ToUniversalTime();
                l.EndsAt = el.EndsAt?.ToUniversalTime();
                l.SortOrder = li;
                keptLinkIds.Add(l.Id);
            }
        }

        foreach (var removed in existingLinks.Values.Where(l => !keptLinkIds.Contains(l.Id)))
            db.Links.Remove(removed);

        db.ChangeTracker.DetectChanges();
        var keptCollectionIds = edited.Collections.Select(c => c.Id).ToHashSet();
        foreach (var removed in page.Collections.Where(c => !keptCollectionIds.Contains(c.Id)).ToList())
            db.LinkCollections.Remove(removed);

        var existingSocial = page.SocialLinks.ToDictionary(s => s.Id);
        for (var si = 0; si < edited.SocialLinks.Count; si++)
        {
            var es = edited.SocialLinks[si];
            if (!existingSocial.Remove(es.Id, out var s))
            {
                s = new SocialLink { Id = es.Id, PageId = page.Id };
                db.SocialLinks.Add(s);
            }
            s.Platform = es.Platform;
            s.Url = SocialPlatforms.NormalizeUrl(es.Platform, es.Url);
            s.SortOrder = si;
        }
        db.SocialLinks.RemoveRange(existingSocial.Values);

        await db.SaveChangesAsync(ct);
        InvalidateCache(page.Id);
    }

    internal static void Validate(Page p, IReadOnlySet<Guid> pageMediaIds)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(p.Name)) errors.Add("Page name is required.");
        if (string.IsNullOrWhiteSpace(p.Title)) errors.Add("Page title is required.");

        foreach (var c in p.Collections)
        {
            if (string.IsNullOrWhiteSpace(c.Title)) errors.Add("Every collection needs a title.");
            foreach (var l in c.Links)
            {
                var label = string.IsNullOrWhiteSpace(l.Title) ? "(untitled link)" : $"\"{l.Title}\"";
                if (string.IsNullOrWhiteSpace(l.Title)) errors.Add($"A link in \"{c.Title}\" needs a title.");
                if (UrlRules.NormalizeLinkUrl(l.Url) is null) errors.Add($"Link {label} has an invalid URL (http, https, mailto, tel or sms only).");
                if (l.StartsAt is not null && l.EndsAt is not null && l.EndsAt <= l.StartsAt) errors.Add($"Link {label} ends before it starts.");
                CheckMedia(l.ThumbnailMediaId, $"Thumbnail for {label}");
            }
        }

        foreach (var s in p.SocialLinks)
        {
            var info = SocialPlatforms.Get(s.Platform);
            if (string.IsNullOrWhiteSpace(s.Url) || !UrlRules.IsAllowed(SocialPlatforms.NormalizeUrl(s.Platform, s.Url)))
                errors.Add($"{info.DisplayName} link is not a valid URL.");
        }

        CheckMedia(p.AvatarMediaId, "Avatar");
        CheckMedia(p.HeaderMediaId, "Header image");
        CheckMedia(p.OgImageMediaId, "Share image");
        CheckMedia(p.FaviconMediaId, "Favicon");
        CheckMedia(p.Theme.BackgroundImageMediaId, "Background image");

        if (errors.Count > 0) throw new PageValidationException(errors.Distinct().ToList());

        void CheckMedia(Guid? id, string what)
        {
            if (id is not null && !pageMediaIds.Contains(id.Value)) errors.Add($"{what} refers to an image that does not belong to this page.");
        }
    }

    // ---------- Members ----------

    public async Task<List<MemberInfo>> ListMembersAsync(Guid pageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.PageMembers.Where(m => m.PageId == pageId)
            .OrderByDescending(m => m.Role).ThenBy(m => m.User!.Email)
            .Select(m => new MemberInfo(m.UserId, m.User!.Email!, m.User.DisplayName, m.Role))
            .ToListAsync(ct);
    }

    public async Task SetMemberRoleAsync(Guid pageId, Guid userId, PageRole role, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var m = await db.PageMembers.FirstOrDefaultAsync(x => x.PageId == pageId && x.UserId == userId, ct);
        if (m is null) return;
        if (m.Role == PageRole.Owner && role != PageRole.Owner) await EnsureAnotherOwnerAsync(db, pageId, userId, ct);
        m.Role = role;
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveMemberAsync(Guid pageId, Guid userId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var m = await db.PageMembers.FirstOrDefaultAsync(x => x.PageId == pageId && x.UserId == userId, ct);
        if (m is null) return;
        if (m.Role == PageRole.Owner) await EnsureAnotherOwnerAsync(db, pageId, userId, ct);
        db.PageMembers.Remove(m);
        await db.SaveChangesAsync(ct);
    }

    private static async Task EnsureAnotherOwnerAsync(AppDbContext db, Guid pageId, Guid userId, CancellationToken ct)
    {
        if (!await db.PageMembers.AnyAsync(x => x.PageId == pageId && x.UserId != userId && x.Role == PageRole.Owner, ct))
            throw new PageValidationException(["A page must keep at least one owner."]);
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
