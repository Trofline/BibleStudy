using System.Net;

namespace BibleStudy.Core;

/// <summary>
/// The connection behind everything the program loads. The time limit of <see cref="HttpClient"/> did not fit big files: it counts the whole
/// answer when that is read in one go, so a slow line never got a big file to the end (it was broken off after 100 seconds, again and again); and
/// it does not count at all when the answer is read piece by piece, so a line that went dead in the middle left the download hanging for good.
/// Here the limit is on the waiting: for the beginning of an answer, and then for the next piece of it. As long as something arrives it goes on.
/// </summary>
public sealed class PatientHttp(HttpMessageHandler inner, TimeSpan? answer = null, TimeSpan? piece = null) : DelegatingHandler(inner)
{
    readonly TimeSpan _answer = answer ?? TimeSpan.FromSeconds(100), _piece = piece ?? TimeSpan.FromSeconds(60);

    public static HttpClient Create() => new(new PatientHttp(new HttpClientHandler())) { Timeout = Timeout.InfiniteTimeSpan };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        HttpResponseMessage response;
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            limit.CancelAfter(_answer);
            try { response = await base.SendAsync(request, limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
            {
                throw new TaskCanceledException(ex.Message, new TimeoutException(ex.Message, ex));   // the same as HttpClient throws for its own limit
            }
        }
        // only what is fetched: an AI that thinks, or Ollama checking a model of many gigabytes, may be silent for longer
        if (request.Method == HttpMethod.Get && response.Content is { } content) response.Content = new PatientContent(content, _piece);
        return response;
    }

    sealed class PatientContent : HttpContent
    {
        readonly HttpContent _content;
        readonly TimeSpan _limit;

        public PatientContent(HttpContent content, TimeSpan limit)
        {
            (_content, _limit) = (content, limit);
            foreach (var h in content.Headers) Headers.TryAddWithoutValidation(h.Key, h.Value);
        }

        protected override async Task<Stream> CreateContentReadStreamAsync() => new PatientStream(await _content.ReadAsStreamAsync().ConfigureAwait(false), _limit);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
        {
            await using var from = new PatientStream(await _content.ReadAsStreamAsync(ct).ConfigureAwait(false), _limit);
            await from.CopyToAsync(stream, ct).ConfigureAwait(false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _content.Headers.ContentLength ?? 0;
            return _content.Headers.ContentLength is not null;
        }

        protected override void Dispose(bool disposing) { if (disposing) _content.Dispose(); base.Dispose(disposing); }
    }

    sealed class PatientStream(Stream from, TimeSpan limit) : Stream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(limit);
            try { return await from.ReadAsync(buffer, wait.Token).ConfigureAwait(false); }
            catch (Exception ex) when (wait.IsCancellationRequested && !ct.IsCancellationRequested) { throw new IOException(ex.Message, new TimeoutException(ex.Message, ex)); }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override int Read(byte[] buffer, int offset, int count) => from.Read(buffer, offset, count);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) from.Dispose(); base.Dispose(disposing); }
    }
}
