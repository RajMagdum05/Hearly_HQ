using System.Buffers.Binary;
using System.Net;
using System.Net.Http;
using Hearly.App;
using Hearly.Audio;

internal static class GnaniQuestionChecks
{
    internal static async Task RunAsync()
    {
        using var handler = new FixtureHandler();
        using var client = new HttpClient(handler);
        var provider = new GnaniQuestionTranscriber(client, "fixture-token", SpeechRoute.HindiHinglish);
        byte[] audio = [1, 2, 3, 4];
        var transcript = await QuestionSpeechOperation.RunAsync(provider, audio, default).ConfigureAwait(false);
        Require(transcript == "Kal ka example samjhao" && audio.All(value => value == 0),
            "Gnani returns the transcript and Hearly clears microphone PCM");

        handler.Status = HttpStatusCode.ServiceUnavailable;
        audio = [1, 2, 3, 4];
        bool fellBack = false;
        transcript = await QuestionSpeechOperation.RunAsync(provider, audio, default, new FixtureLocal(),
            () => fellBack = true).ConfigureAwait(false);
        Require(transcript == "Local reply" && fellBack && audio.All(value => value == 0),
            "An unavailable Gnani request falls back locally and clears microphone PCM");

        int attempted = handler.Calls;
        try
        {
            await provider.TranscribeAsync(new byte[GnaniQuestionTranscriber.MaxAudioBytes + 2]).ConfigureAwait(false);
            throw new InvalidOperationException("Expected rejection of an oversized recording.");
        }
        catch (TranscriptionException)
        {
            Require(handler.Calls == attempted, "An over-30-second recording never reaches Gnani");
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        audio = [5, 6];
        try
        {
            await QuestionSpeechOperation.RunAsync(provider, audio, canceled.Token, new FixtureLocal()).ConfigureAwait(false);
            throw new InvalidOperationException("Expected a canceled recording.");
        }
        catch (OperationCanceledException)
        {
            Require(audio.All(value => value == 0) && handler.Calls == attempted,
                "Canceled questions clear PCM without uploading or falling back");
        }
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + label);
        Console.WriteLine("PASS: " + label);
    }

    private sealed class FixtureLocal : IAudioTranscriber
    {
        public Task<string> TranscribeAsync(ReadOnlyMemory<byte> pcm, CancellationToken cancellationToken)
        {
            Require(pcm.Span.SequenceEqual(new byte[] { 1, 2, 3, 4 }), "Local fallback receives the original PCM");
            return Task.FromResult("Local reply");
        }
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        internal int Calls { get; private set; }
        internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Require(request.Method == HttpMethod.Post && request.RequestUri?.AbsoluteUri == "https://api.vachana.ai/stt/v3" &&
                request.Headers.GetValues("X-API-Key-ID").Single() == "fixture-token", "Gnani request targets the documented endpoint");
            var fields = ((MultipartFormDataContent)request.Content!).ToDictionary(
                part => part.Headers.ContentDisposition!.Name!.Trim('"'), StringComparer.Ordinal);
            Require(fields.Count == 4 && await fields["model"].ReadAsStringAsync(token) == "prisma-v3.0" &&
                await fields["language_code"].ReadAsStringAsync(token) == "hi-IN,en-IN" &&
                await fields["format"].ReadAsStringAsync(token) == "transliterate",
                "Gnani receives Hindi/English hints and Roman-script output settings");
            var wav = await fields["audio_file"].ReadAsByteArrayAsync(token);
            Require(fields["audio_file"].Headers.ContentType?.MediaType == "audio/wav" &&
                wav.AsSpan().StartsWith("RIFF"u8) && wav.AsSpan(8).StartsWith("WAVEfmt "u8) &&
                BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22)) == 1 &&
                BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)) == 16000 &&
                BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34)) == 16 &&
                wav.AsSpan(44).SequenceEqual(new byte[] { 1, 2, 3, 4 }),
                "Gnani receives exactly one 16 kHz mono PCM WAV");
            return new HttpResponseMessage(Status)
            {
                Content = new StringContent("""{"success":true,"transcript":"Kal ka example samjhao"}""")
            };
        }
    }
}

