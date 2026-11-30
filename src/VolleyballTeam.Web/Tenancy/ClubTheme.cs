using System.Globalization;
using VolleyballTeam.Domain.Entities;
using VolleyballTeam.Infrastructure.Services;

namespace VolleyballTeam.Web.Tenancy;

public static class ClubTheme
{
    public const string DefaultPrimary = "#1d4ed8";
    public const string DarkText = "#0f172a";
    public const string LightText = "#ffffff";

    // Colors are written into an inline style, so anything that isn't a plain hex value is dropped.
    public static string CssVariables(Club? club)
    {
        if (club is null)
        {
            return "";
        }

        var css = "";
        if (ClubService.IsHexColor(club.PrimaryColor))
        {
            css += $"--club-primary:{club.PrimaryColor};--club-on-primary:{TextOn(club.PrimaryColor)};";
        }

        if (ClubService.IsHexColor(club.SecondaryColor))
        {
            css += $"--club-secondary:{club.SecondaryColor};";
        }

        return css;
    }

    // Picks whichever of white or dark text has the higher WCAG contrast ratio against the background.
    public static string TextOn(string hexColor)
    {
        if (!ClubService.IsHexColor(hexColor))
        {
            return LightText;
        }

        var luminance = Luminance(hexColor);
        var whiteContrast = 1.05 / (luminance + 0.05);
        var darkContrast = (luminance + 0.05) / (Luminance(DarkText) + 0.05);
        return whiteContrast >= darkContrast ? LightText : DarkText;
    }

    private static double Luminance(string hex) =>
        0.2126 * Channel(hex, 1) + 0.7152 * Channel(hex, 3) + 0.0722 * Channel(hex, 5);

    private static double Channel(string hex, int start)
    {
        var value = int.Parse(hex.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
