using System.Runtime.InteropServices;

namespace Hearly.Audio;

/// <summary>
/// A short default-input question capture. Called from the owning UI thread.
/// Drivers fill queued native PCM buffers; Drain reads only completed buffers.
/// </summary>
public sealed class MicrophoneCapture : IDisposable
{
    private const uint WaveMapper = uint.MaxValue;
    private const uint HeaderDone = 1;
    // 40 ms frames for a responsive meter; eight queued frames preserve 320 ms driver headroom.
    private const int BufferBytes = QuestionAudioBuffer.BytesPerSecond / 25;
    private const int NativeBufferCount = 8;
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<WaveHeader>();

    private readonly QuestionAudioBuffer _audio = new();
    private readonly PcmAudioMeter _meter = new();
    private readonly List<NativeBuffer> _buffers = new();
    private readonly Queue<NativeBuffer> _queued = new();
    private readonly byte[] _scratch = new byte[BufferBytes];
    private nint _device;
    private bool _started, _disposed;

    public double DurationSeconds => _audio.DurationSeconds;
    public bool IsFull => _audio.IsFull;
    public AudioLevel Level => _started ? _meter.Read(Environment.TickCount64) : default;
    public int Peak => Level.Peak;

    public void Start() => Start(ReadOnlySpan<byte>.Empty);

    /// <summary>Starts recording with <paramref name="preRoll"/> (16 kHz mono PCM16 heard just before, such as a
    /// question said straight after the wake word) already at the start of the recording.</summary>
    public void Start(ReadOnlySpan<byte> preRoll)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _audio.Append(preRoll[..(preRoll.Length & ~1)]);
        if (_started || _device != 0) throw new InvalidOperationException("Capture already started.");
        var format = new WaveFormat
        {
            FormatTag = 1, Channels = 1, SamplesPerSecond = QuestionAudioBuffer.SampleRate,
            AverageBytesPerSecond = QuestionAudioBuffer.BytesPerSecond, BlockAlign = 2, BitsPerSample = 16
        };
        Check(waveInOpen(out _device, WaveMapper, ref format, 0, 0, 0), "Open microphone");
        try
        {
            for (var i = 0; i < NativeBufferCount; i++)
            {
                var buffer = new NativeBuffer();
                _buffers.Add(buffer);
                Check(waveInPrepareHeader(_device, buffer.Header, HeaderSize), "Prepare microphone buffer");
                buffer.Prepared = true;
                QueueBuffer(buffer);
            }
            Check(waveInStart(_device), "Start microphone");
            _started = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Drain()
    {
        if (!_started) return;
        while (_queued.TryPeek(out var buffer))
        {
            var header = Marshal.PtrToStructure<WaveHeader>(buffer.Header);
            if ((header.Flags & HeaderDone) == 0) break;
            _queued.Dequeue();
            AppendBuffer(buffer, header);
            if (!_audio.IsFull) QueueBuffer(buffer);
        }
    }

    public byte[] Stop()
    {
        if (!_started) return Array.Empty<byte>();
        Check(waveInReset(_device), "Stop microphone");
        _started = false;
        while (_queued.TryDequeue(out var buffer))
        {
            var header = Marshal.PtrToStructure<WaveHeader>(buffer.Header);
            AppendBuffer(buffer, header);
        }
        _meter.Reset();
        return _audio.CopyPcm();
    }

    private void QueueBuffer(NativeBuffer buffer)
    {
        Check(waveInAddBuffer(_device, buffer.Header, HeaderSize), "Queue microphone buffer");
        _queued.Enqueue(buffer);
    }

    private void AppendBuffer(NativeBuffer buffer, WaveHeader header)
    {
        var count = (int)Math.Min(header.BytesRecorded, (uint)BufferBytes) & ~1;
        if (count == 0) return;
        Marshal.Copy(buffer.Data, _scratch, 0, count);
        _audio.Append(_scratch.AsSpan(0, count));
        _meter.Observe(_scratch.AsSpan(0, count), Environment.TickCount64);
        Array.Clear(_scratch);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_device != 0)
        {
            waveInReset(_device);
            foreach (var buffer in _buffers)
            {
                // Do not free memory still owned by a driver after a failed unprepare.
                if (!buffer.Prepared || waveInUnprepareHeader(_device, buffer.Header, HeaderSize) == 0)
                    buffer.Free();
            }
            waveInClose(_device);
            _device = 0;
        }
        _queued.Clear();
        _buffers.Clear();
        _meter.Reset();
        _audio.Dispose();
        Array.Clear(_scratch);
        _started = false;
    }

    private static void Check(uint code, string action)
    {
        if (code != 0) throw new InvalidOperationException($"{action} failed (Windows audio error {code}).");
    }

    private sealed class NativeBuffer
    {
        public nint Data { get; } = Marshal.AllocHGlobal(BufferBytes);
        public nint Header { get; }
        public bool Prepared { get; set; }

        public NativeBuffer()
        {
            try
            {
                Header = Marshal.AllocHGlobal((int)HeaderSize);
                Marshal.StructureToPtr(new WaveHeader { Data = Data, BufferLength = BufferBytes }, Header, false);
            }
            catch { if (Header != 0) Marshal.FreeHGlobal(Header); Marshal.FreeHGlobal(Data); throw; }
        }

        public void Free()
        {
            Marshal.Copy(new byte[BufferBytes], 0, Data, BufferBytes);
            Marshal.FreeHGlobal(Header);
            Marshal.FreeHGlobal(Data);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSecond, AverageBytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public nint Data;
        public uint BufferLength, BytesRecorded;
        public nuint User;
        public uint Flags, Loops;
        public nint Next;
        public nuint Reserved;
    }

    [DllImport("winmm.dll")] private static extern uint waveInOpen(out nint device, uint deviceId, ref WaveFormat format, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveInPrepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInAddBuffer(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInStart(nint device);
    [DllImport("winmm.dll")] private static extern uint waveInReset(nint device);
    [DllImport("winmm.dll")] private static extern uint waveInUnprepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveInClose(nint device);
}

