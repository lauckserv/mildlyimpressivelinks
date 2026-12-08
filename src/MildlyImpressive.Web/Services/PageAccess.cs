using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MildlyImpressive.Web.Data;

namespace MildlyImpressive.Web.Services;

public enum PageAccessLevel { None = 0, Editor = 1, Owner = 2 }

public sealed record PageSummary(Guid Id, string Name, string Title, bool IsPublished, string Slug, PageAccessLevel Access);

/// <summary>
/// Authorization rules for pages. Site admins are treated as owners of every page.
/// Editors may change content and appearance; owners may also change the address, manage members and delete.
/// Always reads from the database so role changes apply immediately.
/// </summary>
public sealed class PageAccess(IDbContextFactory<AppDbContext> dbFactory)
{
    public static Guid? GetUserId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public async Task<bool> IsSiteAdminAsync(ClaimsPrincipal user, CancellationToken ct = default)
    {
        var id = GetUserId(user);
        if (id is null) return false;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users.AnyAsync(u => u.Id == id && u.IsSiteAdmin, ct);
    }

    public async Task<PageAccessLevel> GetAccessAsync(ClaimsPrincipal user, Guid pageId, CancellationToken ct = default)
    {
        var id = GetUserId(user);
        return id is null ? PageAccessLevel.None : await GetAccessAsync(id.Value, pageId, ct);
    }

    public async Task<PageAccessLevel> GetAccessAsync(Guid userId, Guid pageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var isAdmin = await db.Users.AnyAsync(u => u.Id == userId && u.IsSiteAdmin, ct);
        if (isAdmin && await db.Pages.AnyAsync(p => p.Id == pageId, ct)) return PageAccessLevel.Owner;

        var role = await db.PageMembers
            .Where(m => m.PageId == pageId && m.UserId == userId)
            .Select(m => (PageRole?)m.Role)
            .FirstOrDefaultAsync(ct);
        return role switch
        {
            PageRole.Owner => PageAccessLevel.Owner,
            PageRole.Editor => PageAccessLevel.Editor,
            _ => PageAccessLevel.None,
        };
    }

    public async Task<List<PageSummary>> ListPagesAsync(ClaimsPrincipal user, CancellationToken ct = default)
    {
        var userId = GetUserId(user);
        if (userId is null) return [];
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var isAdmin = await db.Users.AnyAsync(u => u.Id == userId && u.IsSiteAdmin, ct);

        var query = db.Pages.AsNoTracking();
        if (!isAdmin) query = query.Where(p => p.Members.Any(m => m.UserId == userId));

        var rows = await query
            .OrderBy(p => p.Name)
            .Select(p => new
            {
                p.Id, p.Name, p.Title, p.IsPublished,
                p.Slug,
                Role = p.Members.Where(m => m.UserId == userId).Select(m => (PageRole?)m.Role).FirstOrDefault(),
            })
            .ToListAsync(ct);

        return rows.Select(r => new PageSummary(r.Id, r.Name, r.Title, r.IsPublished, r.Slug,
            isAdmin || r.Role == PageRole.Owner ? PageAccessLevel.Owner : PageAccessLevel.Editor)).ToList();
    }
}
