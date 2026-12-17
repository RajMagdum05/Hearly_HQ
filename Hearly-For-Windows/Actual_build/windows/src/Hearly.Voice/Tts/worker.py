"""Local TTS child for Hearly.Voice. One engine per process: --engine chatterbox | kokoro.

stdin  : one JSON object per line: {"text": "...", "lang": "en" | "hi"}
stdout : one JSON object per line: {"engine", "sampleRate", "seconds", "synthMs", "wav" (base64 PCM16 WAV), "words"}
         or {"error": "..."}. The first line is {"ready": true, "engine", "loadMs", "device"} once the model is loaded.
Libraries that print are redirected to stderr so stdout carries only protocol lines.
"""
import argparse
import base64
import io
import json
import os
from pathlib import Path
import sys
import time
import wave

os.environ.setdefault("HF_HUB_DISABLE_TELEMETRY", "1")
os.environ.setdefault("TOKENIZERS_PARALLELISM", "false")

PROTOCOL = sys.stdout
sys.stdout = sys.stderr

MAX_CHARS = 1200


def reply(obj):
    PROTOCOL.write(json.dumps(obj, ensure_ascii=False) + "\n")
    PROTOCOL.flush()


def to_wav(samples, rate):
    import numpy as np

    pcm = np.clip(np.asarray(samples, dtype=np.float32).reshape(-1), -1.0, 1.0)
    data = (pcm * 32767.0).astype("<i2").tobytes()
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(rate)
        w.writeframes(data)
    return buf.getvalue(), len(pcm) / rate


class Chatterbox:
    """Chatterbox Multilingual (one model for English and Hindi)."""

    name = "chatterbox"

    def __init__(self, device):
        from chatterbox.mtl_tts import ChatterboxMultilingualTTS

        self.model = ChatterboxMultilingualTTS.from_pretrained(device=device)
        self.rate = self.model.sr

    def speak(self, text, lang):
        import torch

        with torch.inference_mode():
            wav = self.model.generate(text, language_id=lang)
        return wav.squeeze(0).detach().cpu().numpy(), []


class Kokoro:
    """Offline CPU ONNX voice, using the English or Hindi voice from the local bundle."""

    name = "kokoro"
    VOICES = {"en": ("en-us", "af_heart"), "hi": ("hi", "hf_alpha")}

    def __init__(self, device):
        import onnxruntime as ort
        from kokoro_onnx import Kokoro as OnnxKokoro

        configured = os.environ.get("HEARLY_KOKORO_MODELS")
        folder = Path(configured) if configured else next(
            (parent / "Models" / "TTS" / "kokoro-onnx"
             for parent in Path(__file__).resolve().parents
             if (parent / "Models" / "TTS" / "kokoro-onnx" / "voices-v1.0.bin").is_file()),
            None,
        )
        if folder is None:
            raise RuntimeError("Centralized Kokoro model folder is missing.")
        model = folder / "v11-kokoro-v1.0.int8.onnx"
        if not model.is_file():
            model = folder / "v11-kokoro-v1.0.onnx"
        options = ort.SessionOptions()
        options.intra_op_num_threads = min(4, os.cpu_count() or 1)
        options.inter_op_num_threads = 1
        options.add_session_config_entry("session.intra_op.allow_spinning", "0")
        session = ort.InferenceSession(str(model), options, providers=["CPUExecutionProvider"])
        self.model = OnnxKokoro.from_session(session, str(folder / "voices-v1.0.bin"))
        self.rate = 24000
        self.model_path = str(model)

    def speak(self, text, lang):
        language, voice = self.VOICES[lang]
        audio, self.rate = self.model.create(text, voice=voice, lang=language)
        return audio, []


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--engine", choices=["chatterbox", "kokoro"], required=True)
    parser.add_argument("--device", default=None)
    args = parser.parse_args()

    device = "cpu"
    if args.engine == "chatterbox":
        import torch
        torch.set_num_threads(min(4, os.cpu_count() or 1))
        device = args.device or ("cuda" if torch.cuda.is_available() else "cpu")
    started = time.perf_counter()
    try:
        engine = Chatterbox(device) if args.engine == "chatterbox" else Kokoro(device)
    except Exception as exc:  # report load failure so the host can fall back
        reply({"error": f"{args.engine} failed to load: {exc}"})
        return 1
    reply({"ready": True, "engine": engine.name, "device": device,
           "loadMs": round((time.perf_counter() - started) * 1000),
           "python": sys.executable, "modelPath": getattr(engine, "model_path", os.environ.get("HF_HOME"))})

    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        try:
            request = json.loads(line)
            text = str(request.get("text", "")).strip()
            lang = request.get("lang", "en")
            if not text or len(text) > MAX_CHARS:
                reply({"error": f"Text must be 1-{MAX_CHARS} characters."})
                continue
            if lang not in ("en", "hi"):
                reply({"error": f"Unsupported language {lang!r}."})
                continue
            t0 = time.perf_counter()
            samples, words = engine.speak(text, lang)
            if device == "cuda":
                torch.cuda.synchronize()
            synth_ms = round((time.perf_counter() - t0) * 1000)
            if len(samples) == 0:
                reply({"error": "The engine produced no audio."})
                continue
            wav, seconds = to_wav(samples, engine.rate)
            reply({"engine": engine.name, "sampleRate": engine.rate, "seconds": round(seconds, 3),
                   "synthMs": synth_ms, "words": words, "wav": base64.b64encode(wav).decode("ascii")})
        except Exception as exc:
            reply({"error": f"{type(exc).__name__}: {exc}"})
    return 0


if __name__ == "__main__":
    sys.exit(main())
