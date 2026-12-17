"""Offline CPU STT child for the user's own voice (spoken questions and the wake-word check).
Separate from worker.py, which transcribes laptop audio: its own process, its own loaded models.
stdin = uint32 PCM byte count, uint8 mode, mono 16 kHz PCM16LE. stdout = one JSON line per request.
Modes: 0 question, language detected (English or Hindi/Hinglish; anything unsure is treated as English),
1 question in English, 2 question in Hindi/Hinglish, 3 wake check (English, no language detection),
4 wake check with the "Hearly" spelling hint (only when the Windows recognizer already leaned to the wake phrase:
the hint alone turned ordinary short speech such as "Pay the yearly fee" into "Hearly")."""
import json
import os
from pathlib import Path
import struct
import sys
import time

BASE = "Systran/faster-whisper-base"
SWIFT = "MSpider3/whisper-hindi2hinglish-swift-ct2"
SAMPLE_RATE = 16000
MAX_BYTES = SAMPLE_RATE * 2 * 60
WAKE_MAX_BYTES = SAMPLE_RATE * 2 * 3
# Tells the decoder how the made-up name is spelled, so "Hearly" is not written as "here" or "early" (mode 4).
WAKE_PROMPT = "Hearly. Hey Hearly. Hey Hearly, listen."

os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
os.environ["OMP_WAIT_POLICY"] = "PASSIVE"
os.environ["MKL_DISABLE_FAST_MM"] = "1"
os.environ["OPENBLAS_NUM_THREADS"] = "1"


class Engine:
    def __init__(self):
        self.models = {}

    def model(self, name):
        from faster_whisper import WhisperModel
        from huggingface_hub import hf_hub_download

        if name not in self.models:
            override = "HEARLY_STT_BASE" if name == BASE else "HEARLY_STT_SWIFT"
            configured = os.environ.get(override)
            model_folder = "base" if name == BASE else "hindi-hinglish"
            local_model = next(
                (parent / "Models" / "STT" / model_folder
                 for parent in Path(__file__).resolve().parents
                 if (parent / "Models" / "STT" / model_folder / "model.bin").is_file()),
                None,
            )
            local = configured or (str(local_model) if local_model else str(Path(
                hf_hub_download(name, "model.bin", local_files_only=True)
            ).parent))
            if not (Path(local) / "tokenizer.json").is_file():
                raise RuntimeError(f"Missing local tokenizer for {name}")
            self.models[name] = WhisperModel(
                local, device="cpu", compute_type="int8", cpu_threads=min(4, os.cpu_count() or 1),
                num_workers=1, local_files_only=True,
            )
        return self.models[name]

    def transcribe(self, pcm, mode):
        import numpy as np

        audio = np.frombuffer(pcm, dtype="<i2").astype(np.float32)
        try:
            audio *= 1 / 32768
            start = time.perf_counter()
            if mode in (3, 4):
                return self.segments(BASE, audio, dict(language="en", confidence=1.0, model=BASE), start,
                                     initial_prompt=WAKE_PROMPT if mode == 4 else None, without_timestamps=True)
            language, confidence = {1: ("en", 1.0), 2: ("hi", 1.0)}.get(mode, (None, 0.0))
            if language is None:
                language, confidence, _ = self.model(BASE).detect_language(audio=audio)
                # Accented English is often scored below 0.5 or as a neighbouring language. A spoken
                # question is never refused for that: Hindi or Urdu goes to the Hindi / Hinglish model, the rest
                # to English.
                language = "hi" if language in ("hi", "ur") else "en"
            model = SWIFT if language == "hi" else BASE
            return self.segments(model, audio, dict(language=language, confidence=float(confidence), model=model), start)
        finally:
            audio.fill(0)

    def segments(self, name, audio, result, start, **options):
        segments, _ = self.model(name).transcribe(
            audio, language="en", task="transcribe", beam_size=1, temperature=0.0,
            vad_filter=False, condition_on_previous_text=False, **options,
        )
        duration = len(audio) / SAMPLE_RATE
        result["segments"] = []
        for segment in segments:
            text = segment.text.strip()
            begin, end = max(0.0, min(segment.start, duration)), min(segment.end, duration)
            if text and end > begin:
                result["segments"].append(dict(start=begin, end=end, text=text))
        result["seconds"] = time.perf_counter() - start
        return result


def read_into(stream, buffer):
    view = memoryview(buffer)
    while view:
        count = stream.readinto(view)
        if not count:
            raise EOFError("Truncated PCM frame")
        view = view[count:]


def serve(engine, source, output):
    while True:
        header = source.read(5)
        if not header:
            return
        if len(header) != 5:
            raise EOFError("Truncated STT header")
        size, mode = struct.unpack("<IB", header)
        if mode > 4 or size <= 0 or size > (WAKE_MAX_BYTES if mode >= 3 else MAX_BYTES) or size % 2:
            raise ValueError("Invalid PCM frame")
        pcm = bytearray(size)
        try:
            read_into(source, pcm)
            result = engine.transcribe(pcm, mode)
        except EOFError:
            raise
        except Exception as exc:
            result = dict(error=f"{type(exc).__name__}: {exc}", segments=[])
        finally:
            pcm[:] = bytes(size)
        output.write(json.dumps(result, ensure_ascii=True, allow_nan=False).encode("ascii") + b"\n")
        output.flush()


if __name__ == "__main__":
    engine = Engine()
    # Load the English model and run one tiny decode now, so the first wake check is not slow.
    engine.transcribe(bytes(SAMPLE_RATE // 2 * 2), 3)
    serve(engine, sys.stdin.buffer, sys.stdout.buffer)
