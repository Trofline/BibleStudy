using System.Security.Cryptography;
using System.Text.Json;

namespace BibleStudy.Core;

/// <summary>Where a report stands: only sent (not yet looked up), open on GitHub, done, or closed without a change.</summary>
public enum FeedbackState { Sent, Open, Done, Closed, Gone }

/// <summary>A reply of the developer to a report (a comment of the owner or a maintainer on the issue), or (Mine) the user's own answer from the program.</summary>
public sealed class FeedbackReply
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public string Body { get; set; } = "";
    public bool Mine { get; set; }
}

/// <summary>A report this device sent, with what the relay last said about it (kept, so the list also shows without internet).</summary>
public sealed class FeedbackItem
{
    public int Number { get; set; }
    public FeedbackKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset SentAt { get; set; }
    public string? Url { get; set; }
    public FeedbackState State { get; set; }
    public DateTimeOffset? ClosedSeen { get; set; }
    public List<FeedbackReply> Replies { get; set; } = [];
    /// <summary>Something new came since the user last opened it (a reply, or it was closed).</summary>
    public bool Unread { get; set; }

    /// <summary>The developer's replies (without the user's own answers).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int ReplyCount => Replies.Count(r => !r.Mine);
}

public sealed class FeedbackBook
{
    /// <summary>The secret of this device (64 hex letters). It never leaves the device except to the relay, which only keeps a hash in the issue.</summary>
    public string Device { get; set; } = "";
    public DateTimeOffset? LastCheck { get; set; }
    public List<FeedbackItem> Items { get; set; } = [];
}

/// <summary>
/// "My feedback": the reports sent from this device (feedback.json in the data folder, not synced: the secret belongs to this device).
/// The program asks the relay for their state and the developer's replies; see FeedbackClient.StatusAsync.
/// </summary>
public sealed class FeedbackStore(string path)
{
    /// <summary>How often the program asks on its own (opening the list asks at once).</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);
    /// <summary>A report closed this long ago is not asked about any more (it rarely gets another reply).</summary>
    public static readonly TimeSpan SettledAfter = TimeSpan.FromDays(30);
    public const int MaxAsk = 20;

    FeedbackBook? _book;

    public FeedbackBook Book
    {
        get
        {
            if (_book is not null) return _book;
            try { _book = File.Exists(path) ? JsonSerializer.Deserialize<FeedbackBook>(File.ReadAllText(path)) : null; }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { _book = null; }
            return _book ??= new FeedbackBook();
        }
    }

    public IReadOnlyList<FeedbackItem> Items => Book.Items;

    public int UnreadCount => Book.Items.Count(i => i.Unread);

    /// <summary>The secret of this device, made at the first report.</summary>
    public string Device
    {
        get
        {
            if (!IsDevice(Book.Device)) { Book.Device = RandomNumberGenerator.GetHexString(64, lowercase: true); Save(); }
            return Book.Device;
        }
    }

    public static bool IsDevice(string? d) => d is { Length: 64 } && d.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public void Add(int number, FeedbackKind kind, string title, string body, string? url, DateTimeOffset now)
    {
        if (number <= 0 || Book.Items.Any(i => i.Number == number)) return;
        Book.Items.Insert(0, new FeedbackItem { Number = number, Kind = kind, Title = title, Body = body, Url = url, SentAt = now, State = FeedbackState.Sent });
        Save();
    }

    public void Remove(int number) { if (Book.Items.RemoveAll(i => i.Number == number) > 0) Save(); }

    public void MarkRead(int number)
    {
        if (Book.Items.FirstOrDefault(i => i.Number == number) is { Unread: true } item) { item.Unread = false; Save(); }
    }

    /// <summary>Time to ask on its own: there is something to ask about and the last time is long enough ago.</summary>
    public bool Due(DateTimeOffset now) => ToAsk(now).Count > 0 && (Book.LastCheck is not { } last || now - last >= CheckEvery || last > now);

    /// <summary>The numbers to ask about: all that are not gone and not closed for a month, newest first, at most 20.</summary>
    public List<int> ToAsk(DateTimeOffset now) => Book.Items
        .Where(i => i.State != FeedbackState.Gone && !(i.ClosedSeen is { } c && now - c > SettledAfter))
        .OrderByDescending(i => i.SentAt).Take(MaxAsk).Select(i => i.Number).ToList();

    /// <summary>Takes in what the relay said. Returns the reports that got something new (a reply, or they were closed).</summary>
    public List<FeedbackItem> Apply(FeedbackStatus status, DateTimeOffset now)
    {
        var news = new List<FeedbackItem>();
        foreach (var s in status.Items)
        {
            if (Book.Items.FirstOrDefault(i => i.Number == s.Number) is not { } item) continue;
            var fresh = false;
            var known = item.Replies.Select(r => r.Id).ToHashSet();
            if (s.Replies.Any(r => !known.Contains(r.Id))) fresh = true;
            // the user's own answers: the text as typed is kept on the device (the relay shows links as text); one just sent stays until the relay knows it
            var mine = item.Replies.Where(r => r.Mine).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.Last());   // (two without a number have the same id: 0)
            var yours = s.Yours.Select(r => mine.TryGetValue(r.Id, out var had) ? had : r).ToList();
            yours.AddRange(mine.Values.Where(m => !s.Yours.Any(y => y.Id == m.Id) && now - m.At < TimeSpan.FromDays(1)));
            item.Replies = s.Replies.Concat(yours).OrderBy(r => r.At).ToList();
            var state = s.State;
            if (state is FeedbackState.Done or FeedbackState.Closed)
            {
                if (item.State is not (FeedbackState.Done or FeedbackState.Closed)) { fresh = true; item.ClosedSeen = now; }
                item.ClosedSeen ??= now;
            }
            else item.ClosedSeen = null;
            item.State = state;
            if (s.Url is { Length: > 0 }) item.Url = s.Url;
            if (fresh) { item.Unread = true; news.Add(item); }
        }
        foreach (var n in status.Gone)
            if (Book.Items.FirstOrDefault(i => i.Number == n) is { } item) item.State = FeedbackState.Gone;
        Book.LastCheck = now;
        Save();
        return news;
    }

    /// <summary>Keeps an answer the user just sent, so it shows at once.</summary>
    public void AddMine(int number, long id, string body, DateTimeOffset at)
    {
        if (Book.Items.FirstOrDefault(i => i.Number == number) is not { } item || id > 0 && item.Replies.Any(r => r.Id == id)) return;
        item.Replies.Add(new FeedbackReply { Id = id, Body = body, At = at, Mine = true });
        Save();
    }

    public void Checked(DateTimeOffset now) { Book.LastCheck = now; Save(); }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Book, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* kept in memory; written next time */ }
    }
}
