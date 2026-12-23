namespace BibleStudy.Core.Search.Meaning;

/// <summary>Where the file of the search in one's own words is downloaded from. A new file gets a new name, so an old one is never taken for it.
/// It lies on a branch of its own (search-data) that holds nothing else: not among the releases, and not in the history of the code.</summary>
public static class MeaningSource
{
    public const string FileName = "meaning-1.bsm";
    public const string Url = "https://raw.githubusercontent.com/Trofline/BibleStudy/search-data/" + FileName;
    /// <summary>SHA-256 of that very file.</summary>
    public const string Sha256 = "7e4b8a0c36dae7c841d1047ba4834dd242932305320c9ffac9bdc81d99ae0de8";
    public const int SizeMb = 62;
}
