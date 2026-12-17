using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Hearly.Listen;

/// <summary>Read-only snapshot of playback sessions on all currently active output devices.</summary>
public static class AudioSessionDiscovery
{
    public sealed record DetectedSource(AudioSource Source, bool HasSignal, float Peak)
    {
        public int RootProcessId { get; init; } = Source.ProcessId;
        public string? OutputRoute { get; init; }
    }

    public static bool SharePlaybackProcessRoot(DetectedSource first, DetectedSource second)
    {
        DetectedSource[] pair = [first, second];
        PlaybackProcessRoots.Resolve(pair);
        return pair[0].RootProcessId == pair[1].RootProcessId;
    }

    public static DetectedSource? UniqueSource(IReadOnlyList<DetectedSource> sources) =>
        sources.Count == 1 ? sources[0] : null;

    public static IReadOnlyList<DetectedSource> Scan(Action<string>? trace = null, Action<string>? endpoint = null)
    {
        if (!OperatingSystem.IsWindows()) return Array.Empty<DetectedSource>();
        IDeviceEnumerator? devices = null;
        IDeviceCollection? collection = null;
        var found = new Dictionary<(int, DateTime), DetectedSource>();
        var outputRoutes = new Dictionary<(int, DateTime), SortedSet<string>>();
        try
        {
            devices = (IDeviceEnumerator)new DeviceEnumeratorClass();
            CoreAudio.Check(devices.EnumAudioEndpoints(0, 1, out collection)); // eRender, DEVICE_STATE_ACTIVE
            if (endpoint is not null)
            {
                for (int role = 0; role < 3; role++)
                {
                    IDevice? defaultDevice = null;
                    try
                    {
                        if (devices.GetDefaultAudioEndpoint(0, role, out defaultDevice) >= 0)
                            ReadEndpointId(defaultDevice, $"default:{role}:", endpoint);
                    }
                    finally { CoreAudio.Release(defaultDevice); }
                }
            }
            CoreAudio.Check(collection.GetCount(out uint count));
            trace?.Invoke($"Active output devices: {count}");
            for (uint i = 0; i < count; i++)
            {
                IDevice? device = null;
                IAudioSessionManager2? manager = null;
                IAudioSessionEnumerator? sessions = null;
                try
                {
                    if (collection.Item(i, out device) < 0) continue;
                    if (endpoint is not null) ReadEndpointId(device, "active:", endpoint);
                    var endpointId = ReadDeviceId(device);
                    Guid iid = typeof(IAudioSessionManager2).GUID;
                    int activation = device.Activate(ref iid, 23, IntPtr.Zero, out object obj);
                    if (activation < 0) { trace?.Invoke($"Session manager activation: 0x{activation:X8}"); continue; }
                    manager = (IAudioSessionManager2)obj;
                    if (manager.GetSessionEnumerator(out sessions) < 0 || sessions.GetCount(out int total) < 0) continue;
                    trace?.Invoke($"Device {i} sessions: {total}");
                    for (int j = 0; j < total; j++)
                    {
                        IAudioSessionControl? session = null;
                        try
                        {
                            if (sessions.GetSession(j, out session) < 0 || session.GetState(out int state) < 0 || state != 1)
                                continue;
                            var identity = (IAudioSessionControl2)session;
                            int hr = identity.GetProcessId(out uint pid);
                            trace?.Invoke($"Session {j}: state={state}, process={pid}, status=0x{hr:X8}");
                            // AUDCLNT_S_NO_SINGLE_PROCESS: a PID cannot identify all sources in this session.
                            if (hr != 0 || pid == 0 || pid == Environment.ProcessId) continue;
                            using var process = Process.GetProcessById(checked((int)pid));
                            if (IsExcludedProcessName(process.ProcessName)) continue;
                            var source = AudioSource.FromProcess(process);
                            float peak = 0;
                            if (session is IAudioMeterInformation meter &&
                                meter.GetPeakValue(out float value) >= 0 && float.IsFinite(value))
                                peak = Math.Clamp(value, 0, 1);
                            var entry = new DetectedSource(source, peak > 0.001f, peak);
                            var key = (source.ProcessId, source.StartedUtc);
                            if (endpointId is not null)
                            {
                                if (!outputRoutes.TryGetValue(key, out var routes))
                                    outputRoutes.Add(key, routes = new(StringComparer.OrdinalIgnoreCase));
                                routes.Add(endpointId);
                            }
                            if (!found.TryGetValue(key, out var previous) || entry.Peak > previous.Peak)
                                found[key] = entry;
                        }
                        catch (Exception ex) when (ex is COMException or InvalidOperationException or ArgumentException or OverflowException or System.ComponentModel.Win32Exception) { }
                        finally { CoreAudio.Release(session); }
                    }
                }
                catch (COMException) { } // Device may be unplugged during enumeration.
                finally { CoreAudio.Release(sessions); CoreAudio.Release(manager); CoreAudio.Release(device); }
            }
        }
        finally { CoreAudio.Release(collection); CoreAudio.Release(devices); }
        var sources = found.Select(entry => outputRoutes.TryGetValue(entry.Key, out var routes)
                ? entry.Value with { OutputRoute = string.Join("\n", routes) }
                : entry.Value)
            .OrderByDescending(s => s.Peak)
            .ThenBy(s => s.Source.Label, StringComparer.OrdinalIgnoreCase).ToArray();
        if (sources.Any(s => s.HasSignal)) PlaybackProcessRoots.Resolve(sources);
        return sources;
    }

    private static string? ReadDeviceId(IDevice device)
    {
        if (device.GetId(out var id) < 0) return null;
        try { return Marshal.PtrToStringUni(id); }
        finally { Marshal.FreeCoTaskMem(id); }
    }

    private static void ReadEndpointId(IDevice device, string prefix, Action<string> report)
    {
        if (device.GetId(out var raw) < 0 || raw == IntPtr.Zero) return;
        try
        {
            if (Marshal.PtrToStringUni(raw) is { } id) report(prefix + id);
        }
        finally { Marshal.FreeCoTaskMem(raw); }
    }

    // Known dedicated applications from the default MVP exclusions. Browser
    // window/title exclusions need verified window identity in a later step.
    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // The NVIDIA virtual speaker mirrors the originating application as a second active session.
        "NVIDIA Broadcast", "Hearly", "1Password", "Bitwarden",
        "KeePass", "KeePassXC", "SecHealthUI", "SecurityHealthSystray"
    };

    public static bool IsExcludedProcessName(string name) =>
        name.StartsWith("Hearly.", StringComparison.OrdinalIgnoreCase) || ExcludedProcessNames.Contains(name);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumeratorClass { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint state, out IDeviceCollection collection);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsctx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(uint access, out IntPtr store);
        [PreserveSig] int GetId(out IntPtr id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(ref Guid sessionGuid, uint flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(ref Guid sessionGuid, uint flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        [PreserveSig] int RegisterSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterSessionNotification(IntPtr client);
        [PreserveSig] int RegisterDuckNotification(IntPtr sessionId, IntPtr client);
        [PreserveSig] int UnregisterDuckNotification(IntPtr client);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, ref Guid context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(ref Guid group, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, ref Guid context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(ref Guid group, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
        [PreserveSig] int GetMeteringChannelCount(out uint channels);
        [PreserveSig] int GetChannelsPeakValues(uint channels, IntPtr peaks);
        [PreserveSig] int QueryHardwareSupport(out uint support);
    }
}
