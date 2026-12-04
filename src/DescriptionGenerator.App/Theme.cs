namespace DescriptionGenerator.App;

/// <summary>
/// Fischer Connectors brand colors and shared fonts - identical to the Tooling Part Number Generator's theme
/// so the two apps look like one family. BrandRed was sampled directly from the real logo
/// (assets/Fo_red_white_RGB.png). Every use of brand color in the UI reads from here, so any future color
/// change is a one-line edit.
/// </summary>
internal static class Theme
{
    public static readonly Color BrandRed = ColorTranslator.FromHtml("#DA291C");
    public static readonly Color BrandRedDark = ColorTranslator.FromHtml("#B01F14");
    public static readonly Color BrandRedTint = ColorTranslator.FromHtml("#FCEAE8");

    public static readonly Color Navy = ColorTranslator.FromHtml("#1B3B6E");
    public static readonly Color NavyDark = ColorTranslator.FromHtml("#12294E");
    public static readonly Color NavyTint = ColorTranslator.FromHtml("#E7ECF3");

    public static readonly Color AppBackground = ColorTranslator.FromHtml("#D3D6DA");
    public static readonly Color CardBackground = Color.White;
    public static readonly Color Border = ColorTranslator.FromHtml("#B7BBC1");

    public static readonly Color TextPrimary = ColorTranslator.FromHtml("#202124");
    public static readonly Color TextSecondary = ColorTranslator.FromHtml("#5F6368");
    public static readonly Color TextDisabled = ColorTranslator.FromHtml("#9AA0A6");
    public static readonly Color BorderDisabled = ColorTranslator.FromHtml("#C4C7CC");

    public static readonly Color SuccessBackground = ColorTranslator.FromHtml("#EAF7ED");
    public static readonly Color SuccessBackgroundHover = ColorTranslator.FromHtml("#D8F0DE");
    public static readonly Color SuccessText = ColorTranslator.FromHtml("#1E7B34");

    // Aliases (not new values) so error-banner code reads as "this is an error" rather than "this happens
    // to use the brand red".
    public static readonly Color ErrorBackground = BrandRedTint;
    public static readonly Color ErrorText = BrandRed;

    public static readonly Color WarningBackground = ColorTranslator.FromHtml("#FFF4D6");
    public static readonly Color WarningText = ColorTranslator.FromHtml("#7A5200");

    private const string FontFamily = "Segoe UI";

    public static Font Base { get; } = new(FontFamily, 10.5f);
    public static Font BaseBold { get; } = new(FontFamily, 10.5f, FontStyle.Bold);
    public static Font Small { get; } = new(FontFamily, 9.5f);
    public static Font SmallBold { get; } = new(FontFamily, 9.5f, FontStyle.Bold);
    public static Font SectionHeader { get; } = new(FontFamily, 12f, FontStyle.Bold);
    public static Font Wordmark { get; } = new(FontFamily, 17f, FontStyle.Bold);
    public static Font Tagline { get; } = new(FontFamily, 10f);
    public static Font NavItem { get; } = new(FontFamily, 11f, FontStyle.Bold);
    public static Font ResultBanner { get; } = new(FontFamily, 12f, FontStyle.Bold);
    public static Font Preview { get; } = new(FontFamily, 15f, FontStyle.Bold);
}
