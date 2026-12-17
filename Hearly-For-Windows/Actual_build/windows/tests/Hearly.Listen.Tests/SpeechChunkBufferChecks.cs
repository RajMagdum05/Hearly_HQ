using System.Buffers.Binary;
using Hearly.Listen;
using Hearly.Listen.Vad;

internal static class SpeechChunkBufferChecks
{
    internal static void Run(Action<bool, string> verify)
    {
        var source = new AudioSource(100, DateTime.UtcNow, "Fixture");
        var chunks = new List<PlaybackChunk>();
        using var buffer = new SpeechChunkBuffer(source, chunks.Add);
        const long anchor = 1000000123;
        const long anchorMs = anchor / TimeSpan.TicksPerMillisecond;
        static SpeechEvent Started(long start) =>
            new(SpeechEventKind.Started, start, start + 500, start, .9f);
        static SpeechEvent Ended(long start, long end, bool split = false, bool interrupted = false) =>
            new(SpeechEventKind.Ended, end, end + 400, start, .1f, end - start,
                ForcedSplit: split, Interrupted: interrupted);
        static short[] Samples(int count, int offset) =>
            Enumerable.Range(offset, count).Select(i => (short)(i % 20000)).ToArray();

        try
        {
            buffer.StartRun(anchor, false);
            buffer.Append(Samples(16000, 0));
            buffer.TrimAfterDetection();
            buffer.OnSpeech(Started(anchorMs + 300));
            buffer.Append(Samples(16000, 16000));
            buffer.OnSpeech(Ended(anchorMs + 300, anchorMs + 1500));
            verify(chunks.Count == 1 && chunks[0].Pcm.Length == 1200 * 16 * 2,
                "Padded VAD span produces the exact PCM duration");
            verify(BinaryPrimitives.ReadInt16LittleEndian(chunks[0].Pcm) == 4800 &&
                BinaryPrimitives.ReadInt16LittleEndian(chunks[0].Pcm.AsSpan(^2)) == 3999,
                "Pre-roll and end padding preserve the expected first and last samples");
            verify(chunks[0].Source == source && chunks[0].CaptureSessionId != Guid.Empty &&
                chunks[0].StartQpcTicks == anchor + 300 * TimeSpan.TicksPerMillisecond &&
                chunks[0].EndUtc - chunks[0].StartUtc == TimeSpan.FromMilliseconds(1200),
                "Chunk has source, capture session, exact monotonic and UTC timestamps");

            // More than one ring capacity of idle samples forces wraparound.
            buffer.StartRun(anchor, true);
            for (int second = 0; second < 35; second++)
            {
                buffer.Append(Samples(16000, second * 16000));
                buffer.TrimAfterDetection();
            }
            buffer.OnSpeech(Started(anchorMs + 34300));
            buffer.Append(Samples(16000, 35 * 16000));
            buffer.OnSpeech(Ended(anchorMs + 34300, anchorMs + 35500, split: true));
            buffer.OnSpeech(Started(anchorMs + 35500));
            buffer.Append(Samples(16000, 36 * 16000));
            buffer.OnSpeech(Ended(anchorMs + 35500, anchorMs + 36500, interrupted: true));
            verify(chunks.Count == 3 && chunks[1].ForcedSplit && chunks[1].GapBefore &&
                chunks[2].Interrupted && !chunks[2].GapBefore,
                "Gap and interrupted/forced split metadata are preserved");
            verify(chunks[1].EndQpcTicks == chunks[2].StartQpcTicks &&
                chunks[1].CaptureSessionId == chunks[2].CaptureSessionId &&
                chunks[2].CaptureSessionId == chunks[0].CaptureSessionId,
                "Split speech chunks share the session and have no overlap or missing boundary");
            int expectedFirst = (34300 * 16) % 20000;
            verify(BinaryPrimitives.ReadInt16LittleEndian(chunks[1].Pcm) == expectedFirst,
                "Ring wrap retains the correct speech samples");

            buffer.StartRun(anchor, false);
            for (int second = 0; second < 5; second++)
            {
                buffer.Append(Samples(16000, second * 16000));
                buffer.TrimAfterDetection();
            }
            buffer.OnSpeech(Started(anchorMs));
            buffer.OnSpeech(Ended(anchorMs, anchorMs + 5000));
            verify(chunks[^1].GapBefore && chunks[^1].Pcm.Length == 2 * 16000 * 2 &&
                chunks[^1].StartQpcTicks == anchor + 3 * TimeSpan.TicksPerSecond,
                "Idle buffer is bounded and flags unavailable older samples");

            chunks[0].Dispose();
            verify(chunks[0].Pcm.All(b => b == 0), "Disposing a produced chunk clears its raw PCM");
        }
        finally { foreach (var chunk in chunks) chunk.Dispose(); }
    }
}
