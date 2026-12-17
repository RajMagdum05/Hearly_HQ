using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Hearly.Listen;
using Microsoft.ML.OnnxRuntime;

namespace Hearly.Retrieval;

// Each cached vector lives at most as long as the captured chunk that owns it.
internal sealed partial class LocalSemanticSearch
{
    private static readonly Lazy<LocalSemanticSearch> Default = new(() => new());
    private static readonly Lazy<ChannelWriter<TranscriptChunk>> Pending = new(() =>
    {
        var channel = Channel.CreateBounded<TranscriptChunk>(new BoundedChannelOptions(32)
            { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
        _ = Task.Run(async () =>
        {
            await foreach (var chunk in channel.Reader.ReadAllAsync())
            {
                try
                {
                    if (chunk.ExpiresUtc > DateTimeOffset.UtcNow)
                    {
                        var encoder = Default.Value;
                        encoder._vectors.GetValue(chunk, row => encoder.Encode(row.Text));
                    }
                }
                catch (Exception ex) when (Unavailable(ex)) { }
            }
        });
        return channel.Writer;
    });
    private readonly ConditionalWeakTable<TranscriptChunk, float[]> _vectors = new();
    private readonly Dictionary<string, int> _vocabulary;
    private readonly InferenceSession _model;
    internal static void Queue(TranscriptChunk chunk) => Pending.Value.TryWrite(chunk);
    private static bool Unavailable(Exception ex) => ex is IOException or UnauthorizedAccessException or
        OnnxRuntimeException or DllNotFoundException or BadImageFormatException or TypeInitializationException;

    private LocalSemanticSearch()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "models", "retrieval");
        _vocabulary = File.ReadLines(Path.Combine(folder, "vocab.txt"))
            .Select((word, id) => (word, id)).ToDictionary(pair => pair.word, pair => pair.id, StringComparer.Ordinal);
        using var options = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 };
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        _model = new InferenceSession(Path.Combine(folder, "model_quantized.onnx"), options);
    }

    internal static Dictionary<Guid, float> Rank(string question, IEnumerable<TranscriptChunk> chunks, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try { return EncodePassages(question, chunks, token); }
        catch (Exception ex) when (Unavailable(ex))
        {
            return [];
        }
    }

    private static Dictionary<Guid, float> EncodePassages(string question, IEnumerable<TranscriptChunk> chunks, CancellationToken token)
    {
        var encoder = Default.Value;
        var query = encoder.Encode(question);
        var scores = new Dictionary<Guid, float>();
        foreach (var chunk in chunks)
        {
            token.ThrowIfCancellationRequested();
            var passage = encoder._vectors.GetValue(chunk, row => encoder.Encode(row.Text));
            scores[chunk.Id] = TensorDot(query, passage);
        }
        return scores;
    }

    private static float TensorDot(float[] left, float[] right)
    {
        float sum = 0;
        for (var i = 0; i < left.Length; i++) sum += left[i] * right[i];
        return sum;
    }

    private float[] Encode(string text)
    {
        var tokens = new List<long> { _vocabulary["[CLS]"] };
        var normalized = string.Concat(text.ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        foreach (Match word in Words().Matches(normalized))
        {
            var start = tokens.Count;
            for (var offset = 0; offset < word.Length;)
            {
                int end = word.Length;
                int id = 0;
                while (end > offset && (word.Length > 100 || !_vocabulary.TryGetValue(
                    (offset == 0 ? "" : "##") + word.Value[offset..end], out id))) end--;
                if (end == offset)
                {
                    tokens.RemoveRange(start, tokens.Count - start);
                    tokens.Add(_vocabulary["[UNK]"]);
                    break;
                }
                tokens.Add(id);
                offset = end;
            }
            if (tokens.Count >= 127) break;
        }
        if (tokens.Count > 127) tokens.RemoveRange(127, tokens.Count - 127);
        tokens.Add(_vocabulary["[SEP]"]);
        long[] shape = [1, tokens.Count];
        using var ids = OrtValue.CreateTensorValueFromMemory(tokens.ToArray(), shape);
        using var mask = OrtValue.CreateTensorValueFromMemory(Enumerable.Repeat(1L, tokens.Count).ToArray(), shape);
        using var types = OrtValue.CreateTensorValueFromMemory(new long[tokens.Count], shape);
        using var run = new RunOptions();
        using var outputs = _model.Run(run, ["input_ids", "attention_mask", "token_type_ids"], [ids, mask, types], ["last_hidden_state"]);
        var hidden = outputs.First().GetTensorDataAsSpan<float>();
        var vector = new float[hidden.Length / tokens.Count];
        for (var index = 0; index < hidden.Length; index++) vector[index % vector.Length] += hidden[index];
        var norm = MathF.Sqrt(TensorDot(vector, vector));
        if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
        return vector;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+|[^\s\p{L}\p{N}\p{C}]")]
    private static partial Regex Words();
}
