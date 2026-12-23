using System.Text;
using System.Text.Json;
using BibleStudy.Core.Models;
using BibleStudy.Core.Search.Meaning;
using Xunit;

namespace BibleStudy.Tests;

/// <summary>The search in one's own words: cutting into word pieces, the model computed in C#, the numbering of the verses, the order of the hits.</summary>
public class MeaningSearchTests
{
    static byte[] Join(params float[] f) => [.. f.SelectMany(BitConverter.GetBytes)];

    /// <summary>
    /// A model without layers over two directions, so the outcome can be seen at a glance: "night" points one way, "bread" the other, and the
    /// verses of a small book lie along them. Two ways of counting: the second has a heading as verse 1.
    /// </summary>
    static MeaningSearch Small()
    {
        string[] pieces = ["<s>", "</s>", "<unk>", "\u2581night", "\u2581bread", "\u2581", "n", "i"];
        sbyte[] emb = [0, 0, 0, 0, 0, 0, 100, -100, -100, 100, 0, 0, 0, 0, 0, 0];
        var sections = new Dictionary<string, long[]>();
        var blob = new List<byte>();
        void Add(string name, byte[] data) { while (blob.Count % 4 != 0) blob.Add(0); sections[name] = [blob.Count, data.Length]; blob.AddRange(data); }
        Add("vocab", [.. pieces.SelectMany((p, i) => Encoding.UTF8.GetBytes(p) is var u ? BitConverter.GetBytes((ushort)u.Length).Concat(u).Concat(BitConverter.GetBytes(i < 5 ? -1f : -5f)) : [])]);
        Add("emb", [.. emb.Select(b => (byte)b)]);
        Add("emb.s", Join([.. Enumerable.Repeat(0.01f, 8)]));
        Add("pos", new byte[16 * 2 * 4]);
        Add("embnorm", Join(1, 1, 0, 0));
        Add("vec", [.. new sbyte[] { 127, -127, 50, 50, -127, 127 }.Select(b => (byte)b)]);   // verse 1 night, verse 2 neither, verse 3 bread
        Add("vec.s", Join(1 / 180f, 1 / 71f, 1 / 180f));
        Add("rows", [.. new[] { 0, 1, 2, 0, 0, 1, 2 }.SelectMany(BitConverter.GetBytes)]);
        var header = JsonSerializer.SerializeToUtf8Bytes(new
        {
            name = "small", dim = 2, layers = 0, heads = 1, ffn = 2, maxTokens = 16, tokens = pieces.Length, verses = 3, bos = 0, eos = 1, unk = 2, normEps = 1e-9,
            numberings = new[] { new { name = "english", books = new Dictionary<string, int[]> { ["PSA"] = [3] } }, new { name = "german", books = new Dictionary<string, int[]> { ["PSA"] = [4] } } },
            sections,
        });
        return new(MeaningPack.Read([.. "BSMEAN01"u8, .. BitConverter.GetBytes(header.Length), .. header, .. blob]));
    }

    static VerseRef[] Psalm(int verses) => [.. Enumerable.Range(1, verses).Select(v => new VerseRef("PSA", 1, v))];

    [Fact]
    public void TheClosestVerseComesFirst()
    {
        var s = Small();
        var hits = s.Find("night", s.Match(Psalm(3)), 2);
        Assert.Equal([1, 2], hits.Select(h => h.Ref.Verse));
        Assert.InRange(hits[0].Score, 0.99, 1.01);
        Assert.Equal(3, s.Find("bread", s.Match(Psalm(3)), 1)[0].Ref.Verse);
    }

    [Fact]
    public void TheWayOfCountingFollowsTheTranslation()
    {
        var s = Small();
        Assert.Equal(4, s.Find("bread", s.Match(Psalm(4)), 1)[0].Ref.Verse);   // with a heading as verse 1 everything is one further
        Assert.Empty(s.Match([new("TOB", 1, 1)]));                            // a book the file does not know is left out
        Assert.Equal(3, s.Match([.. Psalm(3), new("PSA", 9, 1)]).Count);
    }

    [Fact]
    public void TheTokenizerTakesTheLikeliestPiecesAndJoinsUnknownOnes()
    {
        var t = new MeaningTokenizer(["<s>", "</s>", "<unk>", "\u2581", "a", "b", "\u2581ab", "ab"], [0, 0, 0, -3, -4, -4, -5, -6], 0, 1, 2, 6);
        Assert.Equal([0, 6, 1], t.Encode(" ab "));
        Assert.Equal([0, 6, 7, 1], t.Encode("abab"));
        Assert.Equal([0, 3, 2, 4, 1], t.Encode("\U0001F600\u4E2Da"));   // two unknown characters, one of them a surrogate pair
        Assert.Equal([0, 6, 6, 6, 6, 1], t.Encode("ab ab\n ab ab ab ab"));   // cut to what the model can read
        Assert.Equal([0, 1], t.Encode("  "));
        Assert.Equal([0, 1], t.Encode("<s>").Where(i => i != 2 && i != 3));   // the name of a mark is text, not the mark
    }

