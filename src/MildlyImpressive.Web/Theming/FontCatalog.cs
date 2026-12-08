namespace MildlyImpressive.Web.Theming;

/// <summary>Curated list of fonts offered in the theme editor. Only these names are ever written into CSS.</summary>
public static class FontCatalog
{
    public sealed record FontInfo(string Name, string Category, bool IsGoogleFont = true);

    public static readonly IReadOnlyList<FontInfo> All =
    [
        new("System", "sans-serif", IsGoogleFont: false),
        new("Inter", "sans-serif"),
        new("Roboto", "sans-serif"),
        new("Open Sans", "sans-serif"),
        new("Lato", "sans-serif"),
        new("Montserrat", "sans-serif"),
        new("Poppins", "sans-serif"),
        new("Nunito", "sans-serif"),
        new("Raleway", "sans-serif"),
        new("Work Sans", "sans-serif"),
        new("DM Sans", "sans-serif"),
        new("Outfit", "sans-serif"),
        new("Space Grotesk", "sans-serif"),
        new("Rubik", "sans-serif"),
        new("Merriweather", "serif"),
        new("Playfair Display", "serif"),
        new("Lora", "serif"),
        new("EB Garamond", "serif"),
        new("Libre Baskerville", "serif"),
        new("Bitter", "serif"),
        new("Fira Code", "monospace"),
        new("JetBrains Mono", "monospace"),
        new("Space Mono", "monospace"),
        new("Pacifico", "cursive"),
        new("Caveat", "cursive"),
        new("Bebas Neue", "sans-serif"),
        new("Oswald", "sans-serif"),
    ];

    private static readonly Dictionary<string, FontInfo> ByName =
        All.ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

    public static FontInfo Resolve(string? name) =>
        name is not null && ByName.TryGetValue(name, out var f) ? f : ByName["Inter"];

    public static string CssStack(string? name)
    {
        var f = Resolve(name);
        const string system = "system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif";
        return f.IsGoogleFont ? $"'{f.Name}', {f.Category}" : system;
    }

    /// <summary>Google Fonts stylesheet URL for the fonts a theme uses, or null when none are needed.</summary>
    public static string? GoogleFontsUrl(params string?[] names)
    {
        var families = names
            .Select(Resolve)
            .Where(f => f.IsGoogleFont)
            .Select(f => f.Name)
            .Distinct()
            .Select(n => "family=" + n.Replace(' ', '+') + ":wght@400;600;700")
            .ToList();
        return families.Count == 0
            ? null
            : "https://fonts.googleapis.com/css2?" + string.Join('&', families) + "&display=swap";
    }
}
