using BibleStudy.Core.Canvas;
using BibleStudy.Core.Storage;

namespace BibleStudy.Tests;

public class CanvasTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("bs-canvas").FullName;
    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try { Directory.Delete(_dir, true); } catch (IOException) { } }

    VaultStore Vault(string name) => new(Path.Combine(_dir, name + ".db"), name);
    string Copy(VaultStore of, string from, string to)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _ = of;
        var path = Path.Combine(_dir, to + ".db");
        File.Copy(Path.Combine(_dir, from + ".db"), path, true);
        return path;
    }

    static CanvasCard Card(string uid, int x, int y, string text = "", string kind = CanvasKind.Text) => new(uid, kind, x, y, 200, 100, text);

    /// <summary>Two devices that hold the same canvas, and the state both had: what the synchronizing starts from.</summary>
    (VaultStore A, VaultStore B, string Base, string Canvas) TwoDevices(CanvasBoard board)
    {
        var a = Vault("a");
        var canvas = a.AddCanvas("Gnade", board).Uid;
        Copy(a, "a", "b");
        return (a, Vault("b"), Copy(a, "a", "base"), canvas);
    }

    void Sync(VaultStore a, VaultStore b, string state)
    {
        string fromB = Copy(b, "b", "fromB"), fromA = Copy(a, "a", "fromA"), state2 = Path.Combine(_dir, "base2.db");
        File.Copy(state, state2, true);
        a.MergeFrom(fromB, "Sync", state);
        b.MergeFrom(fromA, "Sync", state2);
    }

    static void SameBoard(CanvasBoard x, CanvasBoard y)
    {
        Assert.Equal(x.Cards.Values.OrderBy(c => c.Uid), y.Cards.Values.OrderBy(c => c.Uid));
        Assert.Equal(x.Arrows.Values.OrderBy(c => c.Uid), y.Arrows.Values.OrderBy(c => c.Uid));
    }

    [Fact]
    public void KeepsCardsAndArrows()
    {
        var v = Vault("v");
        var board = CanvasBoard.Of([Card("1", -50, 20, "Gnade"), new("2", CanvasKind.Verse, 300, 0, 260, 140, "Denn aus Gnade", "EPH 2:8-9", "gold", 3)], []).Join("1", "2", "p");
        var canvas = v.AddCanvas(" Gnade ", board);
        Assert.Equal("Gnade", Assert.Single(v.GetCanvases()).Title);
        SameBoard(board, v.GetBoard(canvas.Uid));
        // taken away and brought back by undo
        var less = board.Without(new HashSet<string> { "1" });
        Assert.Empty(less.Arrows);
        v.SaveBoard(canvas.Uid, board, less);
        SameBoard(less, v.GetBoard(canvas.Uid));
        v.SaveBoard(canvas.Uid, less, board);
        SameBoard(board, v.GetBoard(canvas.Uid));
    }

    [Fact]
    public void ADeletedCanvasComesBackWithItsCards()
    {
        var v = Vault("v");
        var c = v.AddCanvas("Bund", CanvasBoard.Empty.With(Card("1", 0, 0, "Noah")));
        v.SetCanvasGone(c.Uid, true);
        Assert.Empty(v.GetCanvases());
        Assert.NotNull(Assert.Single(v.GetCanvases(gone: true)).Gone);
        v.SetCanvasGone(c.Uid, false);
        Assert.Single(v.GetCanvases());
        Assert.Single(v.GetBoard(c.Uid).Cards);
    }

    [Fact]
    public void AnAreaTakesAlongWhatLiesOnIt()
    {
        var b = CanvasBoard.Of([new("area", CanvasKind.Area, 0, 0, 600, 400), Card("in", 50, 50), Card("half", 500, 50), Card("out", 900, 0)], []);
        Assert.Equal(["area", "in"], b.Moving(["area"]).Order());
        Assert.Equal(60, b.Move(b.Moving(["area"]), 10, 0).Cards["in"].X);
        Assert.Equal("area", b.InOrder.First().Uid);
    }

    [Fact]
    public void TwoCardsAreJoinedOnce()
    {
        var b = CanvasBoard.Of([Card("1", 0, 0), Card("2", 300, 0)], []);
        Assert.Same(b, b.Join("1", "1"));
        var joined = b.Join("1", "2");
        Assert.Same(joined, joined.Join("2", "1"));
    }

    [Fact]
    public void ANewCardFindsAFreePlace()
    {
        var b = CanvasBoard.Empty.With(Card("1", 0, 0));
        var (x, y) = b.FreePlace(0, 0, 200, 100);
        Assert.True(y >= 100 || x >= 200 || y <= -100 || x <= -200);
        Assert.Equal((700, 0), b.FreePlace(700, 0, 200, 100));
    }

    [Fact]
    public void ACopyHasItsOwnCards()
    {
        var b = CanvasBoard.Of([Card("1", 0, 0, "a"), Card("2", 300, 0, "b")], []).Join("1", "2");
        var c = b.Copy();
        Assert.Empty(c.Cards.Keys.Intersect(b.Cards.Keys));
        var arrow = Assert.Single(c.Arrows.Values);
        Assert.Equal("a", c.Cards[arrow.From].Text);
    }

    [Fact]
    public void ChangesOfBothDevicesComeTogether()
    {
        var start = CanvasBoard.Of([Card("1", 0, 0, "eins"), Card("2", 300, 0, "zwei"), Card("3", 600, 0, "drei")], []);
        var (a, b, state, canvas) = TwoDevices(start);
        a.SaveBoard(canvas, start, start.With(start.Cards["1"] with { X = 40 }).With(Card("4", 0, 300, "neu auf A")));
        b.SaveBoard(canvas, start, start.Without(new HashSet<string> { "3" }).With(start.Cards["2"] with { Text = "zwei, ergänzt" }).Join("1", "2", "p"));
        Sync(a, b, state);
        var board = a.GetBoard(canvas);
        SameBoard(board, b.GetBoard(canvas));
        Assert.Equal(["1", "2", "4"], board.Cards.Keys.Order());
        Assert.Equal(40, board.Cards["1"].X);
        Assert.Equal("zwei, ergänzt", board.Cards["2"].Text);
        Assert.Single(board.Arrows);
    }

    [Fact]
    public void TheSameCardWrittenOnBothDevicesKeepsBothTexts()
    {
        var start = CanvasBoard.Empty.With(Card("1", 0, 0, "Gnade"));
        var (a, b, state, canvas) = TwoDevices(start);
        a.SaveBoard(canvas, start, start.With(start.Cards["1"] with { Text = "Gnade\nEpheser 2" }));
        b.SaveBoard(canvas, start, start.With(start.Cards["1"] with { Text = "Gnade\nRömer 3", X = 90 }));
        Sync(a, b, state);
        SameBoard(a.GetBoard(canvas), b.GetBoard(canvas));
        var card = a.GetBoard(canvas).Cards["1"];
        Assert.Contains("Epheser 2", card.Text);
        Assert.Contains("Römer 3", card.Text);
        Assert.Equal(90, card.X);   // moved later
    }

    [Fact]
    public void WorkOnACardWinsOverDeletingIt()
    {
        var start = CanvasBoard.Empty.With(Card("1", 0, 0, "Gnade"));
        var (a, b, state, canvas) = TwoDevices(start);
        a.SaveBoard(canvas, start, start.With(start.Cards["1"] with { Text = "Gnade und Wahrheit" }));
        b.SaveBoard(canvas, start, CanvasBoard.Empty);
        Sync(a, b, state);
        Assert.Equal("Gnade und Wahrheit", Assert.Single(a.GetBoard(canvas).Cards.Values).Text);
        SameBoard(a.GetBoard(canvas), b.GetBoard(canvas));
    }

    [Fact]
    public void ManyDeletedCardsAreNotHeldBack()
    {
        var start = CanvasBoard.Of(Enumerable.Range(0, 30).Select(i => Card("k" + i, i * 300, 0)), []);
        var (a, b, state, canvas) = TwoDevices(start);
        a.SaveBoard(canvas, start, CanvasBoard.Empty);
        Sync(a, b, state);
        Assert.Empty(b.GetBoard(canvas).Cards);
        Assert.Empty(a.GetBoard(canvas).Cards);
    }

    [Fact]
    public void AVaultWithoutCanvasesTakesThemOver()
    {
        var a = Vault("a"); var canvas = a.AddCanvas("Bund", CanvasBoard.Empty.With(Card("1", 0, 0, "Noah"))).Uid;
        var before = a.Fingerprint();
        var b = Vault("b");
        b.MergeFrom(Copy(a, "a", "x"), "Sync");
        Assert.Equal("Noah", b.GetBoard(canvas).Cards["1"].Text);
        Assert.Equal(before, a.Fingerprint());
        a.SaveBoard(canvas, a.GetBoard(canvas), CanvasBoard.Empty.With(Card("1", 5, 0, "Noah")));
        Assert.NotEqual(before, a.Fingerprint());
    }

    [Fact]
    public void ACardFollowsTheNewTitleOfItsDocument()
    {
        var v = Vault("v");
        var id = v.AddDocument("Gnade", "Text", null, false, []);
        var canvas = v.AddCanvas("c", CanvasBoard.Empty.With(new CanvasCard("1", CanvasKind.Document, 0, 0, 200, 100, Ref: "Gnade"))).Uid;
        v.UpdateDocument(id, "Gnade im NT", "Text", null, false, []);
        Assert.Equal("Gnade im NT", v.GetBoard(canvas).Cards["1"].Ref);
    }

    [Fact]
    public void EmptyingTheVaultTakesTheCanvasesToo()
    {
        var v = Vault("v"); v.AddCanvas("c"); v.Wipe();
        Assert.Empty(v.GetCanvases()); Assert.Empty(v.GetCanvases(gone: true));
    }
}
