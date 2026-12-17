using System.Diagnostics;
using System.Runtime.InteropServices;
using static Hearly.Listen.CoreAudio;

namespace Hearly.Listen;

public delegate void PcmPacketHandler(ReadOnlySpan<byte> pcm, bool discontinuity, ulong qpcPosition);

/// <summary>Selected-process WASAPI loopback. Temporary PCM, 44.1 kHz stereo, signed 16-bit.
/// The packet span is valid only within the synchronous handler. No persistence or networking.</summary>
public static class ProcessLoopbackCapture
{
    public const int SampleRate = 44100;
    public const int Channels = 2;
    public const int FrameBytes = 4;
    public const int MaximumProbeSeconds = 60;

    public static Task CaptureAsync(int processId, TimeSpan duration, PcmPacketHandler handler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (processId <= 0) throw new ArgumentOutOfRangeException(nameof(processId));
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromSeconds(MaximumProbeSeconds))
            throw new ArgumentOutOfRangeException(nameof(duration));
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
            throw new PlatformNotSupportedException("Process loopback requires Windows build 20348 or later.");
        // Fail before touching the audio API for an invalid or already-exited process.
        using var process = Process.GetProcessById(processId);
        if (process.HasExited) throw new InvalidOperationException("The selected process has exited.");
        var source = AudioSource.FromProcess(process);
        return Task.Run(() => Capture(source, duration, handler, null, cancellationToken), cancellationToken);
    }

    public static Task CaptureUntilCancelledAsync(AudioSource source, PcmPacketHandler handler, Action onStarted, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(onStarted);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348)) throw new PlatformNotSupportedException();
        return Task.Run(() => Capture(source, null, handler, onStarted, token), token);
    }

    private static void Capture(AudioSource source, TimeSpan? duration, PcmPacketHandler handler, Action? onStarted,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var selected = Process.GetProcessById(source.ProcessId);
        if (selected.HasExited || selected.StartTime.ToUniversalTime() != source.StartedUtc)
            throw new InvalidOperationException("The selected application has exited or restarted. Choose it again.");
        // Keep the process handle open throughout capture to guard against PID reuse.
        _ = selected.Handle;
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        IActivationOperation? operation = null;
        var completion = new ActivationHandler();
        var activation = new ActivationParams { Type = 1, ProcessId = (uint)source.ProcessId, Mode = 0 };
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<ActivationParams>());
        bool started = false;
        try
        {
            Marshal.StructureToPtr(activation, pointer, false);
            var variant = new PropVariant
            {
                Type = 65, // VT_BLOB
                Blob = new Blob { Size = (uint)Marshal.SizeOf<ActivationParams>(), Data = pointer }
            };
            var iid = AudioClientId;
            Check(ActivateAudioInterfaceAsync(ProcessLoopbackDevice, ref iid, ref variant, completion, out operation));
            // Wait on this worker, never the UI thread. If cancelled, the callback relinquishes
            // a late COM result rather than leaking it.
            try { client = completion.Result.Task.WaitAsync(TimeSpan.FromSeconds(10), token).GetAwaiter().GetResult(); }
            catch
            {
                _ = completion.Result.Task.ContinueWith(task =>
                {
                    if (task.IsCompletedSuccessfully) Release(task.Result);
                    else _ = task.Exception;
                }, TaskScheduler.Default);
                throw;
            }
            token.ThrowIfCancellationRequested();
            var format = new WaveFormat
            {
                Tag = 1, Channels = Channels, SamplesPerSecond = SampleRate,
                BytesPerSecond = SampleRate * FrameBytes, BlockAlign = FrameBytes, BitsPerSample = 16
            };
            Check(client.Initialize(0, Loopback | AutoConvertPcm, 2_000_000, 0, ref format, IntPtr.Zero));
            var captureId = CaptureClientId;
            Check(client.GetService(ref captureId, out var service));
            capture = (IAudioCaptureClient)service;
            Check(client.Start());
            started = true;
            onStarted?.Invoke();
            var clock = Stopwatch.StartNew();
            while (duration is null || clock.Elapsed < duration.Value)
            {
                token.ThrowIfCancellationRequested();
                if (selected.HasExited)
                {
                    // A live session ends with its player. Fixed-duration probes need the full interval.
                    if (duration is null) break;
                    throw new InvalidOperationException("The selected application closed.");
                }
                Drain(capture, handler, token);
                if (token.WaitHandle.WaitOne(10)) token.ThrowIfCancellationRequested();
            }
        }
        finally
        {
            if (started) client!.Stop();
            Release(capture);
            Release(client);
            Release(operation);
            Marshal.FreeHGlobal(pointer);
            GC.KeepAlive(completion);
        }
    }

    private static void Drain(IAudioCaptureClient capture, PcmPacketHandler handler, CancellationToken token)
    {
        Check(capture.GetNextPacketSize(out uint next));
        while (next != 0)
        {
            token.ThrowIfCancellationRequested();
            Check(capture.GetBuffer(out var data, out uint frames, out uint flags, out _, out ulong qpc));
            byte[]? pcm = null;
            try
            {
                var count = checked((int)frames * FrameBytes);
                if (count > SampleRate * FrameBytes) throw new InvalidOperationException("Unexpectedly large audio packet.");
                pcm = new byte[count];
                if ((flags & Silent) == 0 && count > 0)
                    Marshal.Copy(data, pcm, 0, count);
                bool uncertainTimestamp = (flags & TimestampError) != 0;
                handler(pcm, (flags & Discontinuity) != 0 || uncertainTimestamp,
                    uncertainTimestamp ? 0 : qpc);
            }
            finally
            {
                if (pcm is not null) Array.Clear(pcm);
                Check(capture.ReleaseBuffer(frames));
            }
            Check(capture.GetNextPacketSize(out next));
        }
    }
}

