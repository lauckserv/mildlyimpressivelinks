using System.Text.RegularExpressions;

namespace MildlyImpressive.Web.Metrics;

public sealed record UserAgentInfo(bool IsBot, string DeviceType, string Browser)
{
    private static readonly Regex BotPattern = new(
        @"bot|crawl|spider|slurp|archiver|facebookexternalhit|embedly|quora link preview|outbrain|pinterest\/|" +
        @"vkshare|w3c_validator|whatsapp|telegrambot|discordbot|slackbot|skypeuripreview|redditbot|applebot|" +
        @"bingpreview|headless|phantomjs|lighthouse|pagespeed|curl\/|wget\/|python-requests|python-urllib|go-http-client|" +
        @"java\/|okhttp|axios\/|node-fetch|httpclient|libwww|scrapy|uptime|monitor|pingdom|statuscake|preview",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static UserAgentInfo Parse(string? ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return new(true, "unknown", "Unknown");
        if (BotPattern.IsMatch(ua)) return new(true, "bot", "Bot");

        var device =
            Regex.IsMatch(ua, @"iPad|Tablet|PlayBook|Silk|(Android(?!.*Mobile))", RegexOptions.IgnoreCase) ? "tablet" :
            Regex.IsMatch(ua, @"Mobi|iPhone|iPod|Android|Windows Phone|BlackBerry|Opera Mini", RegexOptions.IgnoreCase) ? "mobile" :
            "desktop";

        var browser =
            ua.Contains("Edg/", StringComparison.Ordinal) || ua.Contains("EdgA/", StringComparison.Ordinal) || ua.Contains("EdgiOS/", StringComparison.Ordinal) ? "Edge" :
            ua.Contains("OPR/", StringComparison.Ordinal) || ua.Contains("Opera", StringComparison.Ordinal) ? "Opera" :
            ua.Contains("SamsungBrowser", StringComparison.Ordinal) ? "Samsung Internet" :
            ua.Contains("Firefox/", StringComparison.Ordinal) || ua.Contains("FxiOS/", StringComparison.Ordinal) ? "Firefox" :
            ua.Contains("Chrome/", StringComparison.Ordinal) || ua.Contains("CriOS/", StringComparison.Ordinal) ? "Chrome" :
            ua.Contains("Safari/", StringComparison.Ordinal) ? "Safari" :
            "Other";

        return new(false, device, browser);
    }
}
