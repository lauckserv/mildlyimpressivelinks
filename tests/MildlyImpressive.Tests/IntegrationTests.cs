using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Metrics;
using MildlyImpressive.Web.Services;

namespace MildlyImpressive.Tests;

public sealed class IntegrationTests(AppFactory app) : IClassFixture<AppFactory>
{
    private const string BrowserUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36";

    private PageService Pages => app.Services.GetRequiredService<PageService>();
    private PageAccess Access => app.Services.GetRequiredService<PageAccess>();

    /// <summary>Creates a page at /{slug} with one collection holding one link.</summary>
    private async Task<(Page Page, Link Link, AppUser Owner)> CreatePageAsync(string slug, string url = "https://example.com/target")
    {
        var owner = await app.CreateUserAsync($"owner-{Guid.NewGuid():N}@example.com");
        var created = await Pages.CreateAsync("Test " + slug, "Title " + slug, owner.Id, slug);
        var page = (await Pages.LoadAsync(created.Id))!;
        var link = new Link { Title = "Target", Url = url };
        page.Collections[0].Links.Add(link);
        page.SocialLinks.Add(new SocialLink { Platform = MildlyImpressive.Web.Social.SocialPlatform.GitHub, Url = "github.com/example" });
        await Pages.SaveContentAsync(page, allowCustomCss: false);
        return ((await Pages.LoadAsync(created.Id))!, link, owner);
    }

