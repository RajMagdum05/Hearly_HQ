"""Replay ten minutes of each labelled demo language through the offline CPU worker.

This sends PCM frames to the worker protocol in memory as fast as it can respond. It measures
inference throughput and routing, independently of Windows playback and VAD.
"""
import argparse
import csv
import importlib.util
import io
import json
import math
import os
from pathlib import Path
import struct

import sys
import time
import wave

from stt_acceptance import FIXTURES, SWIFT

RATE = 32000  # bytes per second, mono PCM signed 16-bit at 16 kHz
CLIPS = {
    "hindi": ["speech_extra_hi_1", "speech_extra_hi_2"],
    "hinglish": ["speech_extra_hinglish_1", "speech_extra_hinglish_2"],
}


def read_clip(name):
    with wave.open(str(FIXTURES / (name + ".wav")), "rb") as wav:
        if (wav.getframerate(), wav.getnchannels(), wav.getsampwidth()) != (16000, 1, 2):
            raise ValueError(f"Unexpected PCM format for {name}")
        return wav.readframes(wav.getnframes())


def benchmark(worker_module, language, target_seconds, output, file):
    demo = [read_clip(name) for name in CLIPS[language]]
    chunk = b"".join([demo[0], bytes(int(RATE * 0.25)), demo[1]])
    duration = len(chunk) / RATE
    samples, empty, failures, bad_timestamps, wrong_model = [], 0, 0, 0, 0
    cpu_started = time.process_time()
    count = math.ceil(target_seconds / duration)
    span = 0.0
    engine = worker_module.Engine()
    for index in range(count):
        current = chunk if index < count - 1 else chunk[:round((target_seconds - span) * RATE / 2) * 2]
        audio_s = len(current) / RATE
        began = time.perf_counter()
        framed = io.BytesIO()
        framed.write(struct.pack("<IB", len(current), 0))
        framed.write(current)
        framed.seek(0)
        out = io.BytesIO()
        try:
            worker_module.serve(engine, framed, out)
            result = json.loads(out.getvalue())
        finally:
            with framed.getbuffer() as owned:
                owned[:] = bytes(len(owned))
        elapsed = time.perf_counter() - began
        segments = result.get("segments", [])
        has_text = any(part.get("text", "").strip() for part in segments)
        error = result.get("error")
        valid = all(0 <= part["start"] < part["end"] <= audio_s + .001 for part in segments)
        failures += bool(error)
        bad_timestamps += not valid
        empty += not has_text
        wrong_model += result.get("model") != SWIFT
        samples.append(elapsed)
        span += audio_s
        output.writerow([language, index + 1, round(audio_s, 4), round(elapsed, 4),
                         result.get("model"), result.get("language"), len(segments),
                         valid, error or ""])
        file.flush()
        if index == 0 or (index + 1) % 8 == 0 or index + 1 == count:
            print(f"{language}: {index+1}/{count} chunks, {span:.1f} s of demo audio", flush=True)
    summary = {
        "language": language, "audio_seconds": round(span, 3), "chunks": count,
        "inference_seconds": round(sum(samples), 3),
        "cpu_seconds": round(time.process_time() - cpu_started, 3), "rtf": round(sum(samples) / span, 3),
        "cold_seconds": round(samples[0], 3),
        "warm_p90_seconds": round(sorted(samples[1:] or samples)[math.ceil(.9 * max(1, count - 1))-1], 3),
        "empty_chunks": empty, "worker_errors": failures,
        "invalid_timestamp_chunks": bad_timestamps, "wrong_model_chunks": wrong_model,
    }
    print(json.dumps(summary), flush=True)
    return not (empty or failures or bad_timestamps or wrong_model)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("worker")
    parser.add_argument("csv_path", type=Path)
    parser.add_argument("--seconds", type=int, default=600)
    args = parser.parse_args()
    if args.seconds < 10:
        parser.error("--seconds must be at least 10")
    os.environ.update(HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1", PYTHONDONTWRITEBYTECODE="1")

    def prohibit_external_operations(event, _):
        if event in {"socket.connect", "socket.getaddrinfo", "socket.sendto", "subprocess.Popen", "os.system"}:
            raise RuntimeError(f"Offline demo blocked {event}")

    sys.addaudithook(prohibit_external_operations)
    spec = importlib.util.spec_from_file_location("hearly_offline_worker", args.worker)
    worker = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(worker)
    with args.csv_path.open("w", encoding="utf-8", newline="") as file:
        writer = csv.writer(file)
        writer.writerow(["language", "chunk", "audio_seconds", "inference_seconds",
                         "model", "detected", "segments", "valid_timestamps", "error"])
        outcomes = [benchmark(worker, label, args.seconds, writer, file) for label in CLIPS]
    raise SystemExit(0 if all(outcomes) else 1)

