using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Hearly.Audio;

/// <summary>
/// Always-on first pass for the wake word. Opens its own shared-mode 16 kHz microphone stream (winmm, separate from
/// question capture and from the laptop-audio pipeline), runs <see cref="HeyHearlyModel"/> on every 80 ms step on a
/// background thread, and keeps a rolling <see cref="RingSeconds"/> of audio so the wake phrase can be re-checked and
/// the start of a question spoken straight after it is not lost.
/// <see cref="Spotted"/> fires as soon as the model's score crosses <see cref="Threshold"/>;
/// <see cref="Ready"/> fires once the phrase plus up to <see cref="FollowMaximum"/> of what came after it is in the
/// buffer (sooner when the speaker pauses), with that audio as 16 kHz mono PCM16.
/// </summary>
public sealed class KeywordSpotter : IDisposable
{
    public const int RingSeconds = 4;
    /// <summary>Audio before the spot that goes to the second check (the phrase itself is about 0.6-1.2 s).</summary>
    public static readonly TimeSpan CheckLead = TimeSpan.FromSeconds(1.6);
    /// <summary>The longest wait after the spot for the rest of "Hey Hearly, what's this…".</summary>
    public static readonly TimeSpan FollowMaximum = TimeSpan.FromSeconds(1.0);
    /// <summary>A pause this long after the spot ends the wait early (the speaker said only the wake phrase).</summary>
    public static readonly TimeSpan FollowPause = TimeSpan.FromMilliseconds(320);
    private static readonly TimeSpan Refractory = TimeSpan.FromSeconds(2);
    private const int Rate = HeyHearlyModel.SampleRate, Step = HeyHearlyModel.StepSamples, BufferCount = 10;

    private readonly HeyHearlyModel _model;
    private readonly short[] _ring = new short[Rate * RingSeconds];
    private long _written; // total samples ever written to the ring
    private readonly object _ringGate = new();
    private Thread? _thread;
    private volatile bool _running;
    private nint _device;
    private readonly AutoResetEvent _bufferDone = new(false);
    private readonly List<(nint Header, nint Data)> _buffers = new();

    /// <summary>Wake score needed to fire (0..1).</summary>
    public float Threshold { get; set; }
    /// <summary>80 ms steps in a row the score must stay at or above <see cref="Threshold"/>. Real wake phrases
    /// stay high for several steps; most false spikes last one.</summary>
    public int ConsecutiveSteps { get; set; } = 2;
    private int _aboveSteps;
    /// <summary>Digital gain applied to the microphone before the model (1 = none). Clipped at full scale.</summary>
    public float InputGain { get; set; } = 1f;

    /// <summary>Raised on the spotter thread with the score, at the 80 ms step the phrase was recognised.</summary>
    public event Action<float>? Spotted;
    /// <summary>Raised on the spotter thread with <see cref="CheckLead"/> before the spot through the follow-up.</summary>
    public event Action<SpottedAudio>? Ready;
    /// <summary>Raised with a message when the microphone stream fails after starting.</summary>
    public event Action<string>? Failed;

    public KeywordSpotter(HeyHearlyModel model, float? threshold = null)
    {
        _model = model;
        Threshold = threshold ?? model.TrainedThreshold;
    }

    /// <summary>Samples written so far: a position in the stream for <see cref="CopySince"/>.</summary>
    public long Position { get { lock (_ringGate) return _written; } }

