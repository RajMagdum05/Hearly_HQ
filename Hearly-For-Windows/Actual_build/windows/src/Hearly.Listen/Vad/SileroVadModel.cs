using Microsoft.ML.OnnxRuntime;

namespace Hearly.Listen.Vad;

/// <summary>
/// Thin stateful wrapper over Silero VAD (16 kHz, op15 ONNX). One instance = one audio stream.
/// Feed exactly <see cref="WindowSamples"/> samples (32 ms) at a time; each call returns the speech
/// probability for that window. CPU only, single thread, no network, no files written.
/// Not thread-safe.
/// </summary>
public sealed class SileroVadModel : IDisposable
{
    public const int SampleRate = 16000;
    public const int WindowSamples = 512;          // 32 ms
    public const int ContextSamples = 64;          // Silero prepends the tail of the previous window
    private const int StateSize = 2 * 1 * 128;

    private readonly InferenceSession _session;
    private readonly SessionOptions _options;
    private readonly float[] _input = new float[ContextSamples + WindowSamples];
    private float[] _state = new float[StateSize];
    private float[] _nextState = new float[StateSize];
    private readonly float[] _output = new float[1];
    private readonly long[] _sr = [SampleRate];
    private readonly OrtValue _inputValue, _srValue;
    private readonly OrtValue _outputValue;
    private OrtValue _stateValue, _nextStateValue;
    private readonly RunOptions _runOptions = new();
    private static readonly string[] InputNames = ["input", "state", "sr"];
    private static readonly string[] OutputNames = ["output", "stateN"];

    public SileroVadModel(string? modelPath = null)
    {
        modelPath ??= DefaultModelPath;
        _options = new SessionOptions
        {
            IntraOpNumThreads = 1,
            InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
        };
        // Do not busy-spin worker threads between calls: keeps idle CPU near zero on laptops.
        _options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        _options.AddSessionConfigEntry("session.inter_op.allow_spinning", "0");
        _session = new InferenceSession(modelPath, _options);

        _inputValue = OrtValue.CreateTensorValueFromMemory(_input, [1, _input.Length]);
        _srValue = OrtValue.CreateTensorValueFromMemory(_sr, Array.Empty<long>());
        _outputValue = OrtValue.CreateTensorValueFromMemory(_output, [1, 1]);
        _stateValue = OrtValue.CreateTensorValueFromMemory(_state, [2, 1, 128]);
        _nextStateValue = OrtValue.CreateTensorValueFromMemory(_nextState, [2, 1, 128]);
    }

    public static string DefaultModelPath =>
        Path.Combine(AppContext.BaseDirectory, "models", "silero_vad_16k_op15.onnx");

    /// <summary>Clears recurrent state and context. Call after an audio discontinuity or a new source.</summary>
    public void Reset()
    {
        Array.Clear(_state);
        Array.Clear(_input);
    }

    /// <summary>Speech probability (0..1) for one 512-sample window of 16 kHz mono audio scaled to [-1, 1].</summary>
    public float Predict(ReadOnlySpan<float> window)
    {
        if (window.Length != WindowSamples)
            throw new ArgumentException($"Exactly {WindowSamples} samples required.", nameof(window));
        // Keep the last 64 samples of the previous window as context, then the new window.
        Array.Copy(_input, WindowSamples, _input, 0, ContextSamples);
        window.CopyTo(_input.AsSpan(ContextSamples));

        _session.Run(_runOptions, InputNames,
            [_inputValue, _stateValue, _srValue], OutputNames, [_outputValue, _nextStateValue]);
        // Swap state buffers (the run wrote the new state into _nextState).
        (_state, _nextState) = (_nextState, _state);
        (_stateValue, _nextStateValue) = (_nextStateValue, _stateValue);
        return _output[0];
    }

    public void Dispose()
    {
        _inputValue.Dispose();
        _srValue.Dispose();
        _outputValue.Dispose();
        _stateValue.Dispose();
        _nextStateValue.Dispose();
        _runOptions.Dispose();
        _session.Dispose();
        _options.Dispose();
    }
}
