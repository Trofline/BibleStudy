using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Timeline of the Bible with the places of the chosen event on the map.</summary>
public partial class MainWindow
{
    void InitFamily()
    {
        FamilyPane.CloseRequested += ShowReader;
        FamilyPane.PersonProvider = id => _hello.GetPersonAsync(id);
        FamilyPane.Label = r => Label(r);
        FamilyPane.OpenVerse += OpenWonderVerse;
        FamilyPane.FindVerses += async name => { ShowReader(); RevealSideTab(0); SearchBox.Text = $"Person:\"{name}\""; await SearchAsync(); };
        FamilyPane.PeopleProvider = async () => _lexIndex ??= await _hello.GetLexiconIndexAsync();
        FamilyBtn.Click += async (_, _) =>
        {
            Home.IsVisible = false; ReaderHost.IsVisible = false; GraphPane.IsVisible = false; KnowledgePane.IsVisible = false; MapPane.IsVisible = false; TimelinePane.IsVisible = false; FamilyPane.IsVisible = true;
            await FamilyPane.OpenAsync();
        };
    }

    void InitTimeline()
    {
        TimelinePane.CloseRequested += ShowReader;
        TimelinePane.MapProvider = async () => _worldMap ??= await BibleStudy.Core.Models.WorldMap.LoadAsync(_http, Path.Combine(_root, "cache"));
        // the entries are in the language of the program, so are the books; other names of the translation only where the program has none
        TimelinePane.BookName = id => BookNameLanguage is "de" or "en" ? BibleStudy.Core.Import.BookData.NameOf(id, BookNameLanguage) : BookName(id);
        TimelinePane.BookShort = id => BibleStudy.Core.Import.BookData.ShortName(id, BookNameLanguage) ?? BookName(id);
        TimelinePane.TextProvider = async (from, to) =>
        {
            if (TranslationBox.SelectedItem is not TranslationInfo t) return "";
            var chapter = await _provider.GetChapterAsync(t.Id, from.Book, from.Chapter);
            return string.Join(" ", Enumerable.Range(from.Verse, Math.Max(1, to - from.Verse + 1)).Select(v => PlainVerse(chapter, v)).Where(x => x.Length > 0));
        };
        TimelinePane.OpenVerse += async (book, chapter, verse) => await GoToAsync(book, chapter, verse);
        TimelineBtn.Click += (_, _) =>
        {
            Home.IsVisible = false; ReaderHost.IsVisible = false; GraphPane.IsVisible = false; KnowledgePane.IsVisible = false; MapPane.IsVisible = false; FamilyPane.IsVisible = false; TimelinePane.IsVisible = true;
            TimelinePane.Open(_curBook, _curChapter);
        };
    }
}
