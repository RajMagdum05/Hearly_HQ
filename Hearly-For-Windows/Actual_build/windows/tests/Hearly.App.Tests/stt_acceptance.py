"""Run the actual offline worker on the labelled teaching clips, including switches."""
import json
from pathlib import Path
import re
import struct
import subprocess
import sys
import time
import wave

FIXTURES = Path(__file__).resolve().parent.parent / "Hearly.Listen.Vad.Tests" / "fixtures"
BASE = "Systran/faster-whisper-base"
SWIFT = "MSpider3/whisper-hindi2hinglish-swift-ct2"
CASES = [
    ("speech_tts_en_0", BASE, "Today we will learn how a sliding window works in an array problem."),
    ("speech_extra_hi_1", SWIFT, None),
    ("speech_extra_hinglish_1", SWIFT, "Toh guys, aaj hum dekhenge ki sliding window kaise kaam karti hai, aur time complexity kaise reduce hoti hai."),
    ("speech_tts_en_1", BASE, "The loop adds the new element and subtracts the element that leaves the window."),
    ("speech_extra_hi_2", SWIFT, None),
    ("speech_extra_hinglish_2", SWIFT, "Yahan loop mein hum naya element add karte hain aur purana element subtract kar dete hain, samajh aaya?"),
    ("speech_tts_en_4", BASE, "Recursion means that a function calls itself until it reaches a base case."),
]


def words(text):
    return re.findall(r"\w+", text.casefold())


def distance(reference, hypothesis):
    row = list(range(len(hypothesis) + 1))
    for index, word in enumerate(reference, 1):
        updated = [index]
        for column, other in enumerate(hypothesis, 1):
            updated.append(min(row[column] + 1, updated[-1] + 1, row[column - 1] + (word != other)))
        row = updated
    return row[-1]


def request(worker, name, mode=0):
    with wave.open(str(FIXTURES / (name + ".wav"))) as wav:
        assert (wav.getframerate(), wav.getnchannels(), wav.getsampwidth()) == (16000, 1, 2)
        pcm = bytearray(wav.readframes(wav.getnframes()))
    start = time.perf_counter()
    try:
        worker.stdin.write(struct.pack("<IB", len(pcm), mode))
        worker.stdin.write(pcm)
        worker.stdin.flush()
    finally:
        pcm[:] = bytes(len(pcm))
    result = json.loads(worker.stdout.readline())
    elapsed = time.perf_counter() - start
    result.update(fixture=name, duration=len(pcm) / 32000, seconds=elapsed, rtf=elapsed * 32000 / len(pcm))
    return result


def check(worker):
    errors = []
    for name, model, reference in CASES:
        result = request(worker, name)
        segments = result["segments"]
        text = " ".join(s["text"] for s in segments)
        if reference:
            result["edits"] = distance(words(reference), words(text))
            result["referenceWords"] = len(words(reference))
        print(json.dumps(result, ensure_ascii=True), flush=True)
        if result.get("model") != model or not text or re.search(r"[\u0900-\u097f]", text):
            errors.append(name)
        if any(not 0 <= s["start"] < s["end"] <= result["duration"] for s in segments):
            errors.append(name + " timestamps")
    for name, mode, model in [("speech_extra_hi_1", 2, SWIFT), ("speech_tts_en_0", 1, BASE)]:
        result = request(worker, name, mode)
        print(json.dumps(dict(result, override=mode)), flush=True)
        if result.get("model") != model or not result["segments"]:
            errors.append(name + " override")
    if errors:
        raise RuntimeError(f"Routing or timing failures: {errors}")


if __name__ == "__main__":
    with subprocess.Popen([sys.executable, "-B", "-u", sys.argv[1]], stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE) as child:
        try:
            check(child)
        finally:
            child.stdin.close()
