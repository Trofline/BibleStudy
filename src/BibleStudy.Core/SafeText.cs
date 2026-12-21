using System.Text;

namespace BibleStudy.Core;

public static class SafeText
{
    /// <summary>
    /// The text with accents and vowel points as signs of their own (form D), to leave them out in a comparison. A half emoji (a text cut in the
    /// middle of one, a key pressed halfway) makes .NET's own Normalize throw; here it becomes "�" like in a file.
    /// </summary>
    public static string Unaccented(this string s)
    {
        try { return s.Normalize(NormalizationForm.FormD); }
        catch (ArgumentException) { return Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(s)).Normalize(NormalizationForm.FormD); }
    }
}
