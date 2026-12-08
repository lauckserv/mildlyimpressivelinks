using System.Collections.Concurrent;

namespace MildlyImpressive.Web.Social;

/// <summary>Maps a platform to an icon URL, falling back to a generic link icon when the SVG is missing.</summary>
public sealed class SocialIcons(IWebHostEnvironment env)
{
    private readonly ConcurrentDictionary<SocialPlatform, string> _cache = new();

    public string Url(SocialPlatform platform) => _cache.GetOrAdd(platform, p =>
    {
        var slug = SocialPlatforms.Get(p).IconSlug;
        var path = $"icons/social/{slug}.svg";
        return env.WebRootFileProvider.GetFileInfo(path).Exists ? "/" + path : "/icons/social/link.svg";
    });
}
