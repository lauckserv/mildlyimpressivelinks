using MildlyImpressive.Web.Data;
using MildlyImpressive.Web.Routing;
using MailKit.Security;
using MildlyImpressive.Web.Metrics;
using MildlyImpressive.Web.Options;
using MildlyImpressive.Web.Services;
using MildlyImpressive.Web.Social;
using MildlyImpressive.Web.Theming;

namespace MildlyImpressive.Tests;

public class SlugTests
{
    [Theory]
    [InlineData("Justin", "justin")]
    [InlineData("  riverside-choir ", "riverside-choir")]
    [InlineData("/me/", "me")]
    [InlineData("a1", "a1")]
    public void Normalize_produces_canonical_slug(string input, string expected) =>
        Assert.Equal(expected, Slugs.Normalize(input));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData("-leading")]
    [InlineData("trailing-")]
    [InlineData("has space")]
    [InlineData("under_score")]
    [InlineData("dot.ted")]
    [InlineData("favicon.ico")]
    [InlineData("bücher")]
    [InlineData("a-very-long-slug-that-goes-past-the-forty-char-limit")]
    public void Normalize_rejects_invalid(string input) =>
        Assert.Null(Slugs.Normalize(input));

    [Theory]
    [InlineData("admin")]
    [InlineData("account")]
    [InlineData("go")]
    [InlineData("media")]
    [InlineData("css")]
    [InlineData("healthz")]
    [InlineData("not-found")]
    [InlineData("signin-google")]
    [InlineData("signin-oidc-signout")]
    [InlineData("Admin")]
    public void App_routes_are_reserved(string input)
    {
        var (slug, error) = Slugs.Validate(input);
        Assert.Null(slug);
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("Riverside Choir!", "riverside-choir")]
    [InlineData("  Café   Olé ", "cafe-ole")]
    [InlineData("Justin's Links", "justins-links")]
    [InlineData("!!!", "")]
    public void Suggest_slugifies_names(string name, string expected) =>
        Assert.Equal(expected, Slugs.Suggest(name));
}

public class UrlRuleTests
{
    [Theory]
    [InlineData("example.com", "https://example.com")]
    [InlineData("https://example.com/x?y=1", "https://example.com/x?y=1")]
    [InlineData("mailto:me@example.com", "mailto:me@example.com")]
    [InlineData("tel:+15551234567", "tel:+15551234567")]
    [InlineData("example.com:8080/path", "https://example.com:8080/path")]
    public void Accepts_and_normalizes(string input, string expected) =>
        Assert.Equal(expected, UrlRules.NormalizeLinkUrl(input));

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hi")]
    [InlineData("file:///etc/passwd")]
    [InlineData("")]
    public void Rejects_dangerous_or_empty(string input) =>
        Assert.Null(UrlRules.NormalizeLinkUrl(input));

    [Fact]
    public void Social_email_gets_mailto() =>
        Assert.Equal("mailto:me@example.com", SocialPlatforms.NormalizeUrl(SocialPlatform.Email, "me@example.com"));
}

public class ThemeCssTests
{
    [Fact]
    public void Invalid_colors_fall_back_to_defaults()
    {
        var t = new PageTheme { TitleColor = "red; } body { display:none", BackgroundType = BackgroundType.Solid, BackgroundColor = "#123" };
        var css = ThemeCss.RootDeclarations(t, null);
        Assert.DoesNotContain("display:none", css);
        Assert.Contains("--lp-title-color:#ffffff;", css);
        Assert.Contains("--lp-background:#123;", css);
    }

    [Fact]
    public void Numbers_are_clamped_and_fonts_come_from_catalog()
    {
        var t = new PageTheme { ButtonRadius = 5000, HeadingFont = "Comic'; } x {", ContentWidth = -5 };
        var css = ThemeCss.RootDeclarations(t, null);
        Assert.Contains("--lp-btn-radius:40px;", css);
        Assert.Contains("--lp-width:360px;", css);
        Assert.Contains("--lp-heading-font:'Inter', sans-serif;", css);
    }

