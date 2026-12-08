using System.Text.Json;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using MildlyImpressive.Web.Theming;

namespace MildlyImpressive.Web.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    private static readonly JsonSerializerOptions ThemeJson = new(JsonSerializerDefaults.Web);

    public DbSet<Page> Pages => Set<Page>();
    public DbSet<PageMember> PageMembers => Set<PageMember>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<LinkCollection> LinkCollections => Set<LinkCollection>();
    public DbSet<Link> Links => Set<Link>();
    public DbSet<SocialLink> SocialLinks => Set<SocialLink>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<PageView> PageViews => Set<PageView>();
    public DbSet<LinkClick> LinkClicks => Set<LinkClick>();
    public DbSet<DailyPageStat> DailyPageStats => Set<DailyPageStat>();
    public DbSet<DailyLinkStat> DailyLinkStats => Set<DailyLinkStat>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Page>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(200);
            e.Property(p => p.Slug).HasMaxLength(Routing.Slugs.MaxLength);
            e.HasIndex(p => p.Slug).IsUnique();
            e.Property(p => p.Title).HasMaxLength(200);
            e.Property(p => p.Bio).HasMaxLength(2000);
            e.Property(p => p.MetaTitle).HasMaxLength(200);
            e.Property(p => p.MetaDescription).HasMaxLength(500);
            e.Property(p => p.Theme)
                .HasColumnType("jsonb")
                .HasConversion(
                    t => JsonSerializer.Serialize(t, ThemeJson),
                    s => JsonSerializer.Deserialize<PageTheme>(s, ThemeJson) ?? new PageTheme(),
                    new ValueComparer<PageTheme>(
                        (a, c) => JsonSerializer.Serialize(a, ThemeJson) == JsonSerializer.Serialize(c, ThemeJson),
                        t => JsonSerializer.Serialize(t, ThemeJson).GetHashCode(),
                        t => JsonSerializer.Deserialize<PageTheme>(JsonSerializer.Serialize(t, ThemeJson), ThemeJson)!));
            e.HasMany(p => p.Members).WithOne(m => m.Page).HasForeignKey(m => m.PageId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Collections).WithOne().HasForeignKey(c => c.PageId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.SocialLinks).WithOne().HasForeignKey(s => s.PageId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PageMember>(e =>
        {
            e.HasKey(m => new { m.PageId, m.UserId });
            e.HasOne(m => m.User).WithMany(u => u.Memberships).HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Invite>(e =>
        {
            e.Property(i => i.Email).HasMaxLength(256);
            e.Property(i => i.Token).HasMaxLength(100);
            e.HasIndex(i => i.Token).IsUnique();
            e.HasOne(i => i.Page).WithMany().HasForeignKey(i => i.PageId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LinkCollection>(e =>
        {
            e.Property(c => c.Title).HasMaxLength(200);
            e.Property(c => c.Description).HasMaxLength(1000);
            e.HasMany(c => c.Links).WithOne().HasForeignKey(l => l.CollectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => new { c.PageId, c.SortOrder });
        });

        b.Entity<Link>(e =>
        {
            e.Property(l => l.Title).HasMaxLength(200);
            e.Property(l => l.Subtitle).HasMaxLength(300);
            e.Property(l => l.Url).HasMaxLength(2048);
        });

        b.Entity<SocialLink>(e =>
        {
            e.Property(s => s.Url).HasMaxLength(2048);
            e.Property(s => s.Platform).HasConversion<string>().HasMaxLength(40);
        });

        b.Entity<MediaAsset>(e =>
        {
            e.Property(m => m.StoredFileName).HasMaxLength(300);
            e.Property(m => m.ContentType).HasMaxLength(100);
            e.Property(m => m.OriginalFileName).HasMaxLength(300);
            e.HasIndex(m => m.PageId);
        });

        b.Entity<SiteSetting>(e =>
        {
            e.HasKey(s => s.Key);
            e.Property(s => s.Key).HasMaxLength(100);
        });

        b.Entity<PageView>(e =>
        {
            e.Property(v => v.VisitorHash).HasMaxLength(64);
            e.Property(v => v.ReferrerHost).HasMaxLength(253);
            e.Property(v => v.DeviceType).HasMaxLength(20);
            e.Property(v => v.Browser).HasMaxLength(30);
            e.Property(v => v.Country).HasMaxLength(8);
            e.HasIndex(v => new { v.PageId, v.Timestamp });
            e.HasIndex(v => v.Timestamp);
        });

        b.Entity<LinkClick>(e =>
        {
            e.Property(c => c.VisitorHash).HasMaxLength(64);
            e.HasIndex(c => new { c.PageId, c.Timestamp });
            e.HasIndex(c => c.Timestamp);
        });

        b.Entity<DailyPageStat>(e => e.HasKey(s => new { s.PageId, s.Date }));

        b.Entity<DailyLinkStat>(e =>
        {
            e.HasIndex(s => new { s.PageId, s.Date });
        });
    }
}

/// <summary>Used by `dotnet ef` at design time so migrations can be generated without a running database.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=mildlyimpressive;Username=mildlyimpressive;Password=design-time")
            .Options;
        return new AppDbContext(options);
    }
}
