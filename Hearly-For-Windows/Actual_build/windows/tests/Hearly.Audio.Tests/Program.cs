using Hearly.Audio;

void Verify(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException($"FAIL: {label}");
    Console.WriteLine($"PASS: {label}");
}
using var buffer = new QuestionAudioBuffer();
Verify(buffer.Length == 0 && buffer.DurationSeconds == 0, "Empty initially");
buffer.Append(new byte[] { 1, 2, 3, 4, 5 });
Verify(buffer.Length == 4, "Whole 16-bit samples only");
Verify(buffer.CopyPcm().SequenceEqual(new byte[] { 1, 2, 3, 4 }), "PCM retained in order");
buffer.Append(new byte[QuestionAudioBuffer.BytesPerSecond - 4]);
Verify(buffer.DurationSeconds == 1, "One second at 16 kHz mono");
buffer.Append(new byte[QuestionAudioBuffer.MaximumBytes]);
Verify(buffer.IsFull && buffer.DurationSeconds == 60, "60 second cap");
buffer.Append(new byte[20]);
Verify(buffer.Length == QuestionAudioBuffer.MaximumBytes, "No data past cap");
using var microphone = new MicrophoneCapture();
Verify(microphone.Stop().Length == 0, "Idle microphone does not start recording");
// Synthetic PCM fixtures validate the meter without opening a real microphone.
byte[] Pcm(params short[] samples)
{
    var result = new byte[samples.Length * 2];
    for (int i = 0; i < samples.Length; i++)
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(i * 2, 2), samples[i]);
    return result;
}
var meter = new PcmAudioMeter();
Verify(meter.Read(0) == default, "No audio frame means zero meter");
meter.Observe(Pcm(0, 0, 0), 100);
Verify(meter.Read(100) == default, "Digital silence stays flat");
meter.Observe(Pcm(-1000, 1000, -1000, 1000), 140);
var quiet = meter.Read(140);
Verify(quiet.Peak == 1000 && quiet.Rms == 1000 && quiet.VisualPeak > 0, "PCM peak and RMS are real sample measurements");
meter.Observe(Pcm(-4000, 4000, -4000, 4000), 180);
Verify(meter.Read(180).VisualPeak > quiet.VisualPeak, "Louder speech increases the visual level");
Verify(meter.Read(300).VisualPeak > 0 && meter.Read(301) == default, "Stale microphone frames expire after 120ms");
meter.Observe(Pcm(short.MinValue, short.MaxValue), 320);
Verify(meter.Read(320).Peak == 32768 && meter.Read(320).VisualPeak == 32768, "Full scale negative PCM handled without overflow; visual level bounded");
meter.Observe(Pcm(0, 0), 360);
Verify(meter.Read(360) == default, "New silence replaces old loud sample immediately");
meter.Observe(Pcm(2000, -2000), 400);
meter.Reset();
Verify(meter.Read(400) == default, "Reset clears the previous recording level");
Console.WriteLine("All local audio buffer and meter checks passed. No microphone opened.");

await GroqTranscriptionChecks.RunAsync();

await ProviderTranscriptionChecks.RunAsync();
