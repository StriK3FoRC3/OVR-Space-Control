// HexColor: parses typed hex colour text ("#RRGGBB", "RRGGBB", short "RGB") and formats "#RRGGBB"; pure, never throws.
using System.Globalization;

internal static class HexColor
{
    /// <summary>Longest text that is looked at (a pasted text longer than this is no colour).</summary>
    public const int MaxTextLength = 16;

    /// <summary>
    /// Optional white space around, an optional leading '#', then exactly 6 hex digits, or exactly 3 (each digit doubled: "F0A" = FF00AA).
    /// Upper or lower case. Anything else (null, empty, "#", other lengths, "0xFF4689", inner spaces, other characters) is false.
    /// </summary>
    public static bool TryParse(string? text, out int rgb)
    {
        rgb = 0;
        if (text is null || text.Length > MaxTextLength) return false;
        var digits = text.AsSpan().Trim();
        if (digits.Length > 0 && digits[0] == '#') digits = digits[1..];
        if (digits.Length is not (3 or 6)) return false;
        foreach (char c in digits)
            if (!char.IsAsciiHexDigit(c)) return false;
        if (digits.Length == 3)
        {
            Span<char> doubled = stackalloc char[6];
            for (int i = 0; i < 3; i++) doubled[2 * i] = doubled[2 * i + 1] = digits[i];
            return int.TryParse(doubled, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
        }
        return int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
    }

    /// <summary>"#RRGGBB" of the lower 24 bits.</summary>
    public static string Format(int rgb) => $"#{rgb & 0xFFFFFF:X6}";
}
