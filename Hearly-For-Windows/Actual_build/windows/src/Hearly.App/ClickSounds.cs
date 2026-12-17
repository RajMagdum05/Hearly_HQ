using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using ListBoxItem = System.Windows.Controls.ListBoxItem;

namespace Hearly.App;

/// <summary>
/// RAjj's click sound (see SOUNDS-LICENSES.md) on every Hearly button, switch and sidebar item clicked with the
/// mouse or a pen. It is hooked once for the whole app (class handlers), so new buttons get it automatically.
/// Keyboard use (Alt+X, Enter, Space) and hover make no click.
/// <para>Playback goes straight to the wave-out device, one short voice per click from a buffer loaded at startup,
/// so rapid clicks overlap instead of cutting each other off or queueing, and a click never stops the pop (which
/// plays through <see cref="System.Media.SoundPlayer"/>).</para>
/// </summary>
internal static class ClickSounds
{
    /// <summary>The one place to set how loud the click is, in dB applied to the file (stored at -12 dBFS peak):
    /// -6 dB puts it at -18 dBFS, a little under the pop.</summary>
    internal const double ClickGainDb = -6.0;

    private static Func<bool> _enabled = () => true;
    private static bool _registered;
    private static WaveVoice? _voice;

    /// <summary>Hooks the click into every window of the app. <paramref name="enabled"/> is read on each click
    /// (the Click sounds switch).</summary>
    internal static void Register(Func<bool> enabled)
    {
        _enabled = enabled;
        if (_registered) return;
        _registered = true;
        _voice = WaveVoice.FromResource("Hearly.Sounds.Click.wav", ClickGainDb);
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler(OnClick), handledEventsToo: true);
        // Sidebar entries are list items, not buttons.
        EventManager.RegisterClassHandler(typeof(ListBoxItem), UIElement.PreviewMouseLeftButtonUpEvent,
            new MouseButtonEventHandler((_, e) =>
            {
                // A button inside a list row (History's delete) clicks once, through its own Click.
                if (!InsideButton(e.OriginalSource as DependencyObject)) Play();
            }), handledEventsToo: true);
    }

    private static bool InsideButton(DependencyObject? node)
    {
        for (; node is not null and not ListBoxItem;
             node = node is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (node is ButtonBase) return true;
        return false;
    }

    private static void OnClick(object sender, RoutedEventArgs e)
    {
        // A routed Click passes each button only once, but a button inside a button would hear it twice.
        if (!ReferenceEquals(sender, e.OriginalSource) && e.OriginalSource is ButtonBase) return;
        if (InputManager.Current.MostRecentInputDevice is MouseDevice or StylusDevice) Play();
    }

    internal static void Play()
    {
        if (!_enabled() || _voice is null) return;
        HearlySounds.NoteClick();
        SoundTiming.Mark(_voice.Play() ? "click" : "click-failed");
    }

    /// <summary>A pre-loaded 16-bit PCM sound played through its own short-lived wave-out handle per play.</summary>
    private sealed class WaveVoice
    {
        private readonly WaveFormat _format;
        private readonly IntPtr _data;   // unmanaged, kept for the life of the app
        private readonly int _length;
        private readonly int _durationMs;

        private WaveVoice(WaveFormat format, byte[] pcm)
        {
            _format = format;
            _length = pcm.Length;
            _data = Marshal.AllocHGlobal(pcm.Length);
            Marshal.Copy(pcm, 0, _data, pcm.Length);
            _durationMs = (int)(1000L * pcm.Length / format.AvgBytesPerSec);
        }

        internal static WaveVoice? FromResource(string name, double gainDb)
        {
            try
            {
                using var stream = typeof(ClickSounds).Assembly.GetManifestResourceStream(name);
                if (stream is null) return null;
                var wav = new byte[stream.Length];
                stream.ReadExactly(wav);
                int fmt = Find(wav, "fmt "), data = Find(wav, "data");
                if (fmt < 0 || data < 0) return null;
                var format = new WaveFormat
                {
                    FormatTag = 1,
                    Channels = BitConverter.ToInt16(wav, fmt + 10),
                    SamplesPerSec = BitConverter.ToInt32(wav, fmt + 12),
                    AvgBytesPerSec = BitConverter.ToInt32(wav, fmt + 16),
                    BlockAlign = BitConverter.ToInt16(wav, fmt + 20),
                    BitsPerSample = BitConverter.ToInt16(wav, fmt + 22),
                };
                if (format.BitsPerSample != 16) return null;
                int length = Math.Min(BitConverter.ToInt32(wav, data + 4), wav.Length - data - 8);
                var pcm = wav.AsSpan(data + 8, length).ToArray();
                double gain = Math.Pow(10, gainDb / 20);
                for (int i = 0; i + 1 < pcm.Length; i += 2)
                    BitConverter.TryWriteBytes(pcm.AsSpan(i, 2),
                        (short)Math.Clamp((int)Math.Round(BitConverter.ToInt16(pcm, i) * gain), short.MinValue, short.MaxValue));
                return new WaveVoice(format, pcm);
            }
            catch (Exception) { return null; }
        }

        private static int Find(byte[] wav, string id)
        {
            for (int at = 12; at + 8 <= wav.Length; at += 8 + BitConverter.ToInt32(wav, at + 4))
                if (wav[at] == id[0] && wav[at + 1] == id[1] && wav[at + 2] == id[2] && wav[at + 3] == id[3]) return at;
            return -1;
        }

        internal bool Play()
        {
            var format = _format;
            if (waveOutOpen(out var handle, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0) return false;   // no device: silent
            int size = Marshal.SizeOf<WaveHeader>();
            var header = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(new WaveHeader { Data = _data, BufferLength = (uint)_length }, header, false);
            if (waveOutPrepareHeader(handle, header, size) != 0 || waveOutWrite(handle, header, size) != 0)
            {
                Close(handle, header, size);
                return false;
            }
            // Release the handle once the click has finished (with a margin for device latency).
            _ = Task.Delay(_durationMs + 250).ContinueWith(_ => Close(handle, header, size), TaskScheduler.Default);
            return true;
        }

        private static void Close(IntPtr handle, IntPtr header, int size)
        {
            waveOutReset(handle);
            waveOutUnprepareHeader(handle, header, size);
            waveOutClose(handle);
            Marshal.FreeHGlobal(header);
        }
    }

    private const int WaveMapper = -1;

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public short FormatTag;
        public short Channels;
        public int SamplesPerSec;
        public int AvgBytesPerSec;
        public short BlockAlign;
        public short BitsPerSample;
        public short ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public uint BufferLength;
        public uint BytesRecorded;
        public IntPtr User;
        public uint Flags;
        public uint Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr handle, int deviceId, ref WaveFormat format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr handle);
}
