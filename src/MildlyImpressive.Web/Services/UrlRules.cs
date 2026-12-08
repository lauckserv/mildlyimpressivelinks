namespace MildlyImpressive.Web.Services;

public static class UrlRules
{
    private static readonly string[] AllowedSchemes = ["http", "https", "mailto", "tel", "sms"];

    /// <summary>Adds https:// when the user omits a scheme; returns null if the result is not an allowed absolute URL.</summary>
    public static string? NormalizeLinkUrl(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var v = input.Trim();
        var hasScheme = v.Contains("://") ||
            AllowedSchemes.Any(s => v.StartsWith(s + ":", StringComparison.OrdinalIgnoreCase));
        if (!hasScheme) v = "https://" + v;
        return IsAllowed(v) ? v : null;
    }

    public static bool IsAllowed(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        AllowedSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase) &&
        (uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.Host));
}
