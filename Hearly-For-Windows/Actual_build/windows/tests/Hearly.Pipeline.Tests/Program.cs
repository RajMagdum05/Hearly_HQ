using System.IO;
using System.Diagnostics;
using Hearly.Audio;

// Step-by-step verification of the audio-to-transcript pipeline. One mode per component.
//   --stt <auto|english|hindi> <16k-mono.wav>...   language ID + routing + transcription (component 6-8)
if (args is ["--probe", .. var probeArgs]) return await Probe.PlayAsync(probeArgs);
if (args is ["--endpoints"]) return Endpoints.List();
if (args is ["--capture-matrix", var matrixWav]) return await Endpoints.CaptureMatrix(matrixWav);
if (args is ["--live", .. var liveArgs]) return await LiveRun.RunAsync(liveArgs);
if (args is ["--expiry"]) return Expiry.Run();
if (args is ["--expiry-reader", var readerDir, var readerTicks]) return Expiry.Reader(readerDir, long.Parse(readerTicks));
if (args is ["--stt", var route, .. var files] && files.Length > 0)
    return await SttComponent.RunAsync(route, files);
Console.Error.WriteLine("unknown arguments");
return 2;

internal static class SttComponent
{
    internal static byte[] ReadPcm(string path)
    {
        var b = File.ReadAllBytes(path);
        int pos = 12;
        while (pos + 8 <= b.Length)
        {
            uint size = BitConverter.ToUInt32(b, pos + 4);
            if (b[pos] == 'd' && b[pos + 1] == 'a' && b[pos + 2] == 't' && b[pos + 3] == 'a')
                return b[(pos + 8)..(pos + 8 + (int)Math.Min(size, (uint)(b.Length - pos - 8)))];
            pos += 8 + (int)size + (int)(size & 1);
        }
        throw new InvalidDataException(path);
    }

    internal static async Task<int> RunAsync(string route, string[] files)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        using var stt = new FasterWhisperTranscriber
        {
            Route = route switch { "english" => SpeechRoute.English, "hindi" => SpeechRoute.HindiHinglish, _ => SpeechRoute.Automatic }
        };
        Console.WriteLine($"Runtime installed: {FasterWhisperTranscriber.RuntimeInstalled}; route override: {stt.Route}");
        using var sampler = new ResourceSampler(TimeSpan.FromMilliseconds(500));
        foreach (var file in files)
        {
            var pcm = ReadPcm(file);
            double seconds = pcm.Length / 32000.0;
            for (int pass = 1; pass <= 2; pass++)
            {
                var clock = Stopwatch.StartNew();
                try
                {
                    var r = await stt.TranscribeRoutedAsync(pcm);
                    double wall = clock.Elapsed.TotalSeconds;
                    Console.WriteLine($"[{Path.GetFileName(file)} pass {pass}{(pass == 1 ? " (includes model load)" : " (warm)")}] {seconds:F1}s audio in {wall:F2}s RTF {wall / seconds:F3} | lang={r.Language} conf={r.Confidence:F2} model={r.Model}");
                    if (pass == 2)
                        foreach (var s in r.Segments) Console.WriteLine($"   [{s.Start:F2}-{s.End:F2}] {s.Text}");
                }
                catch (Exception e) { Console.WriteLine($"[{Path.GetFileName(file)} pass {pass}] FAILED after {clock.Elapsed.TotalSeconds:F1}s: {e.Message}"); }
            }
        }
        Console.WriteLine(sampler.Summary());
        return 0;
    }
}
