namespace MildlyImpressive.Web.Theming;

public enum BackgroundType { Solid, Gradient, Image }
public enum AvatarShape { Circle, Rounded, Square }
public enum ButtonStyle { Fill, Outline, SoftShadow, HardShadow }
public enum SocialPlacement { Top, Bottom }
public enum SocialColorMode { Custom, Brand }
public enum TextAlignment { Center, Left }

/// <summary>
/// All customizable visual attributes of a page. Stored as a single jsonb column,
/// so adding properties here does not require a migration (new fields get their defaults).
/// </summary>
public sealed class PageTheme
{
    // Background
    public BackgroundType BackgroundType { get; set; } = BackgroundType.Gradient;
    public string BackgroundColor { get; set; } = "#f4f1ea";
    public string GradientFrom { get; set; } = "#1e3a5f";
    public string GradientTo { get; set; } = "#3d7ea6";
    public int GradientAngle { get; set; } = 160;
    public Guid? BackgroundImageMediaId { get; set; }
    public int BackgroundBlur { get; set; }
    public string BackgroundOverlayColor { get; set; } = "#000000";
    public int BackgroundOverlayOpacity { get; set; }

    // Header & avatar
    public int HeaderHeight { get; set; } = 180;
    public bool HeaderFullWidth { get; set; }
    public AvatarShape AvatarShape { get; set; } = AvatarShape.Circle;
    public int AvatarSize { get; set; } = 112;
    public string AvatarBorderColor { get; set; } = "#ffffff";

    // Typography
    public string HeadingFont { get; set; } = "Inter";
    public string BodyFont { get; set; } = "Inter";
    public int BaseFontSize { get; set; } = 16;
    public TextAlignment TextAlign { get; set; } = TextAlignment.Center;

    // Text colors
    public string TitleColor { get; set; } = "#ffffff";
    public string BioColor { get; set; } = "#e6eef5";
    public string CollectionTitleColor { get; set; } = "#ffffff";
    public string FooterColor { get; set; } = "#c9d8e6";

    // Buttons
    public ButtonStyle ButtonStyle { get; set; } = ButtonStyle.Fill;
    public int ButtonRadius { get; set; } = 14;
    public string ButtonColor { get; set; } = "#ffffff";
    public string ButtonTextColor { get; set; } = "#1e3a5f";
    public string ButtonHoverColor { get; set; } = "#e8f1f8";
    public string ButtonBorderColor { get; set; } = "#ffffff";
    public string ButtonShadowColor { get; set; } = "#0f1f33";

    // Social icons
    public SocialPlacement SocialPlacement { get; set; } = SocialPlacement.Top;
    public SocialColorMode SocialColorMode { get; set; } = SocialColorMode.Custom;
    public string SocialColor { get; set; } = "#ffffff";
    public int SocialSize { get; set; } = 26;

    // Layout
    public int ContentWidth { get; set; } = 620;
    public bool ShowBranding { get; set; } = true;

    /// <summary>Raw CSS appended to the page. Only site admins may edit this.</summary>
    public string? CustomCss { get; set; }

    public PageTheme Clone() => (PageTheme)MemberwiseClone();
}
