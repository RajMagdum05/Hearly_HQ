"""Offline CPU STT child. stdin = uint32 PCM byte count, uint8 route (high bit resets context), mono PCM16LE."""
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

# Even fallback paths in model/tokenizer libraries must stay offline.
os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"


# Avoid busy waiting and per-thread scratch pools on machines under memory pressure.
os.environ["OMP_WAIT_POLICY"] = "PASSIVE"
os.environ["MKL_DISABLE_FAST_MM"] = "1"
os.environ["OPENBLAS_NUM_THREADS"] = "1"


class Engine:
    def __init__(self):
        self.models = {}
        self.last_route = None
        self.last_detected = 0.0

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

        # frombuffer aliases the erasable input. The only owned signal copy is this float array.
        audio = np.frombuffer(pcm, dtype="<i2").astype(np.float32)
        try:
            audio *= 1 / 32768
            start = time.perf_counter()
            language, confidence, candidates = self.model(BASE).detect_language(audio=audio)
            detected = time.perf_counter()
            # Whisper can confuse short Hindi continuations with Urdu. Use only
            # recent high-confidence speech from the same stream for ambiguous tails.
            route = {1: "en", 2: "hi"}.get(mode)
            if not route:
                route = language if language in ("en", "hi") and confidence >= 0.5 else None
                if not route and detected - self.last_detected <= 35 and len(audio) <= 6 * SAMPLE_RATE:
                    scores = dict(candidates)
                    if self.last_route == "hi" and language == "ur":
                        route = "hi"
                    elif self.last_route and scores.get(self.last_route, 0) >= 0.2:
                        route = self.last_route
                if route and route == language and confidence >= 0.5:
                    self.last_route = route
                    self.last_detected = detected
            model = {"en": BASE, "hi": SWIFT}.get(route)
            result = dict(language=language, confidence=float(confidence), model=model, segments=[],
                          detectionSeconds=detected - start)
            if model is None:
                result["rejected"] = True
                result["error"] = ("Uncertain spoken language" if confidence < 0.5
                                   else f"Unsupported spoken language: {language}")
                return result
            segments, _ = self.model(model).transcribe(
                audio, language="en", task="transcribe", beam_size=1, temperature=0.0,
                vad_filter=False, condition_on_previous_text=False,
            )
            duration = len(audio) / SAMPLE_RATE
            for segment in segments:
                begin = max(0.0, min(segment.start, duration))
                end = min(segment.end, duration)
                text = segment.text.strip()
                if text and end > begin:
                    result["segments"].append(dict(start=begin, end=end, text=text))
            result["decodeSeconds"] = time.perf_counter() - detected
            return result
        finally:
            audio.fill(0)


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
        if (mode & 0x7f) > 2 or size <= 0 or size > MAX_BYTES or size % 2:
            raise ValueError("Invalid PCM frame")
        pcm = bytearray(size)
        try:
            read_into(source, pcm)
            if mode & 0x80:
                engine.last_route = None
            result = engine.transcribe(pcm, mode & 0x7f)
        except EOFError:
            raise
        except Exception as exc:
            result = dict(error=f"{type(exc).__name__}: {exc}", segments=[])
        finally:
            pcm[:] = bytes(size)
        output.write(json.dumps(result, ensure_ascii=True, allow_nan=False).encode("ascii") + b"\n")
        output.flush()


if __name__ == "__main__":
    serve(Engine(), sys.stdin.buffer, sys.stdout.buffer)
