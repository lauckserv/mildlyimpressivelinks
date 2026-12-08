namespace MildlyImpressive.Web.Theming;

/// <summary>Starting points in the theme editor. Applying one keeps images, layout and custom CSS.</summary>
public static class ThemePresets
{
    public sealed record Preset(string Name, string Swatch, Action<PageTheme> Apply);

    public static readonly IReadOnlyList<Preset> All =
    [
        new("Harbor", "linear-gradient(160deg,#1e3a5f,#3d7ea6)", t =>
        {
            Gradient(t, "#1e3a5f", "#3d7ea6", 160);
            Text(t, "#ffffff", "#e6eef5", "#ffffff", "#c9d8e6");
            Buttons(t, ButtonStyle.Fill, "#ffffff", "#1e3a5f", "#e8f1f8", "#ffffff", 14);
            Fonts(t, "Inter", "Inter");
            t.SocialColor = "#ffffff";
        }),
        new("Paper", "#f4f1ea", t =>
        {
            Solid(t, "#f4f1ea");
            Text(t, "#1f2328", "#4a4f57", "#1f2328", "#6b7078");
            Buttons(t, ButtonStyle.HardShadow, "#ffffff", "#1f2328", "#fff8e6", "#1f2328", 8);
            t.ButtonShadowColor = "#1f2328";
            Fonts(t, "Space Grotesk", "Inter");
            t.SocialColor = "#1f2328";
        }),
        new("Midnight", "#0f1115", t =>
        {
            Solid(t, "#0f1115");
            Text(t, "#f5f5f7", "#a1a1aa", "#e4e4e7", "#71717a");
            Buttons(t, ButtonStyle.Outline, "#0f1115", "#f5f5f7", "#1c1f26", "#3f3f46", 999);
            Fonts(t, "DM Sans", "DM Sans");
            t.SocialColor = "#f5f5f7";
        }),
        new("Sunset", "linear-gradient(140deg,#ff7e5f,#feb47b)", t =>
        {
            Gradient(t, "#ff7e5f", "#feb47b", 140);
            Text(t, "#ffffff", "#fff4ec", "#ffffff", "#fff0e6");
            Buttons(t, ButtonStyle.SoftShadow, "#ffffff", "#c2410c", "#fff7ed", "#ffffff", 20);
            t.ButtonShadowColor = "#9a3412";
            Fonts(t, "Poppins", "Poppins");
            t.SocialColor = "#ffffff";
        }),
        new("Forest", "linear-gradient(180deg,#1b4332,#2d6a4f)", t =>
        {
            Gradient(t, "#1b4332", "#2d6a4f", 180);
            Text(t, "#f1faee", "#d8f3dc", "#b7e4c7", "#95d5b2");
            Buttons(t, ButtonStyle.Fill, "#d8f3dc", "#1b4332", "#b7e4c7", "#d8f3dc", 6);
            Fonts(t, "Lora", "Work Sans");
            t.SocialColor = "#d8f3dc";
        }),
        new("Lavender", "#ede9fe", t =>
        {
            Solid(t, "#ede9fe");
            Text(t, "#3b0764", "#5b21b6", "#4c1d95", "#6d28d9");
            Buttons(t, ButtonStyle.Fill, "#7c3aed", "#ffffff", "#6d28d9", "#7c3aed", 16);
            Fonts(t, "Nunito", "Nunito");
            t.SocialColor = "#5b21b6";
        }),
    ];

    private static void Solid(PageTheme t, string color)
    {
        t.BackgroundType = BackgroundType.Solid;
        t.BackgroundColor = color;
    }

    private static void Gradient(PageTheme t, string from, string to, int angle)
    {
        t.BackgroundType = BackgroundType.Gradient;
        t.GradientFrom = from;
        t.GradientTo = to;
        t.GradientAngle = angle;
        t.BackgroundColor = from;
    }

    private static void Text(PageTheme t, string title, string bio, string collection, string footer)
    {
        t.TitleColor = title;
        t.BioColor = bio;
        t.CollectionTitleColor = collection;
        t.FooterColor = footer;
        t.AvatarBorderColor = title;
    }

    private static void Buttons(PageTheme t, ButtonStyle style, string bg, string text, string hover, string border, int radius)
    {
        t.ButtonStyle = style;
        t.ButtonColor = bg;
        t.ButtonTextColor = text;
        t.ButtonHoverColor = hover;
        t.ButtonBorderColor = border;
        t.ButtonRadius = Math.Min(radius, 40);
    }

    private static void Fonts(PageTheme t, string heading, string body)
    {
        t.HeadingFont = heading;
        t.BodyFont = body;
    }
}
