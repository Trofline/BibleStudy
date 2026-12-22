using System.Runtime.InteropServices;

namespace BibleStudy.Core.Sound;

/// <summary>
/// The loudspeaker of a Mac or an iPhone through the audio queue of the system (AudioToolbox): asks for the next 40 ms whenever a piece has
/// been played. Nothing has to be installed for it.
/// </summary>
public sealed unsafe class AppleSpeaker : IDisposable
{
    const string Lib = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    const int Buffers = 5;

    [StructLayout(LayoutKind.Sequential)]
    struct Format { public double SampleRate; public uint FormatId, Flags, BytesPerPacket, FramesPerPacket, BytesPerFrame, Channels, BitsPerChannel, Reserved; }

    [StructLayout(LayoutKind.Sequential)]
    struct QueueBuffer { public uint Capacity; public IntPtr Data; public uint ByteSize; public IntPtr User; public uint PacketCapacity; public IntPtr Packets; public uint PacketCount; }

    [DllImport(Lib)] static extern int AudioQueueNewOutput(Format* format, delegate* unmanaged<IntPtr, IntPtr, QueueBuffer*, void> played, IntPtr user, IntPtr runLoop, IntPtr runLoopMode, uint flags, IntPtr* queue);
    [DllImport(Lib)] static extern int AudioQueueAllocateBuffer(IntPtr queue, uint bytes, QueueBuffer** buffer);
    [DllImport(Lib)] static extern int AudioQueueEnqueueBuffer(IntPtr queue, QueueBuffer* buffer, uint packets, IntPtr descriptions);
    [DllImport(Lib)] static extern int AudioQueueStart(IntPtr queue, IntPtr at);
    [DllImport(Lib)] static extern int AudioQueueStop(IntPtr queue, byte now);
    [DllImport(Lib)] static extern int AudioQueueDispose(IntPtr queue, byte now);

    readonly Func<short[]> _next;
    readonly int _bytes;
    IntPtr _queue;
    GCHandle _me;
    volatile bool _stopped;

    public AppleSpeaker(Func<short[]> next, int rate, int frame)
    {
        _next = next; _bytes = frame * 2;
        // 'lpcm', signed 16 bit, packed, one channel
        var f = new Format { SampleRate = rate, FormatId = 0x6C70636D, Flags = 4 | 8, BytesPerPacket = 2, FramesPerPacket = 1, BytesPerFrame = 2, Channels = 1, BitsPerChannel = 16 };
        _me = GCHandle.Alloc(this);
        IntPtr queue = default;
        var code = AudioQueueNewOutput(&f, &Played, GCHandle.ToIntPtr(_me), default, default, 0, &queue);
        if (code != 0) { _me.Free(); throw new InvalidOperationException("speaker " + code); }
        _queue = queue;
        for (var i = 0; i < Buffers && code == 0; i++)
        {
            QueueBuffer* buffer;
            code = AudioQueueAllocateBuffer(_queue, (uint)_bytes, &buffer);
            if (code == 0) Fill(buffer);
        }
        if (code == 0) code = AudioQueueStart(_queue, default);
        if (code != 0) { Dispose(); throw new InvalidOperationException("speaker " + code); }
    }

    [UnmanagedCallersOnly]
    static void Played(IntPtr user, IntPtr queue, QueueBuffer* buffer)
    {
        // an error that leaves this method would end the program
        try { if (GCHandle.FromIntPtr(user).Target is AppleSpeaker { _stopped: false } me) me.Fill(buffer); } catch (Exception) { }
    }

    void Fill(QueueBuffer* buffer)
    {
        var data = new Span<byte>((void*)buffer->Data, _bytes);
        data.Clear();
        try { MemoryMarshal.AsBytes(_next().AsSpan()).CopyTo(data); } catch (Exception) { /* silence instead */ }
        buffer->ByteSize = (uint)_bytes;
        AudioQueueEnqueueBuffer(_queue, buffer, 0, default);
    }

    public void Dispose()
    {
        if (_stopped) return;
        _stopped = true;
        // "now": waits until no callback runs any more, only then the handle may go
        AudioQueueStop(_queue, 1);
        AudioQueueDispose(_queue, 1);
        _me.Free();
    }
}
