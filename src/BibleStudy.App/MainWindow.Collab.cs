using System.Security.Cryptography;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using BibleStudy.Core.Collab;
using BibleStudy.Core.Models;
using BibleStudy.Core.Storage;
using Avalonia.Input.Platform;

namespace BibleStudy.App;

/// <summary>
/// Studying together: direct encrypted connections to other people (no server, no account, no cost), in the same network by name, across
/// networks with a short room code through a relay that only passes on sealed messages. Several people form a group: each program passes on what it gets (see <see cref="CollabGroup"/>).
/// Only what a person sends on purpose arrives: their place in the Bible (if they switch that on), chat lines, verses, highlights, documents.
/// Everything received is treated as untrusted text: nothing is run, saved or opened without a click (following the place is opt-in).
/// </summary>
public partial class MainWindow
{
    const int CollabTab = 23;
    const int MaxSharedBody = 200_000;
    const int MaxSentBody = 60_000;
    static readonly string[] PeopleInks = ["#8E4EC6", "#0090FF", "#E54666", "#12A594", "#F76B15", "#3E63DD", "#D6409F", "#978365"];

    /// <summary>Someone else in the group, with what is known of them right now.</summary>
    sealed class CollabPerson
    {
        public string Id = "", Name = "";
        public Color Ink;
        public ICollabLink? Via;
        public bool Greeted, Leads;
        public (string Book, int Chapter, int? Verse)? Place;
        public (string Book, int Chapter, int[] Verses, string Words)? Sel;
        public (string Book, int Chapter, int Verse, double X, double Y)? Ptr;
        public (string Book, int Chapter, int Verse)? Reading;
        public (string Book, int Chapter, List<(int Verse, int End, string Color)> Items)? Marks;
        public Control? Pointer;
        public TextBlock? PointerName;
        /// <summary>Short checks of the friend secrets this person keeps (from their hello); null from an older version that does not send them.</summary>
        public HashSet<string>? FriendChecks;
    }

    CollabGroup? _group;
    readonly Dictionary<string, (ICollabLink Link, string Name, string Raw)> _latestPictures = [];
    RelayLink? _pendingCode;       // the room across networks while waiting for the other person
    readonly Dictionary<string, CollabPerson> _people = [];
    CollabPerson? _from;           // who wrote the message being handled
    int _inkNext;
    readonly Dictionary<string, Color> _inkOf = [];
    string _peopleChapter = "";
    int _followDepth;
    bool _collabSuppress;          // true while the app itself jumps to another person's place, so that it does not echo back
    bool _follow;
    readonly StackPanel _collabLog = new() { Spacing = 6 };
    readonly StackPanel _peopleBox = new() { Spacing = 6 };

    bool CollabOpen => _group?.Any == true;
    string PeerWho => _from?.Name is { Length: > 0 } n ? n : L("Die andere Person");
    string PeopleNames => string.Join(", ", _people.Values.Select(p => p.Name.Length > 0 ? p.Name : "?"));

    static void OnUi(Action a) => Dispatcher.UIThread.Post(a);

    void BuildCollabUi()
    {
        CollabPanel.Children.Clear();
        if (!CollabConsented) BuildCollabConsent();
        else if (CollabOpen) BuildCollabConnected();
        else BuildCollabStart();
        if (CollabConsented)
        {
            var revoke = new Button { Classes = { "link" }, Content = L("Zustimmung zurücknehmen"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 10, 0, 0), Opacity = 0.8 };
            revoke.Click += (_, _) => RevokeCollabConsent();
            CollabPanel.Children.Add(revoke);
        }
        Stagger(CollabPanel.Children.OfType<Control>(), 35);
    }

    /// <summary>The head of the panel: what it is, in one sentence, and the three promises it keeps.</summary>
    void CollabHero(string subtitle)
    {
        // "ohne Konto und kostenlos" says the line below the title once; the lock sits beside the title
        CollabPanel.Children.Add(PanelHero(L("Zusammen studieren"), subtitle, IcoUsers, FeatureChips((IcoShield, L("Verschlüsselt")))));
    }

