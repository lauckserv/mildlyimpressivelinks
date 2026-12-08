using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Options;

namespace MildlyImpressive.Web.Services;

public sealed record InviteResult(Invite Invite, string Link, bool EmailSent);

public sealed class InviteService(
    IDbContextFactory<AppDbContext> dbFactory,
    IAppEmailSender email,
    IOptionsMonitor<AppOptions> appOptions,
    ILogger<InviteService> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    public async Task<InviteResult> CreateAsync(string emailAddress, Guid? pageId, PageRole role, Guid createdBy, string fallbackBaseUrl, CancellationToken ct = default)
    {
        var addr = emailAddress.Trim();
        if (!System.Net.Mail.MailAddress.TryCreate(addr, out _))
            throw new PageValidationException(["Enter a valid email address."]);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var invite = new Invite
        {
            Email = addr,
            Token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)),
            PageId = pageId,
            Role = role,
            CreatedByUserId = createdBy,
            ExpiresAt = DateTimeOffset.UtcNow.Add(Lifetime),
        };
        db.Invites.Add(invite);
        await db.SaveChangesAsync(ct);

        var baseUrl = (appOptions.CurrentValue.BaseUrl ?? fallbackBaseUrl).TrimEnd('/');
        var link = $"{baseUrl}/account/invite/{invite.Token}";

        var pageName = pageId is null ? null : await db.Pages.Where(p => p.Id == pageId).Select(p => p.Name).FirstOrDefaultAsync(ct);
        var sent = false;
        if (email.IsConfigured)
        {
            try
            {
                var what = pageName is null ? "an account" : $"the page <b>{WebUtility.HtmlEncode(pageName)}</b> as {role}";
                await email.SendAsync(addr, "You've been invited",
                    $"<p>You've been invited to {what}.</p><p><a href=\"{WebUtility.HtmlEncode(link)}\">Accept the invitation</a></p><p>This link expires in {Lifetime.Days} days.</p>", ct);
                sent = true;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to send invite email");
            }
        }
        return new InviteResult(invite, link, sent);
    }

    public async Task<Invite?> GetValidAsync(string token, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = DateTimeOffset.UtcNow;
        return await db.Invites.AsNoTracking().Include(i => i.Page)
            .FirstOrDefaultAsync(i => i.Token == token && i.AcceptedAt == null && i.ExpiresAt > now, ct);
    }

    public async Task<bool> HasPendingForEmailAsync(string emailAddress, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var normalized = emailAddress.Trim().ToLowerInvariant();
        return await db.Invites.AnyAsync(i => i.Email.ToLower() == normalized && i.AcceptedAt == null && i.ExpiresAt > now, ct);
    }

    /// <summary>Accepts one invite (by token) or, when token is null, every pending invite addressed to the user's email.</summary>
    public async Task<Guid?> AcceptAsync(string? token, AppUser user, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var email = (user.Email ?? "").ToLowerInvariant();
        var invites = await db.Invites
            .Where(i => i.AcceptedAt == null && i.ExpiresAt > now)
            .Where(i => token != null ? i.Token == token : i.Email.ToLower() == email)
            .ToListAsync(ct);

        Guid? lastPage = null;
        foreach (var invite in invites)
        {
            invite.AcceptedAt = now;
            if (invite.PageId is not { } pageId) continue;
            lastPage = pageId;
            var member = await db.PageMembers.FirstOrDefaultAsync(m => m.PageId == pageId && m.UserId == user.Id, ct);
            if (member is null)
                db.PageMembers.Add(new PageMember { PageId = pageId, UserId = user.Id, Role = invite.Role });
            else if (invite.Role > member.Role)
                member.Role = invite.Role;
        }
        await db.SaveChangesAsync(ct);
        return lastPage;
    }

    public async Task<List<Invite>> ListPendingAsync(Guid? pageId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = DateTimeOffset.UtcNow;
        return await db.Invites.AsNoTracking()
            .Where(i => i.PageId == pageId && i.AcceptedAt == null && i.ExpiresAt > now)
            .OrderByDescending(i => i.CreatedAt).ToListAsync(ct);
    }

    public async Task RevokeAsync(Guid inviteId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Invites.Where(i => i.Id == inviteId).ExecuteDeleteAsync(ct);
    }
}