    [Fact]
    public void Custom_css_cannot_close_style_tag()
    {
        var css = ThemeCss.SanitizeCustomCss("a{color:red}</style><script>alert(1)</script>");
        Assert.DoesNotContain("</style", css, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script", css, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Google_fonts_url_skips_system_font()
    {
        Assert.Null(FontCatalog.GoogleFontsUrl("System", "System"));
        Assert.Equal("https://fonts.googleapis.com/css2?family=Playfair+Display:wght@400;600;700&family=Inter:wght@400;600;700&display=swap",
            FontCatalog.GoogleFontsUrl("Playfair Display", "Inter"));
    }

    [Fact]
    public void Every_preset_produces_valid_colors()
    {
        foreach (var p in ThemePresets.All)
        {
            var t = new PageTheme();
            p.Apply(t);
            foreach (var c in new[] { t.TitleColor, t.BioColor, t.ButtonColor, t.ButtonTextColor, t.SocialColor, t.BackgroundColor })
                Assert.Equal(c, ThemeCss.Color(c, "INVALID"));
        }
    }
}

public class MetricsUnitTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)", true)]
    [InlineData("facebookexternalhit/1.1", true)]
    [InlineData("curl/8.4.0", true)]
    [InlineData("", true)]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36", false)]
    public void Detects_bots(string ua, bool isBot) => Assert.Equal(isBot, UserAgentInfo.Parse(ua).IsBot);

    [Fact]
    public void Classifies_devices_and_browsers()
    {
        var iphone = UserAgentInfo.Parse("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1");
        Assert.Equal(("mobile", "Safari"), (iphone.DeviceType, iphone.Browser));
        var edge = UserAgentInfo.Parse("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36 Edg/130.0");
        Assert.Equal(("desktop", "Edge"), (edge.DeviceType, edge.Browser));
    }

    [Fact]
    public void Visitor_hash_depends_on_salt()
    {
        byte[] a = [1, 2, 3], b = [4, 5, 6];
        Assert.Equal(VisitorHasher.Compute(a, "1.2.3.4", "ua"), VisitorHasher.Compute(a, "1.2.3.4", "ua"));
        Assert.NotEqual(VisitorHasher.Compute(a, "1.2.3.4", "ua"), VisitorHasher.Compute(b, "1.2.3.4", "ua"));
        Assert.Equal(32, VisitorHasher.Compute(a, "1.2.3.4", "ua").Length);
    }

    [Fact]
    public void Old_salts_expire_after_two_days()
    {
        var today = new DateOnly(2026, 11, 23);
        Assert.False(VisitorHasher.IsExpiredSaltKey("metrics.salt.2026-11-23", today));
        Assert.False(VisitorHasher.IsExpiredSaltKey("metrics.salt.2026-11-22", today));
        Assert.True(VisitorHasher.IsExpiredSaltKey("metrics.salt.2026-11-21", today));
        Assert.False(VisitorHasher.IsExpiredSaltKey("something.else", today));
    }
}

public class MediaAndValidationTests
{
    [Fact]
    public void Sniffs_real_image_types_only()
    {
        Assert.Equal("image/png", MediaStore.SniffImageType([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0])?.ContentType);
        Assert.Equal("image/jpeg", MediaStore.SniffImageType([0xFF, 0xD8, 0xFF, 0xE0])?.ContentType);
        Assert.Null(MediaStore.SniffImageType("<svg onload=alert(1)>"u8));
        Assert.Null(MediaStore.SniffImageType("<html>"u8));
    }

    [Fact]
    public void Validation_reports_bad_links_and_foreign_media()
    {
        var page = new Page { Name = "P", Title = "T", AvatarMediaId = Guid.NewGuid() };
        page.Collections.Add(new LinkCollection { Title = "C", Links = [new Link { Title = "", Url = "javascript:alert(1)" }] });
        var ex = Assert.Throws<PageValidationException>(() => PageService.Validate(page, new HashSet<Guid>()));
        Assert.Contains(ex.Errors, e => e.Contains("needs a title"));
        Assert.Contains(ex.Errors, e => e.Contains("invalid URL"));
        Assert.Contains(ex.Errors, e => e.Contains("Avatar"));
    }

    [Fact]
    public void Link_schedule_controls_visibility()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.True(new Link { IsEnabled = true }.IsLive(now));
        Assert.False(new Link { IsEnabled = false }.IsLive(now));
        Assert.False(new Link { IsEnabled = true, StartsAt = now.AddHours(1) }.IsLive(now));
        Assert.False(new Link { IsEnabled = true, EndsAt = now.AddHours(-1) }.IsLive(now));
    }
}

public class SmtpSecurityTests
{
    [Theory]
    [InlineData(587, true, SecureSocketOptions.StartTls)]
    [InlineData(25, true, SecureSocketOptions.StartTls)]
    [InlineData(465, true, SecureSocketOptions.SslOnConnect)]
    [InlineData(25, false, SecureSocketOptions.Auto)]
    public void Encryption_is_required_unless_turned_off(int port, bool useStartTls, SecureSocketOptions expected) =>
        Assert.Equal(expected, SmtpEmailSender.Security(new SmtpOptions { Host = "smtp.example.com", Port = port, UseStartTls = useStartTls }));
}
