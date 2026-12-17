using System.Diagnostics;
using System.Runtime.InteropServices;

/// <summary>Samples CPU and RAM of this process, its children (the STT worker) and the whole system.</summary>
internal sealed class ResourceSampler : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct FileTime { public uint Lo, Hi; public ulong Value => ((ulong)Hi << 32) | Lo; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    private readonly CancellationTokenSource _stop = new();
    private readonly Task _task;
    public readonly List<double> SystemCpu = new(), OwnCores = new(), ChildCores = new();
    public double PeakOwnMiB, PeakChildMiB, PeakTotalMiB, MinFreeMiB = double.MaxValue;
    public int Samples;

    public ResourceSampler(TimeSpan interval) { _task = Task.Run(() => Loop(interval)); }

    private static IEnumerable<Process> Children()
    {   // All descendants: the venv launcher python.exe starts the real interpreter as a grandchild.
        var result = new List<Process>();
        try
        {
            var queue = new Queue<int>(); queue.Enqueue(Environment.ProcessId);
            using var searcher = new System.Management.ManagementObjectSearcher("SELECT ProcessId, ParentProcessId FROM Win32_Process");
            var all = new List<(int Pid, int Parent)>();
            foreach (System.Management.ManagementObject o in searcher.Get()) all.Add((Convert.ToInt32(o["ProcessId"]), Convert.ToInt32(o["ParentProcessId"])));
            while (queue.Count > 0)
            {
                int parent = queue.Dequeue();
                foreach (var (pid, par) in all.Where(x => x.Parent == parent && x.Pid != parent))
                {
                    queue.Enqueue(pid);
                    try { result.Add(Process.GetProcessById(pid)); } catch { }
                }
            }
        }
        catch { }
        return result;
    }

    private async Task Loop(TimeSpan interval)
    {
        GetSystemTimes(out var i0, out var k0, out var u0);
        using var self = Process.GetCurrentProcess();
        var lastOwn = self.TotalProcessorTime; var lastChildren = new Dictionary<int, TimeSpan>();
        var clock = Stopwatch.StartNew(); double lastT = 0;
        while (!_stop.IsCancellationRequested)
        {
            try { await Task.Delay(interval, _stop.Token); } catch (OperationCanceledException) { break; }
            try {
            double t = clock.Elapsed.TotalSeconds, dt = t - lastT; lastT = t;
            GetSystemTimes(out var i1, out var k1, out var u1);
            double total = (k1.Value - k0.Value) + (u1.Value - u0.Value), idle = i1.Value - i0.Value;
            if (total > 0) SystemCpu.Add(100 * (1 - idle / total));
            (i0, k0, u0) = (i1, k1, u1);
            self.Refresh();
            OwnCores.Add((self.TotalProcessorTime - lastOwn).TotalSeconds / dt); lastOwn = self.TotalProcessorTime;
            double ownMiB = self.WorkingSet64 / 1048576.0, childMiB = 0, childCpu = 0;
            foreach (var c in Children())
            {
                using (c)
                {
                    try
                    {
                        childMiB += c.WorkingSet64 / 1048576.0;
                        var now = c.TotalProcessorTime;
                        childCpu += (now - lastChildren.GetValueOrDefault(c.Id, now)).TotalSeconds / dt;
                        lastChildren[c.Id] = now;
                    }
                    catch { }
                }
            }
            ChildCores.Add(childCpu);
            PeakOwnMiB = Math.Max(PeakOwnMiB, ownMiB); PeakChildMiB = Math.Max(PeakChildMiB, childMiB);
            PeakTotalMiB = Math.Max(PeakTotalMiB, ownMiB + childMiB);
            MinFreeMiB = Math.Min(MinFreeMiB, FreeMiB());
            Samples++;
            } catch (Exception) { /* a sample can fail when the machine is out of memory; skip it */ }
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct MemStatus { public uint Len, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemStatus s);
    public static double FreeMiB() { var s = new MemStatus { Len = 64 }; GlobalMemoryStatusEx(ref s); return s.AvailPhys / 1048576.0; }

    private static double Avg(List<double> v) => v.Count == 0 ? 0 : v.Average();
    private static double Max(List<double> v) => v.Count == 0 ? 0 : v.Max();

    public string Summary()
    {
        _stop.Cancel(); try { _task.Wait(); } catch (AggregateException) { }
        return $"CPU: system avg {Avg(SystemCpu):F0}% (max {Max(SystemCpu):F0}%), Hearly host avg {Avg(OwnCores):F2} cores, STT worker avg {Avg(ChildCores):F2} cores (max {Max(ChildCores):F2}). " +
               $"RAM peak: host {PeakOwnMiB:F0} MiB + worker {PeakChildMiB:F0} MiB (sum peak {PeakTotalMiB:F0} MiB). Lowest free system RAM {MinFreeMiB:F0} MiB. {Samples} samples.";
    }
    public void Dispose() { _stop.Cancel(); }
}
