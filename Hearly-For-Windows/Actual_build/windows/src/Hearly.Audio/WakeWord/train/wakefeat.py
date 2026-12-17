"""openWakeWord feature pipeline (melspectrogram.onnx -> embedding_model.onnx), streamed exactly the way the
C# KeywordSpotter streams it: 1280-sample (80 ms) steps, mel of the last 1760 samples, one 96-d embedding per step
from the last 76 mel frames. Audio is float32 in int16 units (as openWakeWord expects)."""
import os
from pathlib import Path
import wave
import numpy as np, onnxruntime as ort

HERE = Path(__file__).parent
MODELS = Path(os.environ.get("HEARLY_WAKE_MODELS") or HERE / "models")
STEP, MEL_CONTEXT, MEL_WINDOW, WINDOW = 1280, 1760, 76, 16
_opts = ort.SessionOptions(); _opts.intra_op_num_threads = 1; _opts.inter_op_num_threads = 1
MEL = ort.InferenceSession(str(MODELS / "melspectrogram.onnx"), _opts, providers=["CPUExecutionProvider"])
EMB = ort.InferenceSession(str(MODELS / "embedding_model.onnx"), _opts, providers=["CPUExecutionProvider"])


def load(path):
    """Any WAV (or FLAC when soundfile is installed) -> 16 kHz mono float32 -1..1."""
    try:
        import soundfile as sf
        audio, rate = sf.read(str(path), dtype="float32", always_2d=True)
    except ImportError:
        with wave.open(str(path)) as w:
            rate, ch, width = w.getframerate(), w.getnchannels(), w.getsampwidth()
            raw = w.readframes(w.getnframes())
        kind = {1: np.uint8, 2: "<i2", 4: "<i4"}[width]
        audio = np.frombuffer(raw, kind).astype(np.float32).reshape(-1, ch)
        audio = (audio - 128) / 128 if width == 1 else audio / float(2 ** (8 * width - 1))
    audio = audio.mean(axis=1)
    return resample(audio, rate, 16000)


def resample(audio, src, dst):
    if src == dst or len(audio) == 0:
        return audio.astype(np.float32)
    n = int(round(len(audio) * dst / src))
    if dst < src:  # crude anti-alias: moving average over the decimation ratio
        k = int(np.ceil(src / dst))
        audio = np.convolve(audio, np.ones(k) / k, mode="same")
    return np.interp(np.linspace(0, len(audio) - 1, n), np.arange(len(audio)), audio).astype(np.float32)


def mel_frames(audio_i16):
    out = MEL.run(None, {MEL.get_inputs()[0].name: audio_i16[None, :].astype(np.float32)})[0]
    return np.squeeze(out) / 10 + 2  # (frames, 32)


def embeddings(audio):
    """audio -1..1 float -> (steps, 96): embedding after each 80 ms step (streaming, zero history)."""
    x = np.clip(audio, -1, 1) * 32767
    steps = len(x) // STEP
    x = np.concatenate([np.zeros(MEL_CONTEXT - STEP, np.float32), x[: steps * STEP]])
    # Mel frames are local, so the whole signal at once equals the per-step mel of the last 1760 samples.
    mels = [mel_frames(x[i * STEP: i * STEP + MEL_CONTEXT]) for i in range(steps)]
    if not mels:
        return np.zeros((0, 96), np.float32)
    per = mels[0].shape[0]
    buf = np.concatenate([np.ones((MEL_WINDOW, 32), np.float32)] + mels)
    wins = np.stack([buf[(i + 1) * per: (i + 1) * per + MEL_WINDOW] for i in range(steps)])
    out = []
    for b in range(0, len(wins), 256):
        out.append(EMB.run(None, {EMB.get_inputs()[0].name: wins[b:b + 256, :, :, None]})[0].reshape(-1, 96))
    return np.concatenate(out)


def windows(emb):
    """(steps, 96) -> (steps-15, 16, 96); row i ends at step i+15."""
    if len(emb) < WINDOW:
        return np.zeros((0, WINDOW, 96), np.float32)
    return np.lib.stride_tricks.sliding_window_view(emb, (WINDOW, 96))[:, 0]