    [Fact]
    public async Task Unknown_or_malformed_slug_returns_404()
    {
        var client = app.Client();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/nobody-here")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/not.a.slug")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/favicon.ico")).StatusCode);
    }

    [Fact]
    public async Task Public_page_and_landing_render_without_scripts()
    {
        var (page, _, _) = await CreatePageAsync("render");
        var client = app.Client();

        var html = await client.GetStringAsync("/render");
        Assert.Contains(page.Title, html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("admin.css", html);

        var landing = await client.GetStringAsync("/");
        Assert.Contains("Mildly Impressive Links", landing);
        Assert.DoesNotContain("<script", landing);
    }

    [Fact]
    public async Task Slug_lookup_redirects_to_the_lowercase_address()
    {
        await CreatePageAsync("casey");
        var res = await app.Client().GetAsync("/Casey");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/casey", res.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task Admin_requires_sign_in()
    {
        var client = app.Client();
        var res = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/account/login", res.Headers.Location!.PathAndQuery, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account/login")).StatusCode);
    }

    [Fact]
    public async Task Pages_cannot_be_framed_by_other_sites()
    {
        var client = app.Client();
        foreach (var path in new[] { "/", "/account/login" })
        {
            var res = await client.GetAsync(path);
            Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
            Assert.Equal("frame-ancestors 'none'", res.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        }
    }

    [Fact]
    public async Task Unpublished_page_is_not_served()
    {
        var (page, link, _) = await CreatePageAsync("draft");
        page.IsPublished = false;
        await Pages.SaveContentAsync(page, false);
        var client = app.Client();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/draft")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/go/{link.Id:N}")).StatusCode);
    }

    [Fact]
    public async Task Go_redirects_only_to_known_links()
    {
        var (page, link, _) = await CreatePageAsync("go-a", "https://example.com/a");
        var client = app.Client();

        var ok = await client.GetAsync($"/go/{link.Id:N}");
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal("https://example.com/a", ok.Headers.Location!.ToString());

        var social = await client.GetAsync($"/go/{page.SocialLinks[0].Id:N}");
        Assert.Equal(HttpStatusCode.Redirect, social.StatusCode);
        Assert.Equal("https://github.com/example", social.Headers.Location!.ToString());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/go/{Guid.NewGuid():N}")).StatusCode);
    }

    [Fact]
    public async Task Disabled_and_scheduled_links_are_hidden_and_not_redirected()
    {
        var (page, link, _) = await CreatePageAsync("sched", "https://example.com/hidden");
        var l = page.Collections[0].Links.Single(x => x.Id == link.Id);
        l.StartsAt = DateTimeOffset.UtcNow.AddDays(1);
        await Pages.SaveContentAsync(page, false);

        var client = app.Client();
        Assert.DoesNotContain("/go/" + link.Id.ToString("N"), await client.GetStringAsync("/sched"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/go/{link.Id:N}")).StatusCode);
    }

    [Fact]
    public async Task Slugs_are_unique_reserved_words_are_refused_and_changes_apply_at_once()
    {
        var (page, _, owner) = await CreatePageAsync("dup-a");
        await Assert.ThrowsAsync<PageValidationException>(() => Pages.CreateAsync("Other", "", owner.Id, "DUP-A"));
        await Assert.ThrowsAsync<PageValidationException>(() => Pages.CreateAsync("Other", "", owner.Id, "admin"));
        await Assert.ThrowsAsync<PageValidationException>(() => Pages.ChangeSlugAsync(page.Id, "account"));
        await Assert.ThrowsAsync<PageValidationException>(() => Pages.ChangeSlugAsync(page.Id, "no spaces"));

        var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dup-a")).StatusCode); // warm the cache
        Assert.Equal("dup-b", await Pages.ChangeSlugAsync(page.Id, " Dup-B "));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/dup-b")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/dup-a")).StatusCode);

        // The old address is free again.
        var reuse = await Pages.CreateAsync("Reuse", "", owner.Id, "dup-a");
        Assert.Equal("dup-a", reuse.Slug);
    }

    [Fact]
    public async Task Access_levels_follow_membership_and_site_admin()
    {
        var (page, _, owner) = await CreatePageAsync("access");
        var editor = await app.CreateUserAsync($"editor-{Guid.NewGuid():N}@example.com");
        var stranger = await app.CreateUserAsync($"stranger-{Guid.NewGuid():N}@example.com");
        var admin = await app.CreateUserAsync($"admin-{Guid.NewGuid():N}@example.com", siteAdmin: true);
        await using (var db = app.Db())
        {
            db.PageMembers.Add(new PageMember { PageId = page.Id, UserId = editor.Id, Role = PageRole.Editor });
            await db.SaveChangesAsync();
        }

        Assert.Equal(PageAccessLevel.Owner, await Access.GetAccessAsync(owner.Id, page.Id));
        Assert.Equal(PageAccessLevel.Editor, await Access.GetAccessAsync(editor.Id, page.Id));
        Assert.Equal(PageAccessLevel.None, await Access.GetAccessAsync(stranger.Id, page.Id));
        Assert.Equal(PageAccessLevel.Owner, await Access.GetAccessAsync(admin.Id, page.Id));

        // The last owner cannot be demoted or removed.
        await Assert.ThrowsAsync<PageValidationException>(() => Pages.SetMemberRoleAsync(page.Id, owner.Id, PageRole.Editor));
        await Assert.ThrowsAsync<PageValidationException>(() => Pages.RemoveMemberAsync(page.Id, owner.Id));
    }

    [Fact]
    public async Task Invite_acceptance_grants_membership()
    {
        var (page, _, owner) = await CreatePageAsync("invite");
        var invites = app.Services.GetRequiredService<InviteService>();
        var result = await invites.CreateAsync("new@example.com", page.Id, PageRole.Editor, owner.Id, "http://localhost/");
        Assert.StartsWith("http://localhost/account/invite/", result.Link);

        var newcomer = await app.CreateUserAsync($"newcomer-{Guid.NewGuid():N}@example.com");
        Assert.Equal(page.Id, await invites.AcceptAsync(result.Invite.Token, newcomer));
        Assert.Equal(PageAccessLevel.Editor, await Access.GetAccessAsync(newcomer.Id, page.Id));
        Assert.Null(await invites.GetValidAsync(result.Invite.Token)); // single use
    }

    [Fact]
    public async Task Save_syncs_collections_links_and_order()
    {
        var (page, link, _) = await CreatePageAsync("sync");
        var second = new LinkCollection { Title = "Second", PageId = page.Id };
        page.Collections.Add(second);
        // Move the existing link into the new collection, add another, then reorder collections.
        var moved = page.Collections[0].Links.Single();
        page.Collections[0].Links.Clear();
        second.Links.Add(moved);
        second.Links.Add(new Link { Title = "Added", Url = "example.org" });
        page.Collections.Reverse();
        await Pages.SaveContentAsync(page, false);

        var reloaded = (await Pages.LoadAsync(page.Id))!;
        Assert.Equal(["Second", "Links"], reloaded.Collections.Select(c => c.Title));
        Assert.Equal([link.Id, second.Links[1].Id], reloaded.Collections[0].Links.Select(l => l.Id));
        Assert.Equal("https://example.org", reloaded.Collections[0].Links[1].Url);

        // Deleting a collection deletes its links.
        reloaded.Collections.RemoveAt(0);
        await Pages.SaveContentAsync(reloaded, false);
        await using var db = app.Db();
        Assert.False(await db.Links.AnyAsync(l => l.Id == link.Id));
    }

    [Fact]
    public async Task Concurrent_edits_are_detected()
    {
        var (page, _, _) = await CreatePageAsync("conflict");
        var copyA = (await Pages.LoadAsync(page.Id))!;
        var copyB = (await Pages.LoadAsync(page.Id))!;
        copyA.Title = "A";
        await Pages.SaveContentAsync(copyA, false);
        copyB.Title = "B";
        await Assert.ThrowsAsync<PageConflictException>(() => Pages.SaveContentAsync(copyB, false));
    }

    [Fact]
    public async Task Custom_css_is_kept_for_non_admins()
    {
        var (page, _, _) = await CreatePageAsync("custom-css");
        page.Theme.CustomCss = ".x{}";
        await Pages.SaveContentAsync(page, allowCustomCss: true);
        var edited = (await Pages.LoadAsync(page.Id))!;
        edited.Theme.CustomCss = "body{display:none}";
        await Pages.SaveContentAsync(edited, allowCustomCss: false);
        Assert.Equal(".x{}", (await Pages.LoadAsync(page.Id))!.Theme.CustomCss);
    }

    [Fact]
    public async Task Views_and_clicks_are_recorded_and_rolled_up_but_bots_are_ignored()
    {
        var (page, link, _) = await CreatePageAsync("metrics");
        var client = app.Client();

        async Task Get(string path, string ua, string? referer = null)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, path);
            req.Headers.TryAddWithoutValidation("User-Agent", ua);
            if (referer is not null) req.Headers.Referrer = new Uri(referer);
            (await client.SendAsync(req)).Dispose();
        }

        await Get("/metrics", BrowserUa, "https://www.instagram.com/someone");
        await Get("/metrics", BrowserUa);
        await Get("/metrics", "Mozilla/5.0 (compatible; Googlebot/2.1)");
        await Get($"/go/{link.Id:N}", BrowserUa);

        // The writer flushes asynchronously; wait for it.
        await using var db = app.Db();
        for (var i = 0; i < 50 && (await db.PageViews.CountAsync(v => v.PageId == page.Id) < 2 || !await db.LinkClicks.AnyAsync(c => c.PageId == page.Id)); i++)
            await Task.Delay(200);

        Assert.Equal(2, await db.PageViews.CountAsync(v => v.PageId == page.Id));
        Assert.Equal(1, await db.LinkClicks.CountAsync(c => c.PageId == page.Id && c.LinkId == link.Id));

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await app.Services.GetRequiredService<MetricsRollupService>().RollupAsync(today.AddDays(-1), today, CancellationToken.None);

        var m = await app.Services.GetRequiredService<MetricsQueryService>().GetAsync(page.Id, today.AddDays(-6), today);
        Assert.Equal(2, m.Views);
        Assert.Equal(1, m.Uniques); // same IP + UA on the same day
        Assert.Equal(1, m.Clicks);
        Assert.Equal("Target", Assert.Single(m.Links).Label);
        Assert.Contains(m.Referrers, r => r.Label == "instagram.com");
    }
}
