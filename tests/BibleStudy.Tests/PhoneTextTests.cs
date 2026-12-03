using System.Text.RegularExpressions;
using BibleStudy.Core;

namespace BibleStudy.Tests;

/// <summary>A phone has no keyboard: the texts written for a PC lose their hints about keys there (Loc.ForPhone).</summary>
public class PhoneTextTests
{
    [Theory]
    [InlineData("Gehe zu … (Strg+K)", "Gehe zu …")]
    [InlineData("Go to … (Ctrl+K)", "Go to …")]
    [InlineData("Suchen (Enter)", "Suchen")]
    [InlineData("Nummer tippen (1–{0}) + Enter", "Nummer tippen (1–{0})")]
    [InlineData("Vorige Stelle (Umschalt+Enter)", "Vorige Stelle")]
    [InlineData("Nachricht schreiben, Enter sendet", "Nachricht schreiben")]
    [InlineData("Sucht in allen Dateien des Ordners (Groß- und Kleinschreibung egal). Esc leert das Feld.", "Sucht in allen Dateien des Ordners (Groß- und Kleinschreibung egal).")]
    [InlineData("Merken mit dem Knopf „Merken“ oben oder Strg+D; ein Klick auf den Eintrag springt zur Stelle.", "Merken mit dem Knopf „Merken“ oben; ein Tippen auf den Eintrag springt zur Stelle.")]
    [InlineData("Type a word or phrase and press Enter: the results appear below.", "Type a word or phrase: the results appear below.")]
    [InlineData("Ctrl+B shows and hides it, drag its edge to make it wider.", "Drag its edge to make it wider.")]
    [InlineData("A room code has 8 characters, for example K7F2-QXM9.", "A room code has 8 characters, for example K7F2-QXM9.")]
    [InlineData("Enter a title or a passage.", "Enter a title or a passage.")]
    [InlineData("Zurück, wo du vorher warst (Alt+←). Rechtsklick: die zuletzt besuchten Stellen", "Zurück, wo du vorher warst. Langes Drücken: die zuletzt besuchten Stellen")]
    [InlineData("Strg+Enter speichert", "")]
    [InlineData("Ir a … (Ctrl+K)", "Ir a …")]
    [InlineData("Notiz zu ", "Notiz zu ")]
    [InlineData("Grundtext nicht verfügbar: ", "Grundtext nicht verfügbar: ")]
    [InlineData("Escribe un número (1–{0}) + Intro", "Escribe un número (1–{0})")]
    public void Key_hints_go(string pc, string phone) => Assert.Equal(phone, Loc.ForPhone(pc));

    static readonly Regex Left = new(@"(?<![\p{L}\p{N}])(?:Strg|Ctrl|Cmd|Umschalt|Shift|Mayús|Maj)\s?\+|\((?:Enter|Intro|Entrée|Esc|Échap)\)|\+ (?:Enter|Intro|Entrée)\b|(?<![\p{L}\p{N}])(?:Esc|Échap)(?![\p{L}])");

    [Theory]
    [InlineData("de"), InlineData("en"), InlineData("es"), InlineData("fr"), InlineData("ru")]
    public void No_text_on_a_phone_names_a_key(string code)
    {
        var texts = code == "de" ? Loc.Texts("en").Keys.ToList() : Loc.Texts(code).Values.ToList();
        var left = texts.Select(Loc.ForPhone).Where(t => Left.IsMatch(t)).ToList();
        Assert.True(left.Count == 0, $"{left.Count} texts in {code} still name a key on a phone, e.g.:\n" + string.Join("\n", left.Take(10)));
    }
}
