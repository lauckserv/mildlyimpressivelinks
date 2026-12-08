using Microsoft.AspNetCore.Identity;
using MildlyImpressive.Web.Social;
using MildlyImpressive.Web.Theming;

namespace MildlyImpressive.Web.Data;

public sealed class AppUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }
    public bool IsSiteAdmin { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<PageMember> Memberships { get; set; } = [];
}

public sealed class Page
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";

    /// <summary>The page's address, <c>/{Slug}</c>. Lowercase; see <see cref="Routing.Slugs"/>.</summary>
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Bio { get; set; }
    public Guid? AvatarMediaId { get; set; }
    public Guid? HeaderMediaId { get; set; }
    public bool IsPublished { get; set; } = true;

    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }
    public Guid? OgImageMediaId { get; set; }
    public Guid? FaviconMediaId { get; set; }

    public PageTheme Theme { get; set; } = new();

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<PageMember> Members { get; set; } = [];
    public List<LinkCollection> Collections { get; set; } = [];
    public List<SocialLink> SocialLinks { get; set; } = [];
}

public enum PageRole
{
    Editor = 0,
    Owner = 1,
}

public sealed class PageMember
{
    public Guid PageId { get; set; }
    public Page? Page { get; set; }
    public Guid UserId { get; set; }
    public AppUser? User { get; set; }
    public PageRole Role { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Invite
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Email { get; set; } = "";
    public string Token { get; set; } = "";

    /// <summary>Page to join on acceptance; null for an account-only invite created by a site admin.</summary>
    public Guid? PageId { get; set; }
    public Page? Page { get; set; }
    public PageRole Role { get; set; }

    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
}

public sealed class LinkCollection
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid PageId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool IsCollapsible { get; set; }

    public List<Link> Links { get; set; } = [];
}

public sealed class Link
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid CollectionId { get; set; }
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string? Subtitle { get; set; }
    public Guid? ThumbnailMediaId { get; set; }
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset? StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }

    public bool IsLive(DateTimeOffset now) =>
        IsEnabled && (StartsAt is null || StartsAt <= now) && (EndsAt is null || EndsAt > now);
}

public sealed class SocialLink
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid PageId { get; set; }
    public SocialPlatform Platform { get; set; }
    public string Url { get; set; } = "";
    public int SortOrder { get; set; }
}

public sealed class MediaAsset
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid PageId { get; set; }
    public string StoredFileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string? OriginalFileName { get; set; }
    public long Size { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SiteSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

// ---- Metrics ----

public sealed class PageView
{
    public long Id { get; set; }
    public Guid PageId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public string VisitorHash { get; set; } = "";
    public string? ReferrerHost { get; set; }
    public string DeviceType { get; set; } = "";
    public string Browser { get; set; } = "";
    public string? Country { get; set; }
}

public sealed class LinkClick
{
    public long Id { get; set; }
    public Guid PageId { get; set; }
    public Guid? LinkId { get; set; }
    public Guid? SocialLinkId { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public string VisitorHash { get; set; } = "";
}

public sealed class DailyPageStat
{
    public Guid PageId { get; set; }
    public DateOnly Date { get; set; }
    public int Views { get; set; }
    public int UniqueVisitors { get; set; }
}

public sealed class DailyLinkStat
{
    public long Id { get; set; }
    public Guid PageId { get; set; }
    public DateOnly Date { get; set; }
    public Guid? LinkId { get; set; }
    public Guid? SocialLinkId { get; set; }
    public int Clicks { get; set; }
    public int UniqueClicks { get; set; }
}
