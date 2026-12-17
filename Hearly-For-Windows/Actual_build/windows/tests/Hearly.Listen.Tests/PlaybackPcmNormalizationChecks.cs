using System.Buffers.Binary;
using Hearly.Listen;

internal static class PlaybackPcmNormalizationChecks
{
    internal static void Run(Action<bool, string> verify)
    {
        var stereo = new byte[44100 * 4];
        for (int i = 0; i < 44100; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(stereo.AsSpan(i * 4), (short)(i % 2000));
            BinaryPrimitives.WriteInt16LittleEndian(stereo.AsSpan(i * 4 + 2), (short)(i % 1000));
        }

        var oneShot = new PlaybackPcmNormalizer();
        var expected = new short[16000];
        verify(oneShot.Convert(stereo, expected) == 16000, "One second of stereo produces exactly 16000 mono samples");

        var segmented = new PlaybackPcmNormalizer();
        var actual = new short[16000];
        int frames = 0, samples = 0;
        int[] sizes = [1, 17, 256, 441, 1023, 89];
        for (int i = 0; frames < 44100; i++)
        {
            int count = Math.Min(sizes[i % sizes.Length], 44100 - frames);
            samples += segmented.Convert(stereo.AsSpan(frames * 4, count * 4), actual.AsSpan(samples));
            frames += count;
        }
        verify(samples == expected.Length && actual.SequenceEqual(expected),
            "Irregular packet boundaries preserve every normalized sample");

        var silence = new byte[441 * 4];
        for (int i = 0; i < 441; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(silence.AsSpan(i * 4), 1000);
            BinaryPrimitives.WriteInt16LittleEndian(silence.AsSpan(i * 4 + 2), -1000);
        }
        var mixed = new short[160];
        oneShot.Reset();
        verify(oneShot.Convert(silence, mixed) == 160 && mixed.All(s => s == 0),
            "Opposite stereo channels downmix to silence");

        const long anchor = 900000000;
        var packets = new List<(short[] Pcm, bool Gap, long Start)>();
        using var stream = new PlaybackPcmStream((pcm, gap, timestamp) =>
            packets.Add((pcm.ToArray(), gap, timestamp)));
        // One input frame is not long enough for an output sample. The first
        // normalized packet must nevertheless begin at the original timestamp.
        stream.Push(stereo.AsSpan(0, 4), false, anchor);
        stream.Push(stereo.AsSpan(4, 440 * 4), false, anchor + 226);
        stream.Push(stereo.AsSpan(441 * 4, 441 * 4), false, anchor + 100000);
        verify(packets.Count == 2 && packets[0].Pcm.Length == 160 && packets[0].Start == anchor &&
            packets[1].Start == anchor + 100000 && packets.All(p => !p.Gap),
            "Output timestamps follow sample counts across split native packets");

        stream.Push(stereo.AsSpan(0, 4), true, anchor + 4000000);
        stream.Push(silence, false, anchor + 4000226);
        verify(packets.Count == 3 && packets[2].Gap && packets[2].Start == anchor + 4000000,
            "Discontinuity survives a packet with no output samples");

        stream.Push(silence, false, anchor + 9000000);
        verify(packets[^1].Gap && packets[^1].Start == anchor + 9000000,
            "Unexpected timestamp jump starts a new timed segment");
        verify(packets[^1].Pcm.All(s => s == 0), "Old sample residue is discarded across a gap");
        stream.Push(silence, false, anchor + 1000000);
        verify(packets[^1].Gap && packets[^1].Start == anchor + 1000000,
            "Backward timestamp jump is marked as a discontinuity");
        stream.Push(silence, false, 0);
        verify(packets[^1].Gap && packets[^1].Start > 0, "Missing hardware timestamp is marked and estimated");

        Array.Clear(stereo);
        Array.Clear(expected);
        Array.Clear(actual);
        Array.Clear(silence);
        Array.Clear(mixed);
        foreach (var packet in packets) Array.Clear(packet.Pcm);
    }
}