    /// <summary>A tiny model with one layer and random weights; the expected numbers were computed with numpy in double precision.</summary>
    [Fact]
    public void TheLayersComputeWhatTheModelSays()
    {
        const string Pack = "QlNNRUFOMDG0AgAAeyJuYW1lIjoidGVzdCIsImRpbSI6OCwibGF5ZXJzIjoxLCJoZWFkcyI6MiwiZmZuIjoxNiwibWF4VG9rZW5zIjoxMiwidG9rZW5zIjo2LCJ2ZXJzZXMiOjIsImJvcyI6MCwiZW9zIjoxLCJ1bmsiOjIsIm5vcm1FcHMiOjFlLTEyLCJudW1iZXJpbmdzIjpbeyJuYW1lIjoiYSIsImJvb2tzIjp7IkdFTiI6WzJdfX1dLCJzZWN0aW9ucyI6eyJ2b2NhYiI6WzAsNjRdLCJlbWIiOls2NCw0OF0sImVtYi5zIjpbMTEyLDI0XSwicG9zIjpbMTM2LDM4NF0sImVtYm5vcm0iOls1MjAsNjRdLCIwLnEudyI6WzU4NCw2NF0sIjAucS5zIjpbNjQ4LDMyXSwiMC5xLmIiOls2ODAsMzJdLCIwLmsudyI6WzcxMiw2NF0sIjAuay5zIjpbNzc2LDMyXSwiMC5rLmIiOls4MDgsMzJdLCIwLnYudyI6Wzg0MCw2NF0sIjAudi5zIjpbOTA0LDMyXSwiMC52LmIiOls5MzYsMzJdLCIwLm8udyI6Wzk2OCw2NF0sIjAuby5zIjpbMTAzMiwzMl0sIjAuby5iIjpbMTA2NCwzMl0sIjAudXAudyI6WzEwOTYsMTI4XSwiMC51cC5zIjpbMTIyNCw2NF0sIjAudXAuYiI6WzEyODgsNjRdLCIwLmRvd24udyI6WzEzNTIsMTI4XSwiMC5kb3duLnMiOlsxNDgwLDMyXSwiMC5kb3duLmIiOlsxNTEyLDMyXSwiMC5ub3JtMSI6WzE1NDQsNjRdLCIwLm5vcm0yIjpbMTYwOCw2NF0sInZlYyI6WzE2NzIsMTZdLCJ2ZWMucyI6WzE2ODgsOF0sInJvd3MiOlsxNjk2LDhdfX0gICADADxzPgAAAAAEADwvcz4AAIC/BQA8dW5rPgAAAMAIAOKWgWhhbGxvAABAwAcA4paBd2VsdAAAgMABAHgAAKDAABzmrNWiBn+9q0MxDoH8X6bhgaqF8KsSCPeB5f4Gs+iLn3+f/Gq68wkFmwZwgUcK+OUsPE4T8DvQRXU8RleiPEHdCDwGmEc8SQ9FvsqhGT+LKmo+9TW4vo8htzy3KDE+uflnvUDKUT4UeaO8fPpMPgP13D4+kE++4p15Pf5TDr4uYxw9Y1q2viL2Mb7rFXG91QyKPvbnrz47S8u+OB10vo66Rj6RBBm/KUkOvqQX77zXE8E+7shTPjkKyb36c+K9VbiZvZ0D6j5AfQO+zJS6vXeh2D0ZZxS9QWxyveceq75zhWK7pkQIvgMesz74oEg+ZFftu59TTT7c0NC9S5uhPsJR1LoONzM+/UfGvg8A1T1ypwG/MlAcvxISu72YOoq+jJZJPbZlLD9fgX++7Kw/vn9mfD0ldBc+jcRYvRUMfb3vy1c+M7cfPsrFnr6UmMK8InEtPAb4ob4opZ89OciDvjhPlT6f2Gw9yHrbPFyQNb5tvxG9Sm0Zv8HIrb7E7d49VXkjvwAKgj6nGQa/VnhoPkzegb5aTm8+sOkgPc8O7L6H3r8+O3LdPt64obxOS6i9zXFEvY3Ilb4wvqg+wsYmvnKce7xes3O+7/FfP5qUPj9ULqA/WBx4P0S6mD9TV4A/UHJcPxJGbz98eGW9nKRQOpW1Gb0lsvW8gioNvvc9pb0gYCk+9HeJvbQYZZfx0oE1/gexL8jxjIF/0Bz91tA84/ICbD8jzIFXUfQtQkZN2n+sOiE7f2SzjjHD/zOdgRAD7QO+i/O1gSd1L+M7B+OcO0xLrDvsSLI7hnHDOyho8jsgGgg8pAXUO+cwybubgyY9jJvKvTzFhr2hmsy9kpW1vQMUoDxrWqC9FhV/qTj6/6XlK/sF70P/geWzges0AtLbfxIF+gRaPhicMb5phvP/gVRH6SYSgQz9B6fq8WMcAH/Z5YFuQ0AvCIChAjx77w08B7tRPKbbkTvE46o7upUoPMo/xTsuYOo7ToewPJ1xzrwbyqa8LPGxO7TPGj4anGM96I+/u6lRbb3OfygF5aj7ReHu7gmB7bxHwDB/5s4QAK0df/DzvhSxulPFRmMRJH/zzYwEf1Kvt9V8qVt+ge9Y3CF6JwSSGYGk9sLOO82CzTsYqsQ7PAICPBLb+zs90r47NC2aOggj+zu2B689D6OQPfmodbzqGi++txoYvW8Bi73MbII9DTFnPhirgfrtgw2Df3l8yjvx1NmhljryEEmBxxIp2WwWgZ9UH4FaKFrm7LV/90/gCKztMYFtIpbN0fvKu+erlfxJgQCnApc7eXiPO3aW3zstiZw7bf70O1ekIzwcfKE7Dk3FO2wchb2QHsi9tsiuPQg+VL0UbRk+C7afvaxPHj20MLq8qEXuR/qB9AZDwP2HLrSB/FyBpcKiIL3EKMwevq2Df+oQ/gsDf7uYvcQiJdXB8D+BLKVYpeiBrnU35caB5v76+rT7/Vh/98z8tqb5gUrzHuq8qOrNFgCBBq7a7oEGCfbm2ZnkxgqBGQ/13iqBIxMWHcnqNSQRgS1iMwyyL/mBE7UvFIw73AjpO2mqxDsdHPA7ziz2O5LfNTxmUsI76FD0O8XS8DswmIY7kL+vOwHdBTzRV5s7Kr/WO/dbwzuEWyM8acEEviIKgr03UAI+9OUXvQ7/3Tzu/TI+iTojPpFVKbyh2sW8+BwBvpo5jr0OOi49YRciPUSdNDxCvMs9VC6evfw3LFAe6Ru1hSv8F4Hl07+Y8SkS5P8jgfoZH040Dg4k3f07f/b9DVf+X8H08zNEnrQcyYFXKSnYVuxbtLkRxTgPzATsNNznRX9xBAxX+ckHI8CBkTPF9RAw5ia75LFX/tvu9SOwzO1/MPokZ/TuPRkq4HlrIyuBKPQbK+uWF9LrwAPbO80OMjyehvw7uWfEO+llEDx1YNQ7/FcjPC3EAjx0m3e9qOgLvbV+bL4UO/k9h4rPPFSd4z1evEo++BAUOxy3Iz+lO1I/3TRCP9RNZj/7CYI/7nwZP3PEiD90qzI/BJrzPOpjM7yedgC99Vjvu9QXXb1J3nq9c1AsvmMqQrvkPq8/X7OyP6rWoT+LEZI/PV1dPzbvpD9TIH0/PHl8P8KS7ryeqxY8l0MyvcpECbw7IN69ew0ZvWuHaT60C+S75T1RgehpHw5l1AXeYYHU3lmvDzwszns8AAAAAAEAAAA=";
        float[] expected = [-0.582392f, 0.536273f, -0.317758f, -0.046170f, -0.255421f, -0.002128f, 0.376967f, 0.250560f];
        var got = new MeaningSearch(MeaningPack.Read(Convert.FromBase64String(Pack))).Understand("hallo welt ?");
        for (var i = 0; i < expected.Length; i++) Assert.Equal(expected[i], got[i], 1e-4f);
    }

    [Fact]
    public void ADamagedFileIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => MeaningPack.Read("<html>not found</html>"u8.ToArray()));
        Assert.Throws<InvalidDataException>(() => MeaningPack.Read([.. "BSMEAN01"u8, 255, 255, 255, 127]));
    }

    [Fact]
    public async Task ADownloadWithAnotherChecksumIsThrownAway()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            using var http = new HttpClient(new Answer());
            await Assert.ThrowsAsync<InvalidDataException>(() => MeaningPack.EnsureAsync(http, root, null, default));
            Assert.False(MeaningPack.IsReady(root));
            Assert.Empty(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(root, true); }
    }

    sealed class Answer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent([1, 2, 3]) });
    }
}
