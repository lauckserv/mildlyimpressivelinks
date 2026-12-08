using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MildlyImpressive.Web.Theming;

/// <summary>
/// Turns a <see cref="PageTheme"/> into CSS custom properties. Every value is validated
/// (colors by pattern, numbers clamped, fonts from the catalog) so user input can never
/// break out of the generated style block.
/// </summary>
public static partial class ThemeCss
{
    [GeneratedRegex(@"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexColor();

    public static string Color(string? value, string fallback) =>
        value is not null && HexColor().IsMatch(value.Trim()) ? value.Trim() : fallback;

    public static int Clamp(int value, int min, int max) => Math.Min(max, Math.Max(min, value));

    /// <summary>Produces the declarations for the page root element (custom properties + background).</summary>
    public static string RootDeclarations(PageTheme t, string? backgroundImageUrl)
    {
        var d = new PageTheme();
        var sb = new StringBuilder();
        void Var(string name, string value) => sb.Append("--").Append(name).Append(':').Append(value).Append(';');

        Var("lp-bg-color", Color(t.BackgroundColor, d.BackgroundColor));
        Var("lp-heading-font", FontCatalog.CssStack(t.HeadingFont));
        Var("lp-body-font", FontCatalog.CssStack(t.BodyFont));
        Var("lp-font-size", Px(Clamp(t.BaseFontSize, 12, 22)));
        Var("lp-align", t.TextAlign == TextAlignment.Left ? "left" : "center");
        Var("lp-title-color", Color(t.TitleColor, d.TitleColor));
        Var("lp-bio-color", Color(t.BioColor, d.BioColor));
        Var("lp-collection-color", Color(t.CollectionTitleColor, d.CollectionTitleColor));
        Var("lp-footer-color", Color(t.FooterColor, d.FooterColor));
        Var("lp-btn-radius", Px(Clamp(t.ButtonRadius, 0, 40)));
        Var("lp-btn-color", Color(t.ButtonColor, d.ButtonColor));
        Var("lp-btn-text", Color(t.ButtonTextColor, d.ButtonTextColor));
        Var("lp-btn-hover", Color(t.ButtonHoverColor, d.ButtonHoverColor));
        Var("lp-btn-border", Color(t.ButtonBorderColor, d.ButtonBorderColor));
        Var("lp-btn-shadow", Color(t.ButtonShadowColor, d.ButtonShadowColor));
        Var("lp-social-color", Color(t.SocialColor, d.SocialColor));
        Var("lp-social-size", Px(Clamp(t.SocialSize, 16, 48)));
        Var("lp-header-height", Px(Clamp(t.HeaderHeight, 60, 400)));
        Var("lp-avatar-size", Px(Clamp(t.AvatarSize, 48, 200)));
        Var("lp-avatar-border", Color(t.AvatarBorderColor, d.AvatarBorderColor));
        Var("lp-avatar-radius", t.AvatarShape switch
        {
            AvatarShape.Circle => "50%",
            AvatarShape.Rounded => "22%",
            _ => "4px",
        });
        Var("lp-width", Px(Clamp(t.ContentWidth, 360, 960)));
        Var("lp-overlay-color", Color(t.BackgroundOverlayColor, d.BackgroundOverlayColor));
        Var("lp-overlay-opacity", (Clamp(t.BackgroundOverlayOpacity, 0, 100) / 100.0).ToString("0.##", CultureInfo.InvariantCulture));
        Var("lp-bg-blur", Px(Clamp(t.BackgroundBlur, 0, 30)));

        var background = t.BackgroundType switch
        {
            BackgroundType.Gradient =>
                $"linear-gradient({Clamp(t.GradientAngle, 0, 360)}deg, {Color(t.GradientFrom, d.GradientFrom)}, {Color(t.GradientTo, d.GradientTo)})",
            BackgroundType.Image when backgroundImageUrl is not null =>
                $"url(\"{CssUrl(backgroundImageUrl)}\") center / cover no-repeat",
            _ => Color(t.BackgroundColor, d.BackgroundColor),
        };
        Var("lp-background", background);
        return sb.ToString();
    }

    public static string ButtonClass(PageTheme t) => t.ButtonStyle switch
    {
        ButtonStyle.Outline => "lp-btn-outline",
        ButtonStyle.SoftShadow => "lp-btn-soft",
        ButtonStyle.HardShadow => "lp-btn-hard",
        _ => "lp-btn-fill",
    };

    /// <summary>Custom CSS is admin-only, but still stop it from closing the style element.</summary>
    public static string SanitizeCustomCss(string? css) =>
        string.IsNullOrWhiteSpace(css)
            ? ""
            : Regex.Replace(css, @"<\s*/?\s*style", "", RegexOptions.IgnoreCase).Replace("<", "\\3C ");

    private static string Px(int v) => v.ToString(CultureInfo.InvariantCulture) + "px";

    // Our own media URLs only contain [a-z0-9/-], but be defensive.
    private static string CssUrl(string url) => Regex.Replace(url, @"[^A-Za-z0-9/_\-.:?=&]", "");
}
