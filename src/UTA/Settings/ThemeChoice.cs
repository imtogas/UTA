using System.Globalization;

namespace UTA.Settings;

/// <summary>Turns the saved appearance into the palette the app wears. Never throws: anything unreadable means its default.</summary>
public static class ThemeChoice
{
    /// <summary>Only "custom" with a readable first colour wears Discord's rules; any other id (a beta 76 ready theme, "windows") is Kairos.</summary>
    public static bool IsCustom(AppearanceSettings a) => a.Theme == "custom" && TryHex(a.First, out _);

    // Keep the original palette keys and all custom presets.
    internal static readonly ThemeSeed UtaSeed = new("kairos",
        Base: 0x101114, Surface: 0x1B1D22, SurfaceHover: 0x23262C, Stroke: 0x303238, Text: 0xF2F3F5, Subtext: 0xA0A5AE,
        Accent: ThemeColors.Brand, Success: 0x60D99B, Warning: 0xFFBC66, Danger: 0xFF818E);

    public static ThemePalette Resolve(AppearanceSettings a) =>
        IsCustom(a) && TryHex(a.First, out var first)
            ? ThemePalette.Discord(first, TryHex(a.Second, out var second) ? second : null)
            : ThemePalette.From(UtaSeed);

    /// <summary>"#RRGGBB" or "RRGGBB".</summary>
    public static bool TryHex(string? s, out uint rgb)
    {
        rgb = 0;
        s = s?.TrimStart('#');
        return s is { Length: 6 } && uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
    }
}
