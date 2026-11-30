using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BibleStudy.App;

/// <summary>
/// Studying together only starts after the user has read and agreed to what it means (who sees what, own responsibility, no warranty).
/// The agreement is stored with a version; a changed text (new version number) asks again. It can be withdrawn at any time.
/// </summary>
public partial class MainWindow
{
    const string CollabConsentVersion = "2";   // 2: the relay server for studying across networks

    bool CollabConsented => _settings.CollabConsent.StartsWith(CollabConsentVersion + "|", StringComparison.Ordinal);

    static readonly string[] ConsentPoints =
    [
        L("Im selben Netzwerk verbinden sich die Programme direkt, ohne Server. Über das Internet (mit Raum-Code) läuft die Verbindung über einen Vermittler-Server der Entwickler. Er reicht nur Ende-zu-Ende-verschlüsselte Nachrichten weiter und speichert nichts; die Entwickler können keine Inhalte lesen."),
        L("Die andere Person sieht deinen Namen und alles, was du ausdrücklich sendest, im selben Netzwerk auch deine Internetadresse (IP-Adresse). Über das Internet sieht der Vermittler-Server (betrieben bei Cloudflare) deine IP-Adresse, wie jede Webseite, die du aufrufst; Inhalte kann er nicht lesen."),
        L("Du entscheidest selbst, mit wem du dich verbindest und was du teilst. Verbinde dich nur mit Personen, denen du vertraust, und gib die Codes nur an sie weiter."),
        L("Teile nur Inhalte, an denen du die Rechte hast oder deren Weitergabe erlaubt ist. Importierte Bibeltexte (nur private Nutzung) verschickt dieses Programm nicht; Texte, die du in eigenen Dokumenten zitierst, prüfst du selbst."),
        L("Nutze die Funktion nicht für rechtswidrige, beleidigende oder belästigende Inhalte. Für das, was du sendest, bist du verantwortlich; was du empfängst, ist ungeprüft."),
        L("Wenn du minderjährig bist, nutze die Funktion nur mit Einverständnis deiner Erziehungsberechtigten."),
        L("Das Programm wird, wie in der MIT-Lizenz beschrieben, ohne Gewähr bereitgestellt. Die Entwickler haften im gesetzlich zulässigen Umfang nicht für Schäden aus der Nutzung dieser Funktion; gesetzlich zwingende Haftung bleibt unberührt."),
        L("Du kannst die Verbindung jederzeit trennen und diese Zustimmung hier wieder zurücknehmen."),
    ];

    void BuildCollabConsent()
    {
        CollabHero(L("Mit einer anderen Person direkt verbunden studieren: Chat, Verse und Dokumente teilen, die Bibelstelle mitlesen. Verschlüsselt, ohne Konto und kostenlos."));
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(new TextBlock { Text = L("Bevor du zusammen studierst"), FontWeight = FontWeight.SemiBold, FontSize = 16 });
        stack.Children.Add(new TextBlock { Text = L("Diese Funktion verbindet dein Programm mit dem Programm einer anderen Person. Bitte lies und bestätige:"), TextWrapping = TextWrapping.Wrap, Classes = { "caption" } });
        for (var i = 0; i < ConsentPoints.Length; i++)
        {
            // the number on a small round badge, the text beside it
            var number = new TextBlock { Text = (i + 1).ToString(), FontSize = 11.5, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            number.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("BsAccent"));
            var badge = new Border { Width = 22, Height = 22, CornerRadius = new(11), Child = number, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 0, 10, 0) };
            badge.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsAccentSoft"));
            var row = new DockPanel { Children = { badge, new TextBlock { Text = ConsentPoints[i], TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 19 } } };
            DockPanel.SetDock(badge, Dock.Left);
            stack.Children.Add(row);
        }
        var agree = new CheckBox { Content = L("Ich habe das gelesen und stimme zu."), Margin = new(0, 4, 0, 0) };
        var go = new Button { Content = L("Zustimmen und fortfahren"), Classes = { "primary" }, IsEnabled = false, Margin = new(0, 0, 8, 0) };
        var no = new Button { Content = L("Nicht zustimmen") };
        var info = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        agree.IsCheckedChanged += (_, _) => go.IsEnabled = agree.IsChecked == true;
        go.Click += (_, _) =>
        {
            _settings.CollabConsent = $"{CollabConsentVersion}|{DateTime.Now:yyyy-MM-dd}";
            SaveSettings();
            BuildCollabUi();
        };
        no.Click += (_, _) => info.Text = L("Ohne Zustimmung bleibt die Funktion aus. Alles andere im Programm funktioniert wie gewohnt.");
        stack.Children.Add(agree);
        stack.Children.Add(new WrapPanel { Children = { go, no } });
        stack.Children.Add(info);
        CollabPanel.Children.Add(new Border { Classes = { "section" }, Padding = new(16, 14), Margin = new(0, 6, 0, 0), Child = stack });
    }

    /// <summary>Withdraws the agreement and ends a running connection.</summary>
    void RevokeCollabConsent()
    {
        DisconnectAll();
        StopNet();
        _settings.CollabConsent = "";
        SaveSettings();
        BuildCollabUi();
    }
}
