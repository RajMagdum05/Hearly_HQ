using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Hearly.Listen;

/// <summary>Match a browser audio subprocess to its window without reading window titles.</summary>
internal static class PlaybackProcessRoots
{
    public static void Resolve(AudioSessionDiscovery.DetectedSource[] sources)
    {
        const uint processSnapshot = 2;
        using var snapshot = CreateToolhelp32Snapshot(processSnapshot, 0);
        if (snapshot.IsInvalid) return;
        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        if (!Process32FirstW(snapshot, ref entry)) return;
        var processes = new Dictionary<int, (int Parent, string Image)>();
        do
        {
            processes[entry.ProcessId] = (entry.ParentProcessId, entry.Image);
        } while (Process32NextW(snapshot, ref entry));

        for (int i = 0; i < sources.Length; i++)
        {
            var source = sources[i];
            if (!source.HasSignal) continue;
            int root = source.Source.ProcessId;
            var started = source.Source.StartedUtc;
            while (processes.TryGetValue(root, out var child) && child.Parent != root &&
                   processes.TryGetValue(child.Parent, out var parent) &&
                   string.Equals(child.Image, parent.Image, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var process = Process.GetProcessById(child.Parent);
                    var parentStarted = process.StartTime.ToUniversalTime();
                    if (parentStarted >= started) break; // Parent PID may have been recycled.
                    started = parentStarted;
                    root = child.Parent;
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    break;
                }
            }
            sources[i] = source with { RootProcessId = root };
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage;
        public int ProcessId;
        public nuint Heap;
        public uint Module, Threads;
        public int ParentProcessId, Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Image;
    }

    [DllImport("kernel32.dll")]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);
}
