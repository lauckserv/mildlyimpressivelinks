namespace MildlyImpressive.Web.Social;

public enum SocialPlatform
{
    Website, Email, Instagram, X, Bluesky, Mastodon, Threads, Facebook, LinkedIn, GitHub, GitLab,
    YouTube, TikTok, Twitch, Discord, Reddit, Pinterest, Snapchat, Telegram, WhatsApp, Signal,
    Spotify, SoundCloud, Bandcamp, AppleMusic, Patreon, KoFi, BuyMeACoffee, Substack, Medium, Steam, Etsy, Rss,
}

/// <param name="IconSlug">File name (without .svg) under wwwroot/icons/social.</param>
/// <param name="BrandColor">Brand color used when the theme's social color mode is "Brand".</param>
public sealed record SocialPlatformInfo(SocialPlatform Platform, string DisplayName, string IconSlug, string BrandColor, string Placeholder);

public static class SocialPlatforms
{
    public static readonly IReadOnlyList<SocialPlatformInfo> All =
    [
        new(SocialPlatform.Website, "Website", "website", "#4b5563", "https://example.com"),
        new(SocialPlatform.Email, "Email", "email", "#4b5563", "you@example.com"),
        new(SocialPlatform.Instagram, "Instagram", "instagram", "#E4405F", "https://instagram.com/username"),
        new(SocialPlatform.X, "X", "x", "#000000", "https://x.com/username"),
        new(SocialPlatform.Bluesky, "Bluesky", "bluesky", "#1185FE", "https://bsky.app/profile/handle"),
        new(SocialPlatform.Mastodon, "Mastodon", "mastodon", "#6364FF", "https://mastodon.social/@username"),
        new(SocialPlatform.Threads, "Threads", "threads", "#000000", "https://threads.net/@username"),
        new(SocialPlatform.Facebook, "Facebook", "facebook", "#0866FF", "https://facebook.com/username"),
        new(SocialPlatform.LinkedIn, "LinkedIn", "linkedin", "#0A66C2", "https://linkedin.com/in/username"),
        new(SocialPlatform.GitHub, "GitHub", "github", "#181717", "https://github.com/username"),
        new(SocialPlatform.GitLab, "GitLab", "gitlab", "#FC6D26", "https://gitlab.com/username"),
        new(SocialPlatform.YouTube, "YouTube", "youtube", "#FF0000", "https://youtube.com/@channel"),
        new(SocialPlatform.TikTok, "TikTok", "tiktok", "#000000", "https://tiktok.com/@username"),
        new(SocialPlatform.Twitch, "Twitch", "twitch", "#9146FF", "https://twitch.tv/username"),
        new(SocialPlatform.Discord, "Discord", "discord", "#5865F2", "https://discord.gg/invite"),
        new(SocialPlatform.Reddit, "Reddit", "reddit", "#FF4500", "https://reddit.com/u/username"),
        new(SocialPlatform.Pinterest, "Pinterest", "pinterest", "#BD081C", "https://pinterest.com/username"),
        new(SocialPlatform.Snapchat, "Snapchat", "snapchat", "#FFFC00", "https://snapchat.com/add/username"),
        new(SocialPlatform.Telegram, "Telegram", "telegram", "#26A5E4", "https://t.me/username"),
        new(SocialPlatform.WhatsApp, "WhatsApp", "whatsapp", "#25D366", "https://wa.me/15551234567"),
        new(SocialPlatform.Signal, "Signal", "signal", "#3B45FD", "https://signal.me/#p/+15551234567"),
        new(SocialPlatform.Spotify, "Spotify", "spotify", "#1ED760", "https://open.spotify.com/artist/..."),
        new(SocialPlatform.SoundCloud, "SoundCloud", "soundcloud", "#FF5500", "https://soundcloud.com/username"),
        new(SocialPlatform.Bandcamp, "Bandcamp", "bandcamp", "#408294", "https://username.bandcamp.com"),
        new(SocialPlatform.AppleMusic, "Apple Music", "applemusic", "#FA243C", "https://music.apple.com/..."),
        new(SocialPlatform.Patreon, "Patreon", "patreon", "#000000", "https://patreon.com/username"),
        new(SocialPlatform.KoFi, "Ko-fi", "kofi", "#FF6433", "https://ko-fi.com/username"),
        new(SocialPlatform.BuyMeACoffee, "Buy Me a Coffee", "buymeacoffee", "#FFDD00", "https://buymeacoffee.com/username"),
        new(SocialPlatform.Substack, "Substack", "substack", "#FF6719", "https://username.substack.com"),
        new(SocialPlatform.Medium, "Medium", "medium", "#000000", "https://medium.com/@username"),
        new(SocialPlatform.Steam, "Steam", "steam", "#000000", "https://steamcommunity.com/id/username"),
        new(SocialPlatform.Etsy, "Etsy", "etsy", "#F16521", "https://etsy.com/shop/name"),
        new(SocialPlatform.Rss, "RSS", "rss", "#FFA500", "https://example.com/feed.xml"),
    ];

    private static readonly Dictionary<SocialPlatform, SocialPlatformInfo> ByPlatform = All.ToDictionary(p => p.Platform);

    public static SocialPlatformInfo Get(SocialPlatform p) => ByPlatform[p];

    /// <summary>Turns what the user typed into a navigable URL (e.g. adds mailto: for email).</summary>
    public static string NormalizeUrl(SocialPlatform platform, string input)
    {
        var v = input.Trim();
        if (platform == SocialPlatform.Email && !v.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            return "mailto:" + v;
        if (!v.Contains("://") && !v.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
            return "https://" + v;
        return v;
    }
}
