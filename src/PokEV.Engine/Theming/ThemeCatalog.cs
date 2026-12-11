using System.Globalization;

namespace PokEV.Engine.Theming;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb FromHex(string hex)
    {
        string h = hex.TrimStart('#');
        if (h.Length == 8) h = h[2..]; // drop alpha
        if (h.Length != 6) throw new FormatException($"Expected #RRGGBB, got '{hex}'.");
        return new Rgb(
            byte.Parse(h[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(h[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(h[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    public string Hex => $"{R:X2}{G:X2}{B:X2}";

    /// <summary>WCAG relative luminance, 0 (black) .. 1 (white).</summary>
    public double Luminance => 0.2126 * Lin(R) + 0.7152 * Lin(G) + 0.0722 * Lin(B);

    private static double Lin(byte c)
    {
        double s = c / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    public override string ToString() => "#" + Hex;
}

/// <summary>Where a color is used: it decides how a theme transforms it.</summary>
public enum ColorRole
{
    Background = 0,
    Foreground = 1,
    Border = 2
}

/// <summary>
/// A theme is a set of variables. Colors: every color the UI uses is passed through <see cref="ThemeCatalog.Map"/>,
/// driven by the variables below; typography and borders are plain values.
/// </summary>
public sealed record ThemeDefinition(
    string Id,
    string Name,
    bool IsDark,
    // Typography
    string FontFamily,
    string MonoFontFamily,
    double BaseFontSize,
    // Borders
    double CardCornerRadius,
    double ControlCornerRadius,
    double BorderThickness,
    // Colors: lightness of the darkest surface (dark themes), hue pull toward HueTarget (0..1), saturation scale,
    // and an optional tint blended into surfaces (SurfaceTint) and into dark text (TextTint).
    double SurfaceLightness = 0.09,
    double HueTarget = 0.0,
    double HuePull = 0.0,
    double SaturationScale = 1.0,
    string? SurfaceTint = null,
    double SurfaceTintStrength = 0.0,
    string? TextTint = null,
    double TextTintStrength = 0.0,
    double MinTextContrast = 4.5);

public static class ThemeCatalog
{
    public const string DefaultThemeId = "classic-light";

    public static readonly IReadOnlyList<ThemeDefinition> All =
    [
        new("classic-light", "Classique clair", IsDark: false,
            FontFamily: "Segoe UI", MonoFontFamily: "Consolas", BaseFontSize: 13,
            CardCornerRadius: 10, ControlCornerRadius: 7, BorderThickness: 1),
        new("classic-dark", "Classique sombre", IsDark: true,
            FontFamily: "Segoe UI", MonoFontFamily: "Consolas", BaseFontSize: 13,
            CardCornerRadius: 10, ControlCornerRadius: 7, BorderThickness: 1,
            SurfaceLightness: 0.10),
        new("futuristic", "Futuriste", IsDark: true,
            FontFamily: "Bahnschrift", MonoFontFamily: "Cascadia Mono, Consolas", BaseFontSize: 13,
            CardCornerRadius: 2, ControlCornerRadius: 2, BorderThickness: 1,
            SurfaceLightness: 0.06, HueTarget: 190, HuePull: 0.35, SaturationScale: 1.2,
            SurfaceTint: "#0A2540", SurfaceTintStrength: 0.45),
        new("retro", "Rétro", IsDark: false,
            FontFamily: "Georgia", MonoFontFamily: "Courier New", BaseFontSize: 13,
            CardCornerRadius: 0, ControlCornerRadius: 0, BorderThickness: 1.5,
            HueTarget: 30, HuePull: 0.25, SaturationScale: 0.7,
            SurfaceTint: "#F3E5C0", SurfaceTintStrength: 0.6,
            TextTint: "#3B2A16", TextTintStrength: 0.55)
    ];

    public static ThemeDefinition Get(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    /// <summary>Maps a light-theme color to the theme. Text keeps at least MinTextContrast against the main surface.</summary>
    public static Rgb Map(ThemeDefinition theme, Rgb color, ColorRole role)
    {
        var mapped = MapRaw(theme, color, role);
        if (role == ColorRole.Foreground && !IsOnFillText(color))
        {
            // Text must read on both the card surface (white) and the app canvas (#F1F5F9) of the light design.
            mapped = EnsureContrast(mapped, MapRaw(theme, new Rgb(255, 255, 255), ColorRole.Background), theme.MinTextContrast);
            mapped = EnsureContrast(mapped, MapRaw(theme, new Rgb(0xF1, 0xF5, 0xF9), ColorRole.Background), theme.MinTextContrast);
        }

        return mapped;
    }

    public static Rgb Map(ThemeDefinition theme, string hex, ColorRole role) => Map(theme, Rgb.FromHex(hex), role);

    // White-ish text is drawn on colored fills (buttons, badges): it stays light in every theme.
    private static bool IsOnFillText(Rgb c) => ToHsl(c).L > 0.9;

    private static Rgb MapRaw(ThemeDefinition theme, Rgb color, ColorRole role)
    {
        var (h, s, l) = ToHsl(color);
        bool isNeutral = s < 0.18;
        if (!isNeutral && theme.HuePull > 0.0)
        {
            double delta = ((theme.HueTarget - h + 540.0) % 360.0) - 180.0;
            h = (h + delta * theme.HuePull + 360.0) % 360.0;
        }

        s = Math.Clamp(s * theme.SaturationScale, 0.0, 1.0);

        if (theme.IsDark)
        {
            // Light tints become dark surfaces: tone their saturation down so colored text still stands out.
            if (role != ColorRole.Foreground && !(l is > 0.3 and < 0.7) && l >= 0.3) s *= 0.45;
            l = role switch
            {
                ColorRole.Foreground => l > 0.9 ? l : Math.Clamp(1.0 - l, 0.72, 0.93),
                // Saturated mid tones are fills (buttons, badges): keep them so white text stays readable.
                _ when !isNeutral && l is > 0.3 and < 0.7 => l * 0.92,
                // Dark backgrounds (inverse chips) stay dark; light surfaces and tints become dark surfaces.
                ColorRole.Background when l < 0.3 => Math.Max(l, theme.SurfaceLightness + 0.04),
                ColorRole.Border => Math.Clamp(theme.SurfaceLightness + (1.0 - l) * 0.75 + 0.08, 0.0, 0.6),
                _ => theme.SurfaceLightness + (1.0 - l) * 0.58
            };
        }

        var result = FromHsl(h, s, l);
        // Surfaces are the dark areas of a dark theme and the light areas of a light theme.
        bool isSurface = role != ColorRole.Foreground && (theme.IsDark ? l < 0.3 : l > 0.6);
        if (isSurface && theme.SurfaceTint is not null)
        {
            result = Blend(result, Rgb.FromHex(theme.SurfaceTint), theme.SurfaceTintStrength * (theme.IsDark ? 1.0 : l));
        }
        else if (role == ColorRole.Foreground && theme.TextTint is not null && l < 0.5)
        {
            result = Blend(result, Rgb.FromHex(theme.TextTint), theme.TextTintStrength);
        }

        return result;
    }

    public static double Contrast(Rgb a, Rgb b)
    {
        double la = a.Luminance, lb = b.Luminance;
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Moves <paramref name="fg"/> lightness away from <paramref name="bg"/> until the contrast ratio is reached.</summary>
    public static Rgb EnsureContrast(Rgb fg, Rgb bg, double minRatio)
    {
        if (Contrast(fg, bg) >= minRatio) return fg;

        var (h, s, l) = ToHsl(fg);
        bool goLighter = bg.Luminance < 0.18;
        for (int i = 0; i < 100; i++)
        {
            l = Math.Clamp(l + (goLighter ? 0.01 : -0.01), 0.0, 1.0);
            var candidate = FromHsl(h, s, l);
            if (Contrast(candidate, bg) >= minRatio) return candidate;
        }

        return goLighter ? new Rgb(255, 255, 255) : new Rgb(0, 0, 0);
    }

    /// <summary>Black-ish or white-ish text, whichever reads better on <paramref name="bg"/>.</summary>
    public static Rgb BestTextOn(Rgb bg, Rgb dark, Rgb light) =>
        Contrast(dark, bg) >= Contrast(light, bg) ? dark : light;

    public static Rgb Blend(Rgb a, Rgb b, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return new Rgb(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static (double H, double S, double L) ToHsl(Rgb c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2.0;
        if (max - min < 1e-9) return (0.0, 0.0, l);

        double d = max - min;
        double s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60.0, s, l);
    }

    public static Rgb FromHsl(double h, double s, double l)
    {
        if (s < 1e-9)
        {
            byte v = (byte)Math.Round(Math.Clamp(l, 0.0, 1.0) * 255);
            return new Rgb(v, v, v);
        }

        double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        double p = 2 * l - q;
        double hk = h / 360.0;
        return new Rgb(Channel(p, q, hk + 1.0 / 3), Channel(p, q, hk), Channel(p, q, hk - 1.0 / 3));

        static byte Channel(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            double v = t < 1.0 / 6 ? p + (q - p) * 6 * t
                : t < 0.5 ? q
                : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6
                : p;
            return (byte)Math.Round(Math.Clamp(v, 0.0, 1.0) * 255);
        }
    }
}
