using System.Buffers.Binary;
using Microsoft.ML.OnnxRuntime;

namespace Hearly.Audio;

/// <summary>
/// The always-on "Hey Hearly" keyword model: openWakeWord's melspectrogram and speech-embedding models
/// (Apache-2.0, models/wake/*.onnx) followed by a small classifier trained for "Hey Hearly" (models/wake/hey_hearly.bin,
/// optionally replaced by a copy personalized to the user's voice in %LocalAppData%\Hearly\WakeWord).
/// Feed 80 ms steps of 16 kHz mono PCM16; each step returns the wake probability. CPU only, one thread. Not thread-safe.
/// </summary>
public sealed class HeyHearlyModel : IDisposable
{
    public const int SampleRate = 16000;
    public const int StepSamples = 1280;
    private const int MelContext = 1760, MelBands = 32, MelWindow = 76, EmbeddingSize = 96, Window = 16;

    private readonly InferenceSession _mel, _embedding;
    private readonly SessionOptions _options;
    private readonly RunOptions _run = new();
    private readonly float[] _audio = new float[MelContext];
    private readonly float[] _melBuffer = new float[MelWindow * MelBands];
    private readonly float[] _embeddings = new float[Window * EmbeddingSize];
    private readonly float[] _w1, _b1, _w2;
    private readonly float _b2;
    private readonly int _hidden;
    private readonly float[] _hiddenValues;
    private readonly OrtValue _audioValue, _melValue;

    /// <summary>The threshold stored with the classifier when it was trained.</summary>
    public float TrainedThreshold { get; }

    /// <summary>Where the classifier was loaded from (the shipped one, or the user's personalized one).</summary>
    public string ClassifierPath { get; }

    public static string ModelDirectory => Path.Combine(AppContext.BaseDirectory, "models", "wake");
    public static string PersonalDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearly", "WakeWord");
    public static string PersonalClassifierPath => Path.Combine(PersonalDirectory, "hey_hearly.bin");

    /// <summary>The personalized classifier when one exists, else the shipped one.</summary>
    public static string DefaultClassifierPath => File.Exists(PersonalClassifierPath)
        ? PersonalClassifierPath : Path.Combine(ModelDirectory, "hey_hearly.bin");

    public static bool Installed => File.Exists(Path.Combine(ModelDirectory, "melspectrogram.onnx")) &&
                                    File.Exists(Path.Combine(ModelDirectory, "embedding_model.onnx")) &&
                                    File.Exists(DefaultClassifierPath);

    public HeyHearlyModel(string? classifierPath = null, string? modelDirectory = null)
    {
        modelDirectory ??= ModelDirectory;
        ClassifierPath = classifierPath ?? DefaultClassifierPath;
        _options = new SessionOptions
        {
            IntraOpNumThreads = 1, InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
        };
        _options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        _options.AddSessionConfigEntry("session.inter_op.allow_spinning", "0");
        _mel = new InferenceSession(Path.Combine(modelDirectory, "melspectrogram.onnx"), _options);
        _embedding = new InferenceSession(Path.Combine(modelDirectory, "embedding_model.onnx"), _options);
        _audioValue = OrtValue.CreateTensorValueFromMemory(_audio, [1, MelContext]);
        _melValue = OrtValue.CreateTensorValueFromMemory(_melBuffer, [1, MelWindow, MelBands, 1]);

        var bytes = File.ReadAllBytes(ClassifierPath);
        if (bytes.Length < 16 || bytes[0] != 'H' || bytes[1] != 'W' || bytes[2] != 'W' || bytes[3] != '1')
            throw new InvalidDataException("Not a Hearly wake classifier: " + ClassifierPath);
        int inputs = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
        _hidden = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8));
        TrainedThreshold = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(12));
        if (inputs != Window * EmbeddingSize || _hidden is < 1 or > 1024 ||
            bytes.Length != 16 + 4 * (inputs * _hidden + _hidden + _hidden + 1))
            throw new InvalidDataException("Wake classifier has an unexpected shape: " + ClassifierPath);
        int at = 16;
        float[] Read(int count)
        {
            var values = new float[count];
            for (int i = 0; i < count; i++, at += 4) values[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(at));
            return values;
        }
        _w1 = Read(inputs * _hidden);
        _b1 = Read(_hidden);
        _w2 = Read(_hidden);
        _b2 = Read(1)[0];
        _hiddenValues = new float[_hidden];
        Reset();
    }

    /// <summary>Clears all history (as after a gap in the audio).</summary>
    public void Reset()
    {
        Array.Clear(_audio);
        Array.Fill(_melBuffer, 1f); // openWakeWord starts its mel buffer with ones
        Array.Clear(_embeddings);
    }

    /// <summary>Feeds one 80 ms step (1280 samples) and returns the "Hey Hearly" probability for the last 1.28 s.</summary>
    public float Process(ReadOnlySpan<short> step)
    {
        if (step.Length != StepSamples) throw new ArgumentException($"Exactly {StepSamples} samples required.", nameof(step));
        Array.Copy(_audio, StepSamples, _audio, 0, MelContext - StepSamples);
        for (int i = 0; i < StepSamples; i++) _audio[MelContext - StepSamples + i] = step[i];

        using (var mel = _mel.Run(_run, ["input"], [_audioValue], ["output"]))
        {
            var frames = mel[0].GetTensorDataAsSpan<float>();
            int added = frames.Length / MelBands;
            if (added is < 1 or > MelWindow) throw new InvalidOperationException("Unexpected melspectrogram output.");
            Array.Copy(_melBuffer, added * MelBands, _melBuffer, 0, (MelWindow - added) * MelBands);
            for (int i = 0; i < frames.Length; i++) _melBuffer[(MelWindow - added) * MelBands + i] = frames[i] / 10f + 2f;
        }
        Array.Copy(_embeddings, EmbeddingSize, _embeddings, 0, (Window - 1) * EmbeddingSize);
        using (var embedding = _embedding.Run(_run, ["input_1"], [_melValue], ["conv2d_19"]))
            embedding[0].GetTensorDataAsSpan<float>().CopyTo(_embeddings.AsSpan((Window - 1) * EmbeddingSize));
        return Classify(_embeddings);
    }

    private float Classify(float[] x)
    {
        for (int h = 0; h < _hidden; h++) _hiddenValues[h] = _b1[h];
        for (int i = 0; i < x.Length; i++)
        {
            float value = x[i];
            if (value == 0) continue;
            int row = i * _hidden;
            for (int h = 0; h < _hidden; h++) _hiddenValues[h] += value * _w1[row + h];
        }
        float z = _b2;
        for (int h = 0; h < _hidden; h++) z += MathF.Max(0, _hiddenValues[h]) * _w2[h];
        return 1f / (1f + MathF.Exp(-z));
    }

    public void Dispose()
    {
        _audioValue.Dispose();
        _melValue.Dispose();
        _run.Dispose();
        _mel.Dispose();
        _embedding.Dispose();
        _options.Dispose();
    }
}
