namespace BibleStudy.Core.Import;

/// <summary>
/// Finds the books of one file by its own names for them. The language of the file decides where a name means different books in different languages, and a file that
/// counts four books of Kings (Septuagint, Vulgate, Synodal Bible) has its first two under Samuel.
/// </summary>
sealed class BookResolver
{
    readonly string? _language;
    readonly Dictionary<string, string?> _known = new(StringComparer.Ordinal);

    public BookResolver(string? language, IEnumerable<string>? names = null)
    {
        _language = LanguageGuess.Normalize(language);
        if (names is null) return;
        var keys = names.Take(20_000).Distinct().Take(500).Select(BookNames.Key).ToHashSet();
        FourKings = keys.Any(k => k.Length > 3 && k[0] == '4' && IsKings(k[1..])) || keys.Any(k => k.StartsWith("iv", StringComparison.Ordinal) && k.Length > 5 && IsKings(k[2..]));
    }

    /// <summary>The books of Samuel are the first two of four books of Kings.</summary>
    public bool FourKings { get; }

    static bool IsKings(string rest) => BibleImporters.BookFromName("1" + rest) == "1KI" || BookNames.Find("1" + rest) is "1KI" or "1SA" && BookNames.Find("2" + rest) is "2KI" or "2SA";

    static readonly string[] Unbound = "TOB JDT ESG WIS SIR BAR LJE S3Y SUS BEL 1MA 2MA 3MA 4MA 1ES 2ES MAN PS2 PSS ODA".Split(' ');

    public string? Find(string name)
    {
        if (_known.TryGetValue(name, out var id)) return id;
        if (_known.Count > 20_000) _known.Clear();
        return _known[name] = Look(name);
    }

    string? Look(string name)
    {
        name = name.Trim().TrimEnd('.', ':', ',');
        if (name.Length is 0 or > 110) return null;
        if (BookData.IsBook(name)) return name;
        // "01O", "40N", "67A": the numbers of the Unbound Bible
        if (name.Length == 3 && name[2] is 'O' or 'N' or 'A' && int.TryParse(name[..2], out var number)) return number <= 66 ? BookData.UsfmIds[Math.Max(1, number) - 1] : number - 67 < Unbound.Length ? Unbound[number - 67] : null;
        var key = BookNames.Key(name);
        if (FourKings && key.Length > 3)
        {
            var (n, rest) = key.StartsWith("iii", StringComparison.Ordinal) ? (3, key[3..]) : key.StartsWith("ii", StringComparison.Ordinal) ? (2, key[2..]) : key.StartsWith("iv", StringComparison.Ordinal) ? (4, key[2..])
                : key[0] == 'i' ? (1, key[1..]) : key[0] is >= '1' and <= '4' ? (key[0] - '0', key[1..]) : (0, "");
            if (n > 0 && rest.Length > 1 && IsKings(rest)) return n switch { 1 => "1SA", 2 => "2SA", 3 => "1KI", _ => "2KI" };
        }
        if (_language is not (null or "de" or "en") && BookNames.FindIn(name, _language) is { } own) return own;
        if (BibleImporters.BookFromName(name) is { } usual) return usual;
        if (BookNames.Find(name, _language) is { } any) return any;
        // "Postanje (1. Mojsijeva)"
        return name.IndexOf('(') is > 1 and var open && name.IndexOf(')', open) is var close && close > open + 1 ? Look(name[..open]) ?? (name.AsSpan(open, close - open).ToString().Any(TextRepair.IsLetter) ? Look(name[(open + 1)..close]) : null) : null;
    }

    /// <summary>For lines of free text: only names of the file's own language, German and English, so that an ordinary word is not taken for a book.</summary>
    public string? FindTitle(string name)
    {
        name = name.Trim().TrimEnd('.', ':', ',');
        if (name.Length is 0 or > 110 || !name.Any(TextRepair.IsLetter)) return null;
        if (FourKings && Find(name) is "1SA" or "2SA" or "1KI" or "2KI") return Find(name);
        var found = (_language is not (null or "de" or "en") ? BookNames.FindIn(name, _language) : null) ?? BibleImporters.BookFromName(name) ?? (_language is null ? BookNames.Find(name) : _language is "de" or "en" ? BookNames.FindIn(name, _language) : null);
        return found ?? (name.IndexOf('(') is > 3 and var open && name.EndsWith(')') ? FindTitle(name[..open]) : null);
    }
}
