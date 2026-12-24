using System.Globalization;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// Android: Malayalam, Tamil, Hindi and other scripts came out as boxes (feedback of a reader, issue #206). The fonts of the program do not have these
/// scripts, so Avalonia takes a font of the system. On Android that is one variable font for all weights, and its file always says "regular". When a
/// script is first drawn semi-bold (the name of the book above the chapter), Avalonia 12.1.4 keeps the font under "semi-bold" only, takes it for the
/// regular one as well, does not find it under "regular", and remembers that failure until the program ends: the verses become boxes.
/// Asked for in its regular weight first, the font is kept in the right place, and the bold weights are found after it.
/// </summary>
static class FallbackFonts
{
    /// <summary>One letter of every script that the offered translations are written in and that the fonts of the program do not have.</summary>
    static readonly (string Script, int Letter)[] Scripts =
    [
        ("Malayalam", 0x0D06), ("Tamil", 0x0B86), ("Devanagari", 0x0906), ("Bengali", 0x0986), ("Telugu", 0x0C06), ("Kannada", 0x0C86),
        ("Gurmukhi", 0x0A06), ("Gujarati", 0x0A86), ("Oriya", 0x0B06), ("Sinhala", 0x0D86), ("Thai", 0x0E01), ("Lao", 0x0E81), ("Khmer", 0x1780),
        ("Myanmar", 0x1000), ("Tibetan", 0x0F40), ("Ethiopic", 0x1260), ("Arabic", 0x0628), ("Hebrew", 0x05D0), ("Syriac", 0x0710),
        ("Armenian", 0x0531), ("Georgian", 0x10D3), ("Coptic", 0x2C81), ("Limbu", 0x1901), ("Tifinagh", 0x2D30), ("Hanifi Rohingya", 0x10D00),
        ("Han", 0x4E2D), ("Hiragana", 0x3042), ("Hangul", 0xAC00),
    ];

    /// <summary>Before anything is drawn. Only Android needs it: elsewhere the system finds its fonts by their name as well.</summary>
    public static void Prepare()
    {
        if (!OperatingSystem.IsAndroid()) return;
        try
        {
            var fonts = FontManager.Current;
            foreach (var (_, letter) in Scripts)
                if (fonts.TryMatchCharacter(letter, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, null, CultureInfo.CurrentUICulture, out var found))
                    fonts.TryGetGlyphTypeface(found, out _);
        }
        catch (Exception ex) { ErrorLog.Write(ex); }   // never a reason not to start
    }
}
