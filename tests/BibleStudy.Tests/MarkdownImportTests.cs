using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Microsoft.Data.Sqlite;

namespace BibleStudy.Tests;

public class MarkdownImportTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "bs_md_" + Guid.NewGuid().ToString("N"));
    public MarkdownImportTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Head_with_title_and_tags_and_heading_that_repeats_the_title()
    {
        var p = MarkdownImport.Parse("---\ntitle: \"Gnade\"\ndate: 2026-01-01\ntags: [\"Lehre\", \"Heil\"]\n---\n\n# Gnade\n\nText mit #Paulus und [Römer 8,28](Bibelstellen.md#v1).\n", "irgendwas.md");
        Assert.Equal(MarkdownImport.PageKind.Document, p.Kind);
        Assert.Equal("Gnade", p.Title);
        Assert.Equal(["Lehre", "Heil", "Paulus"], p.Tags);
        Assert.Equal("Text mit #Paulus und Römer 8,28.", p.Body);
    }

    [Fact]
    public void Block_list_of_tags_and_title_from_the_file_name()
    {
        var p = MarkdownImport.Parse("---\ntags:\n  - a\n  - b c\n---\nNur Text", "Mein Titel.md");
        Assert.Equal("Mein Titel", p.Title);
        Assert.Equal(["a", "b c"], p.Tags);
        Assert.Equal("Nur Text", p.Body);
    }

    [Fact]
    public void Markdown_links_between_files_become_document_links_and_web_links_stay()
    {
        var body = MarkdownImport.FromMarkdownLinks("Siehe [Gnade](Gnade.md), [mehr dazu](Ordner/Gnade%20und%20Frieden.md#teil), [Web](https://example.org/a.md) und [[Ordner/Tiefe]].");
        Assert.Equal("Siehe [[Gnade]], [[Gnade und Frieden|mehr dazu]], [Web](https://example.org/a.md) und [[Tiefe]].", body);
    }

    [Fact]
    public void A_note_of_the_export_gives_back_only_the_note()
    {
        var text = "---\nverse: \"Römer 8,28\"\n---\n\n# Römer 8,28\n\n> Wir wissen aber, dass denen, die Gott lieben...\n\nMeine Notiz.\n\n## Erwähnt in Notizen zu\n\n- [[Johannes 3,16]]\n";
        var p = MarkdownImport.Parse(text, "Römer 8,28.md");
        Assert.Equal(MarkdownImport.PageKind.Note, p.Kind);
        Assert.Equal(new VerseRef("ROM", 8, 28), p.Verse);
        Assert.Equal("Meine Notiz.", p.Body);
    }

    [Fact]
    public void A_note_of_the_browser_version_comes_in()
    {
        // the same text as in tests/web/app.test.mjs (docs/app/text.js, noteFile)
        var p = MarkdownImport.Parse("---\nverse: \"1 Corinthians 13:4\"\n---\n\n# 1 Corinthians 13:4\n\nLove\nis patient\n", "1 Corinthians 13_4.md");
        Assert.Equal(MarkdownImport.PageKind.Note, p.Kind);
        Assert.Equal(new VerseRef("1CO", 13, 4), p.Verse);
        Assert.Equal("Love\nis patient", p.Body);
        // every English book name the page writes is understood
        foreach (var (name, id) in BibleStudy.Core.Import.BookData.EnglishNames.Select(n => n == "Song of Solomon" ? "Song" : n).Zip(BibleStudy.Core.Import.BookData.UsfmIds))
            Assert.Equal(new VerseRef(id, 1, 2), MarkdownImport.Parse($"---\nverse: \"{name} 1:2\"\n---\n\n# {name} 1:2\n\nx\n", "x.md").Verse);
    }

    [Fact]
    public void Two_files_of_one_title_both_join_the_document_that_is_there()
    {
        var store = new VaultStore(Path.Combine(_dir, "two.db"), "two");
        store.AddDocument("Index", "alt", null, false, []);
        var src = Path.Combine(_dir, "two");
        foreach (var (folder, line) in new[] { ("A", "aus A"), ("B", "aus B") })
        {
            Directory.CreateDirectory(Path.Combine(src, folder));
            File.WriteAllText(Path.Combine(src, folder, "Index.md"), "alt\n" + line);
        }
        MarkdownImport.ImportFolder(store, src);
        var body = store.GetDocuments().Single(d => d.Title == "Index").Body;
        Assert.Contains("aus A", body);
        Assert.Contains("aus B", body);
    }

    [Fact]
    public void Two_new_files_of_one_title_become_one_document_in_the_folder_of_the_first()
    {
        var store = new VaultStore(Path.Combine(_dir, "new.db"), "new");
        var src = Path.Combine(_dir, "new");
        foreach (var folder in new[] { "A", "B" })
        {
            Directory.CreateDirectory(Path.Combine(src, folder));
            File.WriteAllText(Path.Combine(src, folder, "Index.md"), "aus " + folder);
        }
        MarkdownImport.ImportFolder(store, src);
        var doc = Assert.Single(store.GetDocuments());
        Assert.Contains("aus A", doc.Body);
        Assert.Contains("aus B", doc.Body);
        Assert.Equal("A", store.GetFolders().Single(f => f.Id == doc.FolderId).Name);
    }

    [Fact]
    public void A_file_that_is_not_UTF8_keeps_its_umlauts()
    {
        var store = new VaultStore(Path.Combine(_dir, "old.db"), "old");
        var src = Path.Combine(_dir, "old");
        Directory.CreateDirectory(src);
        const string text = "Grüße über den Römerbrief: Gott ist größer.";
        File.WriteAllBytes(Path.Combine(src, "Alt.md"), System.Text.Encoding.Latin1.GetBytes(text));
        File.WriteAllText(Path.Combine(src, "Neu.md"), text, new System.Text.UnicodeEncoding(false, true));
        File.WriteAllText(Path.Combine(src, "Normal.md"), text);
        MarkdownImport.ImportFolder(store, src);
        Assert.Equal(3, store.GetDocuments().Count);
        Assert.All(store.GetDocuments(), d => Assert.Equal(text, d.Body));
    }

    [Fact]
    public void Links_between_the_files_of_a_folder_find_each_other_whichever_comes_first()
    {
        var store = new VaultStore(Path.Combine(_dir, "links.db"), "links");
        var src = Path.Combine(_dir, "links");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "A.md"), "zu [[B]]");
        File.WriteAllText(Path.Combine(src, "B.md"), "zu [[A]]");
        MarkdownImport.ImportFolder(store, src);
        var docs = store.GetDocuments().ToDictionary(d => d.Title);
        Assert.Equal($"zu [[#{docs["B"].Id}:B]]", docs["A"].Body);
        Assert.Equal($"zu [[#{docs["A"].Id}:A]]", docs["B"].Body);
        // and a document made afterwards is linked at once again
        store.AddDocument("C", "zu [[A]]", null, false, []);
        Assert.Equal($"zu [[#{docs["A"].Id}:A]]", store.GetDocuments().Single(d => d.Title == "C").Body);
    }

    [Fact]
    public void An_empty_head_is_read() => Assert.Equal("Text", MarkdownImport.Parse("---\n---\nText", "a").Body);

    [Fact]
    public void Folder_becomes_vault_folders_documents_merge_instead_of_copying()
    {
        var store = new VaultStore(Path.Combine(_dir, "v.db"), "t");
        var have = store.AddDocument("Gnade", "Zeile eins\nZeile zwei", null, false, ["alt"]);
        var src = Path.Combine(_dir, "src");
        Directory.CreateDirectory(Path.Combine(src, "Lehre", "Heil")); Directory.CreateDirectory(Path.Combine(src, ".obsidian"));
        File.WriteAllText(Path.Combine(src, "Gnade.md"), "---\ntags: [neu]\n---\nZeile eins\nZeile zwei\nZeile drei");
        File.WriteAllText(Path.Combine(src, "Lehre", "Heil", "Rettung.md"), "# Rettung\n\nSiehe [Gnade](../../Gnade.md).");
        File.WriteAllText(Path.Combine(src, ".obsidian", "x.md"), "nicht lesen");
        File.WriteAllText(Path.Combine(src, "Start.md"), "# Start\n\nExport aus BibleStudy");

        var r = MarkdownImport.ImportFolder(store, src, new HashSet<string> { "Start" });
        Assert.Equal((1, 1, 0, 1, 2), (r.Added, r.Merged, r.Notes, r.Skipped, r.Folders));
        var docs = store.GetDocuments();
        Assert.Equal(2, docs.Count);
        var gnade = docs.Single(d => d.Title == "Gnade");
        Assert.Equal(have, gnade.Id);
        Assert.Equal("Zeile eins\nZeile zwei\nZeile drei", gnade.Body.ReplaceLineEndings("\n"));
        Assert.Contains("neu", gnade.Tags);
        var rettung = docs.Single(d => d.Title == "Rettung");
        var folders = store.GetFolders();
        Assert.Equal("Heil", folders.Single(f => f.Id == rettung.FolderId).Name);
        Assert.Equal("Lehre", folders.Single(f => f.Id == folders.Single(x => x.Name == "Heil").ParentId).Name);

        // the same folder again changes nothing
        var again = MarkdownImport.ImportFolder(store, src, new HashSet<string> { "Start" });
        Assert.Equal((0, 0, 2), (again.Added, again.Merged, again.Unchanged));
        Assert.Equal(2, store.GetDocuments().Count);
    }
}