    /// <summary>Audio from stream <paramref name="position"/> to now (at most the ring length), as PCM16 bytes.</summary>
    public byte[] CopySince(long position)
    {
        lock (_ringGate)
        {
            long from = Math.Max(position, Math.Max(0, _written - _ring.Length));
            int count = (int)Math.Max(0, _written - from);
            var bytes = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                short s = _ring[(from + i) % _ring.Length];
                bytes[2 * i] = (byte)s;
                bytes[2 * i + 1] = (byte)(s >> 8);
            }
            return bytes;
        }
    }

    public void Start()
    {
        if (_thread is not null) throw new InvalidOperationException("Already started.");
        var format = new WaveFormat { FormatTag = 1, Channels = 1, SamplesPerSecond = Rate, AverageBytesPerSecond = Rate * 2, BlockAlign = 2, BitsPerSample = 16 };
        Check(waveInOpen(out _device, WaveMapper, ref format, _bufferDone.SafeWaitHandle.DangerousGetHandle(), 0, CallbackEvent), "Open microphone");
        try
        {
            for (int i = 0; i < BufferCount; i++)
            {
                var data = Marshal.AllocHGlobal(Step * 2);
                var header = Marshal.AllocHGlobal((int)HeaderSize);
                Marshal.StructureToPtr(new WaveHeader { Data = data, BufferLength = Step * 2 }, header, false);
                _buffers.Add((header, data));
                Check(waveInPrepareHeader(_device, header, HeaderSize), "Prepare microphone buffer");
                Check(waveInAddBuffer(_device, header, HeaderSize), "Queue microphone buffer");
            }
            Check(waveInStart(_device), "Start microphone");
        }
        catch { Close(); throw; }
        _running = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "Hearly wake word", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Feeds audio directly (tests and benchmarks): runs the same detection as the microphone path.</summary>
    public void Feed(ReadOnlySpan<short> audio)
    {
        for (int at = 0; at + Step <= audio.Length; at += Step) OnStep(audio.Slice(at, Step));
    }

    private void Run()
    {
        int next = 0;
        var samples = new short[Step];
        try
        {
            while (_running)
            {
                _bufferDone.WaitOne(200);
                while (_running)
                {
                    var (header, data) = _buffers[next];
                    var info = Marshal.PtrToStructure<WaveHeader>(header);
                    if ((info.Flags & HeaderDone) == 0) break;
                    int count = (int)Math.Min(info.BytesRecorded / 2, (uint)Step);
                    Marshal.Copy(data, samples, 0, count);
                    if (count < Step) Array.Clear(samples, count, Step - count);
                    Check(waveInAddBuffer(_device, header, HeaderSize), "Queue microphone buffer");
                    next = (next + 1) % _buffers.Count;
                    if (count == Step) OnStep(samples);
                }
            }
        }
        catch (Exception ex) when (_running) { Failed?.Invoke(ex.Message); }
        finally { Array.Clear(samples); }
    }

    // State of the current spot: waiting for the follow-up audio.
    private long _spotAt = -1, _lastSpotAt = long.MinValue / 2;
    private int _quietSteps;
    private float _spotScore;

    private void OnStep(ReadOnlySpan<short> raw)
    {
        Span<short> step = stackalloc short[Step];
        double energy = 0;
        for (int i = 0; i < Step; i++)
        {
            float v = raw[i] * InputGain;
            short s = (short)Math.Clamp(MathF.Round(v), short.MinValue, short.MaxValue);
            step[i] = s;
            energy += (double)s * s;
        }
        long now;
        lock (_ringGate)
        {
            for (int i = 0; i < Step; i++) _ring[(_written + i) % _ring.Length] = step[i];
            _written += Step;
            now = _written;
        }
        // Noise floor: follows quieter steps at once and rises slowly (about 3 dB a second) through speech.
        double rmsDb = 10 * Math.Log10(energy / Step / (32768.0 * 32768.0) + 1e-12);
        _floorDb = rmsDb < _floorDb ? rmsDb : _floorDb + 0.25;
        float score = _model.Process(step);
        _aboveSteps = score >= Threshold ? _aboveSteps + 1 : 0;
        if (_spotAt < 0)
        {
            if (_aboveSteps >= ConsecutiveSteps && now - _lastSpotAt >= Refractory.TotalSeconds * Rate)
            {
                _spotAt = _lastSpotAt = now;
                _spotScore = score;
                _quietSteps = 0;
                Spotted?.Invoke(score);
            }
            return;
        }
        // Waiting after a spot: stop at a pause or at the maximum.
        _quietSteps = rmsDb < QuietLevelDb ? _quietSteps + 1 : 0;
        bool paused = _quietSteps * Step >= FollowPause.TotalSeconds * Rate;
        if (paused || now - _spotAt >= FollowMaximum.TotalSeconds * Rate)
        {
            long from = _spotAt - (long)(CheckLead.TotalSeconds * Rate);
            var pcm = CopySince(from);
            var spot = new SpottedAudio(pcm, _spotAt, _spotScore);
            _spotAt = -1;
            Ready?.Invoke(spot);
        }
    }

    private double _floorDb = -60;

    /// <summary>Steps quieter than this (dBFS RMS, after gain) count as a pause: 8 dB over the noise floor.</summary>
    public double QuietLevelDb => Math.Max(_floorDb, -70) + 8;

    public void Dispose()
    {
        _running = false;
        _bufferDone.Set();
        _thread?.Join(1000);
        Close();
        _model.Dispose();
        _bufferDone.Dispose();
        lock (_ringGate) Array.Clear(_ring);
    }

    private void Close()
    {
        if (_device != 0)
        {
            waveInReset(_device);
            foreach (var (header, _) in _buffers) waveInUnprepareHeader(_device, header, HeaderSize);
            waveInClose(_device);
            _device = 0;
        }
        foreach (var (header, data) in _buffers) { Marshal.FreeHGlobal(header); Marshal.FreeHGlobal(data); }
        _buffers.Clear();
    }

    private static void Check(uint code, string action)
    {
        if (code != 0) throw new InvalidOperationException($"{action} failed (Windows audio error {code}).");
    }

    private const uint WaveMapper = uint.MaxValue, HeaderDone = 1, CallbackEvent = 0x50000;
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<WaveHeader>();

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

/// <summary>The wake phrase and what followed it: 16 kHz mono PCM16, the stream position of the spot, the score.</summary>
public sealed record SpottedAudio(byte[] Pcm, long SpotPosition, float Score);
