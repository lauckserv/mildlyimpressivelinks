using System.Text;

namespace MildlyImpressive.Web.Routing;

/// <summary>
/// Rules for page addresses (<c>/{slug}</c>). Slugs share the root path with the app itself,
/// so anything the app routes, or may route later, is reserved.
/// </summary>
public static class Slugs
{
    public const int MinLength = 2;
    public const int MaxLength = 40;

    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        // Routed by the app today
        "admin", "account", "go", "media", "css", "js", "icons", "healthz", "error", "not-found",
        // Kept free for later, or too easily mistaken for the site itself
        "about", "accounts", "api", "app", "assets", "auth", "blog", "contact", "dashboard", "docs",
        "edit", "help", "home", "images", "img", "index", "legal", "link", "links", "login", "logout",
        "new", "pages", "privacy", "register", "security", "settings", "signin", "signout", "signup",
        "static", "status", "support", "terms", "user", "users", "www",
    };

    /// <summary>Lowercases and trims; returns null unless the result is a well-formed slug (reserved or not).</summary>
    public static string? Normalize(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug)) return null;
        var s = slug.Trim().Trim('/').ToLowerInvariant();
        if (s.Length is < MinLength or > MaxLength) return null;
        if (s[0] == '-' || s[^1] == '-') return null;
        foreach (var c in s)
        {
            if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')) return null;
        }
        return s;
    }

    /// <summary>Reserved words, plus every SSO callback path (/signin-google, /signin-oidc-signout, …).</summary>
    public static bool IsReserved(string normalizedSlug) =>
        Reserved.Contains(normalizedSlug) ||
        normalizedSlug.StartsWith("signin-", StringComparison.Ordinal) ||
        normalizedSlug.StartsWith("signout-", StringComparison.Ordinal);

    /// <summary>Returns the normalized slug, or the reason it can't be used.</summary>
    public static (string? Slug, string? Error) Validate(string? input)
    {
        var s = Normalize(input);
        if (s is null)
            return (null, $"The address must be {MinLength}–{MaxLength} characters: lowercase letters, digits and dashes, not starting or ending with a dash.");
        if (IsReserved(s))
            return (null, $"\"{s}\" is reserved. Please pick another address.");
        return (s, null);
    }

    /// <summary>Best-effort slug from a page name ("Riverside Choir!" → "riverside-choir"). May still be reserved or taken.</summary>
    public static string Suggest(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var sb = new StringBuilder();
        foreach (var c in name.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c)) sb.Append(c);
            else if (c is '\'' or '’' || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
            if (sb.Length >= MaxLength) break;
        }
        return sb.ToString().Trim('-');
    }
}

/// <summary>
/// Marks a visitor-facing page: rendered without Blazor's script or the admin stylesheet.
/// Read from endpoint metadata in App.razor.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class PublicPageAttribute : Attribute;
