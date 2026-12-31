namespace BibleStudy.Core.Storage;

/// <summary>
/// A key word: chosen once, it carries its sign and color wherever it stands in the reading text. <paramref name="Forms"/> are the words that count as it
/// (Bund, Bundes), <paramref name="Strongs"/> the Hebrew and Greek words whose every translation counts too. <paramref name="Book"/> is empty for the whole Bible.
/// </summary>
public sealed record Keyword(long Id, string Word, IReadOnlyList<string> Forms, IReadOnlyList<string> Strongs, string Book, string Symbol, string Color);

public sealed partial class VaultStore
{
    void InitKeywords() => Exec("CREATE TABLE IF NOT EXISTS keywords(id INTEGER PRIMARY KEY, word TEXT NOT NULL, forms TEXT, strongs TEXT, book TEXT NOT NULL, symbol TEXT, color TEXT, created TEXT)");

    static string[] Parts(Microsoft.Data.Sqlite.SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? [] : r.GetString(i).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static string Joined(IEnumerable<string> parts) =>
        string.Join(';', parts.Select(p => p.Replace(';', ' ').Trim()).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));

    /// <summary>The key words of the vault, by the alphabet.</summary>
    public List<Keyword> GetKeywords() =>
        Query("SELECT id,word,forms,strongs,book,symbol,color FROM keywords ORDER BY word COLLATE NOCASE, id", _ => { },
            r => new Keyword(r.GetInt64(0), r.GetString(1), Parts(r, 2), Parts(r, 3), r.GetString(4), r.IsDBNull(5) ? "" : r.GetString(5), r.IsDBNull(6) ? "" : r.GetString(6)));

    /// <summary>
    /// Saves a key word (a new one has the id 0) and returns its id. The same word is there once for a book: saving it a second time changes the one there is.
    /// </summary>
    public long SaveKeyword(Keyword k)
    {
        var word = k.Word.Trim();
        var twin = GetKeywords().FirstOrDefault(x => x.Id != k.Id && x.Book == k.Book && string.Equals(x.Word, word, StringComparison.OrdinalIgnoreCase));
        if (twin is not null)
        {
            if (k.Id != 0) DeleteKeyword(k.Id);
            k = k with { Id = twin.Id };
        }
        using var con = Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = k.Id == 0
            ? "INSERT INTO keywords(word,forms,strongs,book,symbol,color,created) VALUES($w,$f,$s,$b,$y,$c,$t); SELECT last_insert_rowid()"
            : "UPDATE keywords SET word=$w, forms=$f, strongs=$s, book=$b, symbol=$y, color=$c WHERE id=$i; SELECT $i";
        cmd.Parameters.AddWithValue("$w", word); cmd.Parameters.AddWithValue("$f", Joined(k.Forms)); cmd.Parameters.AddWithValue("$s", Joined(k.Strongs));
        cmd.Parameters.AddWithValue("$b", k.Book); cmd.Parameters.AddWithValue("$y", k.Symbol); cmd.Parameters.AddWithValue("$c", k.Color);
        cmd.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o")); cmd.Parameters.AddWithValue("$i", k.Id);
        return (long)cmd.ExecuteScalar()!;
    }

    public void DeleteKeyword(long id) => Exec("DELETE FROM keywords WHERE id=$i", c => c.Parameters.AddWithValue("$i", id));
}