    /// <summary>The group with the lasting id of this person (made once).</summary>
    CollabGroup Group()
    {
        if (_settings.CollabId.Length == 0) { _settings.CollabId = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)); SaveSettings(); }
        if (_group is null)
        {
            _group = new CollabGroup(_settings.CollabId);
            _group.Message += (link, fid, fn, raw) =>
            {
                // the video stream goes straight to the person's decoder: each picture builds on the one before, none may be left out
                if (raw.StartsWith("{\"t\":\"vc\"", StringComparison.Ordinal)) { OnVideoUnit(link, fid, fn, raw); return; }
                if (raw.StartsWith("{\"t\":\"vs\"", StringComparison.Ordinal)) { OnScreenUnit(link, fid, fn, raw); return; }
                // camera pictures: only the newest of each person waits for the screen, so a slow moment never builds up a delay
                if (raw.StartsWith("{\"t\":\"vf\"", StringComparison.Ordinal))
                {
                    bool post;
                    lock (_latestPictures) { post = _latestPictures.Count == 0; _latestPictures[fid] = (link, fn, raw); }
                    if (post) OnUi(() =>
                    {
                        List<(ICollabLink, string, string, string)> all;
                        lock (_latestPictures) { all = _latestPictures.Select(x => (x.Value.Link, x.Key, x.Value.Name, x.Value.Raw)).ToList(); _latestPictures.Clear(); }
                        foreach (var (l, f, n, r) in all) OnGroupMessage(l, f, n, r);
                    });
                    return;
                }
                OnUi(() => OnGroupMessage(link, fid, fn, raw));
            };
        }
        _group.MyName = _settings.CollabName;
        return _group;
    }

    // ---- before the connection ------------------------------------------------------------------------------------------

    void BuildCollabStart()
    {
        CollabHero(L("Studiere die Bibel mit einer anderen Person, von Programm zu Programm, ohne Konto und kostenlos."));

        // the name first: the others see it
        var name = new TextBox { PlaceholderText = L("Dein Name (wird der anderen Person gezeigt)"), Text = _settings.CollabName, MaxLength = 40 };
        TreeSafe.OnLeave(name, () => { _settings.CollabName = (name.Text ?? "").Trim(); SaveSettings(); EnsureNet(); });
        CollabPanel.Children.Add(new StackPanel
        {
            Spacing = 6, Margin = new(0, 6, 0, 0),
            Children = { new TextBlock { Text = L("DEIN NAME"), Classes = { "eyebrow" } }, name },
        });

        // the way that works everywhere comes first: both programs meet at a small relay server, which passes on only sealed messages.
        // Two large buttons, as the two things one comes here for.
        var area = new StackPanel { Spacing = 8 };
        Button Big(string label, string sub, string icon, bool primary)
        {
            var glyph = new Icon { Data = Geo(icon), IconSize = 24, HorizontalAlignment = HorizontalAlignment.Left };
            var b = new Button
            {
                Classes = { "actiontile" }, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new(14, 14, 12, 12),
                Content = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        glyph,
                        new TextBlock { Text = label, FontSize = 14.5, FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = sub, FontSize = 11.5, Opacity = 0.8, TextWrapping = TextWrapping.Wrap },
                    },
                },
            };
            if (primary) b.Classes.Add("primarytile");
            Avalonia.Automation.AutomationProperties.SetName(b, label);
            return b;
        }
        var host = Big(L("Raum erstellen"), L("Du bekommst einen Code zum Weitergeben."), IcoPlus, true);
        var join = Big(L("Raum beitreten"), L("Du hast einen Code bekommen."), IcoEnter, false);
        host.Click += async (_, _) => { if (CollabNameOk(name)) await HostRoomAsync(area); };
        join.Click += (_, _) => { if (CollabNameOk(name)) JoinRoomFlow(area); };
        CollabPanel.Children.Add(new StackPanel
        {
            Spacing = 4, Margin = new(0, 10, 0, 0),
            Children =
            {
                new TextBlock { Text = L("ÜBER DAS INTERNET"), Classes = { "eyebrow" } },
                new Border { Margin = new(0, 2, -6, 0), Child = new Avalonia.Controls.Primitives.UniformGrid { Columns = 2, Children = { host, join } } },
                new TextBlock { Text = L("Eine Person erstellt einen Raum und schickt den anderen den kurzen Raum-Code, zum Beispiel per Messenger. Die anderen tippen ihn ein, fertig. Das klappt von überall, auch wenn ihr in verschiedenen Netzwerken seid. Bis zu fünf Personen passen in einen Raum."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                area,
            },
        });

        // the same network: friends and people nearby (open when there are friends: then it is the quickest way)
        var net = Section(L("Im selben Netzwerk"), IcoWifi, BuildNetCard(bare: true), open: _settings.CollabFriends.Count > 0, key: "collab-net");
        CollabPanel.Children.Add(net.Root);

        // how it works and what is shared: all of it is still here, folded away
        var how = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = L("Du brauchst nichts zu installieren oder einzurichten, auch kein ZeroTier: Raum erstellen, Code schicken, fertig."), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = L("Was geteilt wird"), FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = L("Nur, was du hier ausdrücklich sendest: Chat, einzelne Verse und Kopien von Dokumenten, auf Wunsch deine aktuelle Bibelstelle. Dein Vault bleibt bei dir. Im selben Netzwerk sieht die andere Person deine Internetadresse. Verbinde dich nur mit Menschen, denen du vertraust."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = L("Die Verbindung läuft über einen kleinen Vermittler-Server im Internet. Er reicht nur verschlüsselte Nachrichten weiter: Der Schlüssel entsteht aus dem Raum-Code auf euren Geräten, der Server kann nichts lesen und sieht den Code nicht. Ein Konto braucht ihr nicht."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = L("Nur für den seltenen Notfall: Der Vermittler ist kostenlos und hat ein Tageslimit. Ist es einmal aufgebraucht, verbindet euch bis zum nächsten Tag im selben Netzwerk (unten), an verschiedenen Orten über ein gemeinsames ZeroTier-Netzwerk (siehe Handbuch). Sonst braucht ihr ZeroTier nicht."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                BuildServerBox(),
            },
        };
        CollabPanel.Children.Add(Section(L("So funktioniert es"), IcoShield, how, open: false, key: "collab-how").Root);
    }

    /// <summary>The relay server the program uses unless the person chose an own one (see relay/ in the repository).</summary>
    const string DefaultCollabServer = "wss://biblestudy-relay.troflineblack.workers.dev";

    string CollabServer => _settings.CollabServer.Trim() is { Length: > 0 } own ? own : DefaultCollabServer;

    /// <summary>An own relay server instead of the built-in one. Collapsed, because almost nobody needs it.</summary>
    Control BuildServerBox()
    {
        var url = new TextBox { PlaceholderText = DefaultCollabServer, Text = _settings.CollabServer, MaxLength = 200 };
        TreeSafe.OnLeave(url, () => { _settings.CollabServer = (url.Text ?? "").Trim(); SaveSettings(); AttachNet(); });
        return new Expander
        {
            Header = L("Eigener Vermittler-Server (optional)"), Margin = new(0, 8, 0, 0), IsExpanded = _settings.CollabServer.Length > 0,
            Content = new StackPanel
            {
                Spacing = 6, Margin = new(0, 6, 0, 0),
                Children =
                {
                    new TextBlock { Text = L("Leer lassen, dann wird der eingebaute benutzt. Wer einen eigenen betreiben möchte, findet ihn im Quelltext unter „relay“. Beide Seiten müssen denselben Server eintragen."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                    url,
                },
            },
        };
    }

    bool CollabNameOk(TextBox box)
    {
        _settings.CollabName = (box.Text ?? "").Trim(); SaveSettings();
        if (_settings.CollabName.Length > 0) return true;
        box.Focus();
        StatusText.Text = L("Bitte gib zuerst deinen Namen ein.");
        return false;
    }

    RelayLink NewRoom(string? code)
    {
        _pendingCode?.Dispose();
        var room = code is null ? RelayLink.Create(CollabServer) : RelayLink.Join(CollabServer, code);
        _pendingCode = room;
        Wire(room);
        return room;
    }

    /// <summary>Adds a connection to the group once it stands (codes or same network alike); more people can join the same way.</summary>
    void Wire(ICollabLink link)
    {
        var wasOpen = false;
        link.Connected += () => OnUi(() =>
        {
            if (link is RelayLink && _pendingCode != link) return;
            if (_pendingCode == link) _pendingCode = null;
            wasOpen = true;
            var first = !CollabOpen;
            Group().Add(link);
            InitCollabLive();
            if (first) ResetCollabLive();
            SendHello();
            BuildCollabUi();
        });
        // someone more came into the room: they learn who is here and what is shared (the others answer their hello the same way)
        if (link is RelayLink room) room.PeerJoined += () => OnUi(() => { if (_group?.Links.Contains(link) == true) { SendHello(); ShowPeople(); } });
        // Only a connection that really stood ends anything: a room that closes while still waiting is handled by the waiting page itself.
        link.Closed += _ => OnUi(() =>
        {
            if (!wasOpen) return;
            wasOpen = false;
            _group?.Remove(link);
            var gone = _people.Values.Where(p => p.Via == link).ToList();
            foreach (var p in gone) RemovePerson(p);
            AddCollabLog(gone.Count > 0 ? L("{0} hat die Verbindung beendet.", string.Join(", ", gone.Select(p => p.Name))) : L("Die Verbindung wurde beendet."), system: true);
            if (!CollabOpen) { _follow = false; _incoming.Clear(); ResetCollabLive(); }
            if (CollabPanel.Children.Count > 0) BuildCollabUi();
        });
    }

    /// <summary>Leaves the group: says goodbye and closes every connection.</summary>
    void DisconnectAll()
    {
        if (CollabOpen) Group().Send(new { t = "bye" });
        foreach (var l in _group?.Links ?? []) { _group!.Remove(l); l.Dispose(); }
        _pendingCode?.Dispose(); _pendingCode = null;
        foreach (var p in _people.Values.ToList()) RemovePerson(p);
        _follow = false; _incoming.Clear(); _iLead = false; _leaderId = null;
        StopMedia();
        ResetCollabLive();
    }

    void RemovePerson(CollabPerson p)
    {
        _people.Remove(p.Id);
        ForgetFriendRequests(p.Id); DropIncomingFrom(p.Id);
        if (p.Pointer is not null) _peerLayer?.Children.Remove(p.Pointer);
        RemoveTile(p.Id); RemoveTile(ScreenTile(p.Id)); _mixer.Clear(p.Id);
        if (_leaderId == p.Id) _leaderId = null;
        ShowPeople(); RenderPeerLayer(); UpdateLeaderBar();
    }

    /// <summary>Tells the group who this is, and what is shared right now (questions, notepad, leading, place, chosen verses).</summary>
    void SendHello()
    {
        Group().Send(new { t = "hello", name = _settings.CollabName, up = RoomUpSeconds, fr = MyFriendChecks() });
        _sentSel = ""; _sentMarks = "";
        CollabSendLocation(_selected);
        CollabSendSelection();
        CollabSendChapterMarks();
        SendSharedState();
    }

    // ---- connected ------------------------------------------------------------------------------------------------------

    void BuildCollabConnected()
    {
        // the state of the connection: who is here (their faces), leave, the room code to pass on
        var status = new TextBlock { Text = _people.Count > 0 ? L("Verbunden mit {0}", PeopleNames) : L("Verbunden"), FontSize = 15.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var sealedChip = FeatureChips((IcoShield, L("Verschlüsselt")));
        ToolTip.SetTip(sealedChip, L("Ende-zu-Ende-verschlüsselt: Was ihr sendet, könnt nur ihr lesen. Kein Server kann mitlesen oder etwas davon speichern."));
        var texts = new StackPanel { Spacing = 6, Margin = new(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Children = { status, sealedChip } };
        var leave = new Button
        {
            Classes = { "leavepill" }, VerticalAlignment = VerticalAlignment.Top,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon { Data = LeaveShape, IconSize = 14, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = L("Trennen"), VerticalAlignment = VerticalAlignment.Center } } },
        };
        Avalonia.Automation.AutomationProperties.SetName(leave, L("Trennen"));
        leave.Click += (_, _) => { DisconnectAll(); BuildCollabUi(); };
        var top = new Grid { ColumnDefinitions = new("Auto,*,Auto") };
        var faces = FaceStack();
        faces.VerticalAlignment = VerticalAlignment.Top;
        faces.Margin = new(0, 2, 0, 0);
        top.Children.Add(faces);
        Grid.SetColumn(texts, 1); top.Children.Add(texts);
        Grid.SetColumn(leave, 2); top.Children.Add(leave);
        var head = new StackPanel { Spacing = 12, Children = { top } };
        if (_group?.Links.OfType<RelayLink>().FirstOrDefault() is { } room)
        {
            // the code as a ticket: large letters to read out, a capsule to copy it
            var code = new TextBlock { Text = room.Code, FontSize = 24, FontWeight = FontWeight.Bold, LetterSpacing = 3, FontFamily = new FontFamily("Consolas, Menlo, monospace"), VerticalAlignment = VerticalAlignment.Center };
            var copy = SoftPill(Geo(IcoCopy), L("Kopieren"));
            copy.VerticalAlignment = VerticalAlignment.Center;
            ToolTip.SetTip(copy, L("Code kopieren"));
            copy.Click += async (_, _) => { if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) { await clipboard.SetTextAsync(room.Code); SetPill(copy, CheckShape, L("Kopiert ✓").TrimEnd(' ', '✓'), true); } };
            var codeTexts = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = L("RAUM-CODE"), Classes = { "eyebrow" } }, code } };
            var ticket = new Grid { ColumnDefinitions = new("*,Auto") };
            ticket.Children.Add(codeTexts);
            Grid.SetColumn(copy, 1); ticket.Children.Add(copy);
            var codeBox = new Border { Padding = new(14, 10, 12, 10), CornerRadius = new(12), Child = ticket };
            codeBox.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
            head.Children.Add(new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    codeBox,
                    new TextBlock { Text = L("Mit diesem Code können bis zu {0} Personen in den Raum kommen.", RelayLink.MaxPeople), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                },
            });
        }
        CollabPanel.Children.Add(new Border { Classes = { "section" }, Padding = new(14, 14), Child = head });

        // the people in the room
        Detach(_peopleBox);
        _peopleBox.Spacing = 8;
        CollabPanel.Children.Add(Section(L("Personen"), IcoUsers, _peopleBox, key: "collab-people").Root);
        ShowPeople();

        // leading and following, as switches
        Detach(_leaderBar); Detach(_tourBar);
        var switches = Grouped(
            SwitchRow(IcoCrown, L("Ich leite"), L("Wer leitet, gibt die Stelle vor: Die anderen springen automatisch mit, bis sie selbst blättern."), _iLead, on => SetLeading(on)),
            SwitchRow(IcoFollow, L("Den anderen folgen"), L("Dein Lesefenster springt mit, wenn jemand anderes die Stelle wechselt."), _follow, async on => { _follow = on; if (_follow && _people.Values.FirstOrDefault(p => p.Place is not null)?.Place is { } p) await FollowAsync(p); }),
            SwitchRow(IcoPin, L("Meine Bibelstelle mitsenden"), L("Die andere Person sieht, welches Kapitel du gerade liest."), _settings.CollabSendLocation, on => { _settings.CollabSendLocation = on; SaveSettings(); if (on) CollabSendLocation(_selected); }),
            SwitchRow(IcoPointer, L("Meinen Mauszeiger zeigen"), L("Liest ihr dasselbe Kapitel, sieht die andere Person deinen Mauszeiger und die Verse, die du anklickst."), _settings.CollabSendPointer, on => { _settings.CollabSendPointer = on; SaveSettings(); if (!on) SendPointer(0, 0, 0); }));
        CollabPanel.Children.Add(switches);
        CollabPanel.Children.Add(_leaderBar);
        CollabPanel.Children.Add(_tourBar);
        UpdateLeaderBar();

        // sharing: round buttons, the menus open at the button
        Button? Tile(string label, string icon, string? tip, Action<Button> act)
        {
            Button b = null!;
            b = ActionTile(label, icon, () => act(b), tip: tip);
            return b;
        }
        var tiles = new List<Button?>
        {
            Tile(L("Vers"), IcoBook, L("Diesen Vers teilen"), _ => ShareSelectedVerse()),
            Tile(L("Hierher"), IcoArrow, L("Die andere Person bekommt einen Hinweis mit einem Knopf zu deiner Stelle."), _ => CollabCallOver()),
            Tile(L("Reagieren"), IcoSmile, L("Eine kurze Reaktion auf den gewählten Vers, ohne zu schreiben."), b => ShowVerseReactMenu(b)),
            Tile(L("Markierungen"), IcoMark, L("Markierungen teilen ▾"), b => ShowShareMarksMenu(b)),
            Tile(L("Notizen"), IcoNote, L("Notizen teilen ▾"), b => ShowShareNotesMenu(b)),
            Tile(L("Lesepfad"), IcoPath, L("Die anderen bekommen eine Anfrage und können den Lesepfad annehmen; er kommt dann als neuer Pfad dazu."), b => ShowSendPathsMenu(b)),
            Tile(L("Dokument"), IcoDoc, L("Dokument teilen ▾"), b => ShowShareDocMenu(b)),
            Tile(L("Datei"), IcoFile, L("Eine Datei von deinem Gerät (z. B. ein Word-Dokument), bis {0}. Die anderen können sie annehmen und speichern oder ablehnen.", SizeText(MaxSentFile)), async _ => await PickAndSendFileAsync()),
            Tile(L("Vault"), IcoVault, L("Sendet eine Kopie des ganzen Vaults. Die andere Person kann ihn als Gast ansehen oder als neuen Vault speichern."), b => ShowSendVaultMenu(b)),
            Tile(L("Übersetzung"), IcoLanguages, L("Sendet die Übersetzung, die du gerade liest, als .txt mit allem, was dazugehört. Die andere Person übernimmt sie mit einem Klick. Sende nur Übersetzungen, die du weitergeben darfst."), async b => { b.IsEnabled = false; try { await SendTranslationAsync(); } finally { b.IsEnabled = true; } }),
        };
        CollabPanel.Children.Add(Section(L("Teilen"), IcoSend, new Border { Margin = new(0, 2, -6, 0), Child = ActionRow(tiles.OfType<Button>(), 4) }, key: "collab-share").Root);

        // the chat, then speaking and the camera, the questions and the notepad
        CollabPanel.Children.Add(Section(L("Chat"), IcoChat, ChatTile(), key: "collab-chat").Root);
        CollabPanel.Children.Add(BuildMediaBox());
        CollabPanel.Children.Add(BuildQuestionsBox());
        CollabPanel.Children.Add(BuildPadBox());
        CollabPanel.Children.Add(Section(L("Weitere Person dazuholen"), IcoPlus, BuildNetCard(bare: true), open: false, key: "collab-more").Root);
        CollabPanel.Children.Add(Grouped(DisclosureRow(L("Treffen als Dokument speichern"), L("Chat, geteilte Verse, Fragen und Notizblatt kommen als ein Dokument in deinen Vault."), IcoSave, SaveMeetingAsDocument)));
    }

    /// <summary>One line per person: color, name, where they read, whether they lead or read aloud, their highlights in your chapter.</summary>
    void ShowPeople()
    {
        _peopleBox.Children.Clear();
        foreach (var p in _people.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var person = p;
            var line = new List<string>();
            if (p.Place is { } at) line.Add(L("liest {0}", $"{BookName(at.Book)} {at.Chapter}" + (at.Verse is int pv ? "," + pv : "")));
            if (p.Leads) line.Add(L("leitet"));
            if (SameTextAs(p)) line.Add(L("gleicher Bibeltext"));
            if (p.Reading is { } r) line.Add(L("liest gerade vor: {0}", $"{BookName(r.Book)} {Loc.Place(r.Chapter, r.Verse)}"));
            if (p.Sel is { Words.Length: > 0 } s) line.Add($"»{Shorten(s.Words, 60)}«");
            // a card per person: face, name with small labels, where they read; actions as capsules, the volume as a quiet slider
            var name = new WrapPanel { ItemSpacing = 6, LineSpacing = 4, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new TextBlock { Text = p.Name.Length > 0 ? p.Name : "?", FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            name.Children.Add(SpeakerMark(p.Id, p.Ink));
            if (p.Leads) name.Children.Add(Tag(IcoCrown, L("leitet")));
            line.Remove(L("leitet"));
            var texts = new StackPanel { Spacing = 2, Margin = new(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { name } };
            if (line.Count > 0) texts.Children.Add(new TextBlock { Text = string.Join(" · ", line), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
            var headRow = new DockPanel();
            var face = Face(p.Name, p.Ink, 36);
            face.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(face, Dock.Left);
            headRow.Children.Add(face);
            headRow.Children.Add(texts);
            var row = new StackPanel { Spacing = 8, Children = { headRow } };
            var buttons = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
            if (p.Place is { } place)
            {
                var go = SoftPill(Geo(IcoArrow), L("Hingehen"));
                go.Click += async (_, _) => await FollowAsync(person.Reading is { } rr ? (rr.Book, rr.Chapter, rr.Verse) : place);
                buttons.Children.Add(go);
            }
            if (p.Marks is { } mk && mk.Book == _curBook && mk.Chapter == _curChapter && mk.Items.Count > 0)
            {
                var take = SoftPill(Geo(IcoMark), L("Markierungen übernehmen ({0})", mk.Items.Count));
                ToolTip.SetTip(take, L("Die Markierungen dieser Person in diesem Kapitel kommen zu deinen (nur neue)."));
                take.Click += (_, _) => { TakeLiveMarks(person); take.IsEnabled = false; SetPill(take, CheckShape, L("Übernommen ✓").TrimEnd(' ', '✓'), false); };
                buttons.Children.Add(take);
            }
            // a friend only counts when both keep the same secret: someone who was removed on the other side (or never got the secret) can ask again
            var known = _settings.CollabFriends.FirstOrDefault(f => f.Id == p.Id && f.Token.Length > 0);
            var mutual = known is not null && (p.FriendChecks is null || p.FriendChecks.Contains(FriendCheck(known.Token)));
            if (mutual)
            {
                var badge = Tag(IcoStar, L("Freund ✓").TrimEnd(' ', '✓'));
                ToolTip.SetTip(badge, L("Ihr seid befreundet: Einer hat angefragt, der andere angenommen."));
                name.Children.Add(badge);
            }
            else if (CanBefriend(p) is { } direct)
            {
                if (_friendAsking.ContainsKey(p.Id))
                {
                    // their request: friends only once this side says yes
                    texts.Children.Add(new TextBlock { Text = L("{0} möchte mit dir befreundet sein.", p.Name), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
                    var yes = SoftPill(Geo(IcoStar), L("Annehmen"));
                    ToolTip.SetTip(yes, L("Beim nächsten Mal genügt ein Tipp zum Verbinden, auf Wunsch ohne Nachfrage."));
                    yes.Click += (_, _) => AnswerFriend(person, true);
                    var no = SoftPill(Geo(IcoClose), L("Ablehnen"));
                    no.Click += (_, _) => AnswerFriend(person, false);
                    buttons.Children.Add(yes); buttons.Children.Add(no);
                }
                else if (_friendAsked.ContainsKey(p.Id))
                {
                    // the own request, until the other side answers
                    name.Children.Add(Tag(IcoStar, L("Anfrage gesendet")));
                    var back = SoftPill(Geo(IcoClose), L("Anfrage zurückziehen"));
                    ToolTip.SetTip(back, L("{0} muss die Anfrage annehmen, erst dann seid ihr Freunde.", p.Name));
                    back.Click += (_, _) => WithdrawFriend(person);
                    buttons.Children.Add(back);
                }
                else
                {
                    var friend = SoftPill(Geo(IcoStar), known is null ? L("Freundschaftsanfrage senden") : L("Freundschaft erneuern"));
                    ToolTip.SetTip(friend, known is null ? L("{0} muss die Anfrage annehmen, erst dann seid ihr Freunde.", p.Name)
                        : L("{0} hat dich nicht (mehr) als Freund. Eine neue Anfrage, und wenn {0} annimmt, seid ihr wieder Freunde.", p.Name));
                    friend.Click += (_, _) => AskFriend(person, direct);
                    buttons.Children.Add(friend);
                }
            }
            else if (known is null && p.Via is RelayLink)
                texts.Children.Add(new TextBlock { Text = L("Eine Freundschaftsanfrage geht nur, solange ihr zu zweit im Raum seid."), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap });
            if (buttons.Children.Count > 0) row.Children.Add(buttons);
            // how loud this person plays here (only a computer plays a call)
            if (!OperatingSystem.IsAndroid()) row.Children.Add(PersonVolume(person));   // (Android does not play the others' voices yet)
            var check = p.Via is NetLink nl && nl.PeerId == p.Id ? nl.CheckCode : p.Via is RelayLink rl ? rl.CheckCode : null;
            if (check is not null)
            {
                var checkText = new TextBlock { Text = L("Prüfzahl: {0}", check), Classes = { "caption" }, FontSize = 11, Opacity = 0.8 };
                row.Children.Add(checkText);
            }
            var card = new Border { Padding = new(12, 12, 12, 10), CornerRadius = new(12), Child = row };
            card.Bind(Border.BackgroundProperty, this.GetResourceObservable("BsSurface"));
            _peopleBox.Children.Add(card);
        }
    }

    void AddCollabLog(string text, bool mine = false, bool system = false)
    {
        var bubble = new Border { Padding = new(10, 6), CornerRadius = new(10), HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left, MaxWidth = 340 };
        bubble.Bind(Border.BackgroundProperty, this.GetResourceObservable(mine ? "BsAccentSoft" : "BsSurface2"));
        bubble.Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Classes = { system ? "caption" : "" } };
        AddCollabItem(bubble, toEnd: mine);
        if (!system) _meeting.Add((DateTime.Now, mine ? _settings.CollabName : "", text));
    }

    // ---- sending ----------------------------------------------------------------------------------------------------------

    /// <summary>To everyone in the group; returns the id of the message.</summary>
    string CollabSend(object message)
    {
        if (!CollabOpen) return "";
        try { return Group().Send(message); } catch { return ""; /* a connection reports its end itself */ }
    }

    void CollabSendLocation(int? verse)
    {
        if (!CollabOpen || _collabSuppress || !_settings.CollabSendLocation) return;
        CollabSend(new { t = "nav", book = _curBook, chapter = _curChapter, verse });
    }

    Control CodeBox(string code)
    {
        var box = new TextBox { Text = code, IsReadOnly = true, FontSize = 26, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 200, HorizontalContentAlignment = HorizontalAlignment.Center };
        var copy = new Button { Content = L("Code kopieren"), HorizontalAlignment = HorizontalAlignment.Left };
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard) { await clipboard.SetTextAsync(code); copy.Content = L("Kopiert ✓"); }
        };
        return new StackPanel { Spacing = 6, Children = { box, copy, RoomCodeEncryptionNote() } };
    }

    async Task HostRoomAsync(StackPanel area)
    {
        area.Children.Clear();
        var status = new TextBlock { Text = L("Raum wird erstellt …"), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        area.Children.Add(status);
        RelayLink room;
        try { room = NewRoom(null); await room.StartAsync(); }
        catch (Exception ex) { status.Text = RoomFailed(ex); return; }
        area.Children.Clear();
        area.Children.Add(new TextBlock { Text = L("Schicke diesen Raum-Code den anderen:"), FontWeight = FontWeight.SemiBold });
        area.Children.Add(CodeBox(room.Code));
        var info = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        area.Children.Add(info);
        var cancel = new Button { Content = L("Abbrechen"), Classes = { "tool" }, Width = double.NaN, Padding = new(10, 0), HorizontalAlignment = HorizontalAlignment.Left };
        cancel.Click += (_, _) => { if (_pendingCode == room) { _pendingCode = null; room.Dispose(); } area.Children.Clear(); };
        area.Children.Add(cancel);
        await WaitRoomAsync(room, info, TimeSpan.FromMinutes(30));
    }

    void JoinRoomFlow(StackPanel area)
    {
        area.Children.Clear();
        area.Children.Add(new TextBlock { Text = L("Gib den Raum-Code ein, den du bekommen hast:"), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        var code = new TextBox { PlaceholderText = "ABCD-EFGH", MaxLength = 20, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 200 };
        var formatting = false;
        code.TextChanged += (_, _) =>   // upper case and the dash come by themselves
        {
            if (formatting) return;
            var caret = code.CaretIndex;
            var text = RelayLink.Typing(code.Text, ref caret);
            if (text == (code.Text ?? "")) return;
            formatting = true;
            code.Text = text; code.CaretIndex = caret;
            formatting = false;
        };
        var go = new Button { Content = L("Beitreten"), Classes = { "primary" }, HorizontalAlignment = HorizontalAlignment.Left };
        var info = new TextBlock { Classes = { "caption" }, TextWrapping = TextWrapping.Wrap };
        async Task Join()
        {
            if (RelayLink.Normalize(code.Text) is null) { info.Text = L("Dieser Code passt nicht. Ein Raum-Code hat 8 Zeichen, zum Beispiel K7F2-QXM9."); return; }
            go.IsEnabled = false; info.Text = L("Verbinde …");
            try
            {
                var room = NewRoom(code.Text);
                await room.StartAsync();
                await WaitRoomAsync(room, info, TimeSpan.FromMinutes(2));
            }
            catch (Exception ex) { info.Text = RoomFailed(ex); }
            go.IsEnabled = true;
        }
        go.Click += async (_, _) => await Join();
        code.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await Join(); };
        area.Children.Add(code); area.Children.Add(go); area.Children.Add(info); area.Children.Add(RoomCodeEncryptionNote());
    }

    string RoomFailed(Exception ex) =>
        L("Der Vermittler-Server ist gerade nicht erreichbar. Prüfe die Internetverbindung und versuche es gleich noch einmal.")
        + "\n" + L("Klappt es auch dann nicht, ist vielleicht das Tageslimit des kostenlosen Vermittlers aufgebraucht. Dann verbindet euch bis morgen im selben Netzwerk, an verschiedenen Orten über ein gemeinsames ZeroTier-Netzwerk (siehe Handbuch).")
        + "\n" + L("Technische Angaben: {0}", NetError.Describe(ex));

    /// <summary>Waits until the other person is in the room and the key is agreed, and says what happens meanwhile.</summary>
    async Task WaitRoomAsync(RelayLink room, TextBlock info, TimeSpan wait)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!room.IsOpen && clock.Elapsed < wait && room.Status != "closed")
        {
            if (_pendingCode != room) return;
            info.Text = room.Status switch
            {
                "waiting" => L("Warte auf die anderen … ({0})", $"{(int)clock.Elapsed.TotalMinutes}:{clock.Elapsed.Seconds:00}"),
                "keys" => L("Jemand ist da. Verschlüsselung wird vereinbart …"),
                _ => L("Verbinde …"),
            };
            await Task.Delay(500);
        }
        if (room.IsOpen || _pendingCode != room) return;
        info.Text = room.CloseReason switch
        {
            "full" => L("In diesem Raum sind schon fünf Personen. Lass dir einen neuen Raum-Code geben."),
            "wrong code" => L("Die Verschlüsselung passte nicht zusammen. Prüft den Raum-Code und versucht es mit einem neuen Raum."),
            _ => L("Es ist niemand gekommen. Prüft den Raum-Code (beide müssen ihn gleichzeitig offen haben) und versucht es noch einmal."),
        };
        if (_pendingCode == room) { _pendingCode = null; room.Dispose(); }
    }

    void ShareSelectedVerse()
    {
        if (_selected is not int v) { StatusText.Text = L("Erst einen Vers anklicken."); return; }
        var r = new VerseRef(_curBook, _curChapter, v);
        var translation = (TranslationBox.SelectedItem as TranslationInfo)?.ShortName ?? "";
        // text of a privately imported translation (private use only) is never sent: only the place, the other person reads it in their own Bible
        var isPrivate = TranslationBox.SelectedItem is TranslationInfo { Id: var tid } && (BibleStudy.Core.Import.LocalBibleStore.Owns(tid) || BibleStudy.Core.Plugins.PluginBibleProvider.Owns(tid));
        var mid = CollabSend(new { t = "verse", book = r.Book, chapter = r.Chapter, verse = r.Verse, text = isPrivate ? "" : VerseTextOf(v).Trim(), translation = isPrivate ? "" : translation });
        KeepChat(new() { Kind = "verse", Mid = mid, Mine = true, Who = _settings.CollabName, Text = VerseTextOf(v).Trim(), Book = r.Book, Chapter = r.Chapter, Verse = r.Verse, Translation = translation });
        AddCollabLog(L("Du hast {0} geteilt.", Label(r)), mine: true, system: true);
    }

    void ShowShareDocMenu(Control anchor)
    {
        SaveOpenEdits();   // the document as it is on the screen, not as it was saved last
        var menu = new MenuFlyout();
        foreach (var d in _vault.GetDocuments().Where(x => x.Path is null).Take(40))
        {
            var doc = d; var item = new MenuItem { Header = doc.Title };
            item.Click += async (_, _) =>
            {
                // one message of the connection holds at most about 256 KB: a longer document is sent shortened, and the sender is told so
                var shortened = doc.Body.Length > MaxSentBody;
                var sent = DocumentLinks.WithoutNumbers(doc.Body);   // the numbers of the links mean something only in this vault
                await SendDocImagesAsync(shortened ? sent[..Math.Min(sent.Length, MaxSentBody)] : sent);   // its pictures go first, so they are there when the document arrives
                CollabSend(new { t = "doc", title = doc.Title, body = shortened ? sent[..Math.Min(sent.Length, MaxSentBody)] : sent });
                AddCollabLog(L("Du hast das Dokument „{0}“ als Kopie gesendet.", doc.Title) + (shortened ? " " + L("Es war sehr lang und wurde gekürzt gesendet.") : ""), mine: true, system: true);
            };
            menu.Items.Add(item);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = L("Noch keine Dokumente"), IsEnabled = false });
        menu.ShowAt(anchor);
    }


    // ---- receiving (all of it untrusted) ---------------------------------------------------------------------------------

    static string Clip(string? s, int max) => s is null ? "" : s.Length > max ? s[..max] : s;

    void OnGroupMessage(ICollabLink link, string fid, string fn, string raw)
    {
        _from = TouchPerson(link, fid, fn);
        try { HandleCollab(raw); }
        finally { _from = null; }
    }

    /// <summary>The person who wrote (known from now on, with a color of their own), with the name and the way they are reached brought up to date.</summary>
    CollabPerson TouchPerson(ICollabLink link, string fid, string fn)
    {
        if (!_people.TryGetValue(fid, out var p))
        {
            if (!_inkOf.TryGetValue(fid, out var ink)) _inkOf[fid] = ink = Color.Parse(PeopleInks[_inkNext++ % PeopleInks.Length]);   // the same color again after a new connection
            p = new CollabPerson { Id = fid, Name = fn, Ink = ink, Via = link };
            _people[fid] = p;
            ShowPeople();
        }
        if (fn.Length > 0 && p.Name != fn) { p.Name = fn; ShowPeople(); }
        p.Via = link;
        return p;
    }

    void HandleCollab(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string Str(string key, int max) => root.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.String ? Clip(e.GetString(), max) : "";
            int Int(string key) => root.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) ? n : 0;
            var type = Str("t", 12);
            var p = _from!;
            switch (type)
            {
                case "hello":
                    if (Str("name", 40).Trim() is { Length: > 0 } hn) p.Name = hn;
                    TakeRoomUp(Int("up"));
                    if (root.TryGetProperty("fr", out var fr) && fr.ValueKind == JsonValueKind.Array)
                        p.FriendChecks = [.. fr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => Clip(x.GetString(), 16)).Take(MaxFriendChecks)];
                    if (!p.Greeted)
                    {
                        p.Greeted = true;
                        RestoreChat(p);
                        AddCollabLog(L("{0} ist verbunden.", PeerWho), system: true);
                        Notify(L("Zusammen studieren"), L("{0} ist verbunden.", PeerWho), true, stay: TimeSpan.FromSeconds(5));
                        SendHello();   // so the newcomer learns about this person (each one answers once)
                    }
                    if (CollabPanel.Children.Count > 0) BuildCollabUi();
                    break;
                case "bye":
                    AddCollabLog(L("{0} hat die Gruppe verlassen.", PeerWho), system: true);
                    RemovePerson(p);
                    if (CollabPanel.Children.Count > 0) BuildCollabUi();
                    break;
                case "chat":
                    if (Str("text", 2000) is { Length: > 0 } text) { _peerTyping.IsVisible = false; AddChat(PeerWho, text, Str("mid", 32), mine: false, p.Ink); NotifyChat(text); }
                    break;
                case "nav":
                {
                    var book = Str("book", 8); var chapter = Int("chapter");
                    if (_books.All(b => b.Id != book) || chapter < 1 || chapter > 200) break;
                    int? verse = Int("verse") is > 0 and var vv ? vv : null;
                    p.Place = (book, chapter, verse);
                    ShowPeople();
                    if (_follow || (_leaderId == p.Id && _followLeader)) _ = FollowAsync(p.Place.Value);
                    RenderPeerLayer();
                    break;
                }
                case "verse":
                    ShowSharedVerse(Str("book", 8), Int("chapter"), Int("verse"), Str("text", 4000), Str("translation", 20));
                    break;
                case "marks":
                    if (root.TryGetProperty("items", out var markItems)) ShowSharedMarks(Str("book", 8), Int("chapter"), markItems);
                    break;
                case "doc":
                    ShowSharedDocument(Str("title", 200), Str("body", MaxSharedBody));
                    break;
                default:
                    if (!HandleCollabMedia(type, root) && !HandleCollabLive(type, root) && !HandleCollabShare(type, root)) HandleCollabExtras(type, root);
                    break;
            }
        }
        catch { /* a malformed message is ignored */ }
    }

    async Task FollowAsync((string Book, int Chapter, int? Verse) p)
    {
        // the chapter is already open: only the verse comes into view, the text is not loaded again
        if (p.Verse is int open && p.Book == _curBook && p.Chapter == _curChapter && _verseBoxes.ContainsKey(open)) { ScrollToVerse(open); return; }
        // several jumps can overlap (the "lead" and the "nav" of the leader arrive together): the suppression ends only with the last of them
        _followDepth++;
        _collabSuppress = true;
        try { await GoToAsync(p.Book, p.Chapter, p.Verse); }
        finally { if (--_followDepth <= 0) { _followDepth = 0; _collabSuppress = false; } }
        // in the chapter already open the view keeps its place: the verse the other one clicked is brought to the top after that
        if (p.Verse is int v) Avalonia.Threading.Dispatcher.UIThread.Post(() => ScrollToVerse(v), Avalonia.Threading.DispatcherPriority.Background);
    }

    void ShowSharedVerse(string book, int chapter, int verse, string text, string translation)
    {
        if (_books.All(b => b.Id != book) || chapter < 1 || verse < 1) return;
        var who = PeerWho;
        _meeting.Add((DateTime.Now, who, $"{Label(new VerseRef(book, chapter, verse))}: {text}"));
        KeepChat(new() { Kind = "verse", Who = who, Text = text, Book = book, Chapter = chapter, Verse = verse, Translation = translation });
        var r = new VerseRef(book, chapter, verse);
        var go = new Button { Content = L("Hingehen"), Classes = { "tool" }, Width = double.NaN, Padding = new(10, 0) };
        go.Click += async (_, _) => await GoToAsync(book, chapter, verse);
        var keep = new Button { Content = L("Merken"), Classes = { "tool" }, Width = double.NaN, Padding = new(10, 0) };
        keep.Click += (_, _) =>
        {
            _vault.AddMark(Mark.AnyTranslation, r, -1, -1, text, _settings.DefaultColor, L("Geteilt von {0}", who), null, AutoTags(r));
            keep.IsEnabled = false; keep.Content = L("Gemerkt ✓");
            LoadChapterMarks(); Paint(); RefreshCollection();
        };
        var card = Card(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = $"{who} · {Label(r)}{(translation.Length > 0 ? " (" + translation + ")" : "")}", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontFamily = ScriptureFont, IsVisible = text.Length > 0 },
                new ButtonRow { Children = { go, keep } },
            },
        });
        AddCollabItem(card);
    }

    void ShowSharedDocument(string title, string body)
    {
        if (title.Trim().Length == 0) return;
        var save = new Button { Content = L("Als Kopie speichern"), Classes = { "tool" }, Width = double.NaN, Padding = new(10, 0), HorizontalAlignment = HorizontalAlignment.Left };
        save.Click += (_, _) =>
        {
            // always a new document, tagged with its origin; nothing of the existing documents is touched. Its pictures come into the vault with it.
            KeepReceivedImages(body);
            _vault.AddDocument(title.Trim(), DocumentLinks.WithoutNumbers(body), null, false, [L("geteilt")]);
            save.IsEnabled = false; save.Content = L("Gespeichert ✓");
            RefreshDocs();
        };
        var card = Card(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock { Text = L("{0} sendet ein Dokument: „{1}“", PeerWho, title), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = Shorten(PlainPreview(body), 240), Classes = { "caption" }, TextWrapping = TextWrapping.Wrap },
                save,
            },
        });
        AddCollabItem(card);
    }
}

