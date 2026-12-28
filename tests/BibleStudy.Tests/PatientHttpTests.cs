using System.Net;
using System.Net.Sockets;
using System.Text;
using BibleStudy.Core;

namespace BibleStudy.Tests;

/// <summary>Tests that measure time run alone, after the others: with all processors busy a piece due after 150 ms came later than the limit of one second.</summary>
[CollectionDefinition("Timing", DisableParallelization = true)]
public class TimingCollection;

/// <summary>Downloads over a slow line come to their end, and one over a dead line stops instead of hanging.</summary>
[Collection("Timing")]
public class PatientHttpTests
{
    /// <summary>A server on this computer that sends <paramref name="pieces"/> of ten letters, one every <paramref name="gapMs"/>, and says it will send <paramref name="promised"/>.</summary>
    static (string Url, TcpListener Server) Serve(int pieces, int gapMs, int promised, int beforeMs = 0)
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        _ = Task.Run(async () =>
        {
            using var client = await server.AcceptTcpClientAsync();
            var stream = client.GetStream();
            _ = await stream.ReadAsync(new byte[4096]);
            await Task.Delay(beforeMs);
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {promised * 10}\r\n\r\n"));
            for (var i = 0; i < pieces; i++) { await stream.WriteAsync("0123456789"u8.ToArray()); await Task.Delay(gapMs); }
            await Task.Delay(TimeSpan.FromSeconds(20));   // the line stays open, nothing comes any more
        });
        return ($"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}/", server);
    }

    static HttpClient Client(int answerMs, int pieceMs) =>
        new(new PatientHttp(new HttpClientHandler { UseProxy = false }, TimeSpan.FromMilliseconds(answerMs), TimeSpan.FromMilliseconds(pieceMs))) { Timeout = Timeout.InfiniteTimeSpan };

    [Fact]
    public async Task A_slow_download_comes_to_its_end_however_long_it_takes()
    {
        var (url, server) = Serve(pieces: 30, gapMs: 150, promised: 30);
        using (server)
        using (var http = Client(4000, 4000))   // a busy machine may pause for more than a second
            Assert.Equal(300, (await http.GetStringAsync(url)).Length);   // 4.5 seconds in all, more than either limit
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_line_that_goes_dead_in_the_middle_ends_the_download(bool inOneGo)
    {
        var (url, server) = Serve(pieces: 3, gapMs: 1, promised: 50);
        using (server)
        using (var http = Client(5000, 400))
        {
            var ex = await Record.ExceptionAsync(async () =>
            {
                if (inOneGo) { await http.GetByteArrayAsync(url); return; }
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                Assert.Equal(500, response.Content.Headers.ContentLength);
                await using var body = await response.Content.ReadAsStreamAsync();
                await body.CopyToAsync(Stream.Null);
            }).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(ex is HttpRequestException or IOException, ex?.ToString());
            Assert.Equal(NetError.Kind.NoAnswer, NetError.Classify(ex));
        }
    }

    [Fact]
    public async Task No_answer_at_all_is_a_timeout_and_a_cancel_stays_a_cancel()
    {
        var (url, server) = Serve(1, 1, 1, beforeMs: 10_000);
        using (server)
        using (var http = Client(300, 300))
            Assert.Equal(NetError.Kind.NoAnswer, NetError.Classify(await Assert.ThrowsAsync<TaskCanceledException>(() => http.GetStringAsync(url))));

        (url, server) = Serve(1, 1, 5);
        using (server)
        using (var http = Client(5000, 5000))
        using (var stop = new CancellationTokenSource(300))
            Assert.Equal(NetError.Kind.Other, NetError.Classify(await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.GetStringAsync(url, stop.Token))));
    }
}
