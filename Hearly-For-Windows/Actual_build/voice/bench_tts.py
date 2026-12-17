"""Benchmark Hearly's TTS worker (the same worker.py Hearly runs) for Chatterbox and Kokoro.

Usage: .venv\\Scripts\\python.exe bench_tts.py [--device cuda|cpu]
Writes WAVs and results.json to bench-out\\<device>\\.
"""
import argparse
import base64
import json
import statistics
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
WORKER = HERE.parent / "windows" / "src" / "Hearly.Voice" / "Tts" / "worker.py"

SENTENCES = {
    "english": ("en", [
        "The sliding window keeps two pointers and moves the right one forward.",
        "When the sum is too large, we shrink the window from the left.",
        "This loop runs once per element, so the whole thing is linear time.",
        "Look at line twelve: the index starts at zero, not one.",
        "In the meeting, they agreed to ship the beta on Friday.",
    ]),
    "hinglish": ("hi", [
        "Yeh sliding window do pointers rakhta hai, aur right wala aage badhta hai.",
        "Agar sum zyada ho jaye, toh window ko left se chhota karo.",
        "Yeh loop har element pe ek baar chalta hai, isliye time linear hai.",
        "Line twelve dekho, index zero se start hota hai, one se nahi.",
        "Meeting mein decide hua ki beta Friday ko ship karenge.",
    ]),
    "hindi_devanagari": ("hi", [
        "यह स्लाइडिंग विंडो दो पॉइंटर रखता है और दायाँ पॉइंटर आगे बढ़ता है।",
        "अगर योग ज़्यादा हो जाए, तो विंडो को बाईं ओर से छोटा करो।",
    ]),
}


def gpu_used_mb():
    try:
        out = subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
                             capture_output=True, text=True, timeout=10).stdout
        return int(out.strip().splitlines()[0])
    except Exception:
        return None


def run_engine(engine, device, out_dir):
    before = gpu_used_mb()
    t0 = time.perf_counter()
    proc = subprocess.Popen([sys.executable, "-B", "-u", str(WORKER), "--engine", engine, "--device", device],
                            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                            text=True, encoding="utf-8")
    ready = json.loads(proc.stdout.readline())
    if "error" in ready:
        return {"engine": engine, "error": ready["error"]}
    cold_start_s = time.perf_counter() - t0

    def ask(text, lang):
        proc.stdin.write(json.dumps({"text": text, "lang": lang}, ensure_ascii=False) + "\n")
        proc.stdin.flush()
        return json.loads(proc.stdout.readline())

    warm = ask("Warm up.", "en")  # first call compiles kernels; reported separately
    result = {"engine": engine, "device": device, "processStartAndLoadS": round(cold_start_s, 2),
              "modelLoadMs": ready["loadMs"], "warmupMs": warm.get("synthMs"), "sets": {}}
    for set_name, (lang, sentences) in SENTENCES.items():
        rows = []
        for i, text in enumerate(sentences):
            wall = time.perf_counter()
            r = ask(text, lang)
            wall_ms = round((time.perf_counter() - wall) * 1000)
            if "error" in r:
                rows.append({"text": text, "error": r["error"]})
                continue
            wav_path = out_dir / f"{engine}_{set_name}_{i + 1}.wav"
            wav_path.write_bytes(base64.b64decode(r["wav"]))
            rows.append({"text": text, "synthMs": r["synthMs"], "roundTripMs": wall_ms, "audioS": r["seconds"],
                         "rtf": round(r["synthMs"] / 1000 / r["seconds"], 3), "wordTimes": len(r["words"]),
                         "wav": wav_path.name})
        ok = [x for x in rows if "error" not in x]
        result["sets"][set_name] = {
            "lang": lang, "rows": rows,
            "medianSynthMs": round(statistics.median(x["synthMs"] for x in ok)) if ok else None,
            "medianRtf": round(statistics.median(x["rtf"] for x in ok), 3) if ok else None,
            "errors": len(rows) - len(ok),
        }
    after = gpu_used_mb()
    result["gpuMbDelta"] = (after - before) if (after is not None and before is not None and device == "cuda") else None
    proc.stdin.close()
    proc.wait(timeout=60)
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--device", default="cuda")
    parser.add_argument("--engines", default="chatterbox,kokoro")
    args = parser.parse_args()
    out_dir = HERE / "bench-out" / args.device
    out_dir.mkdir(parents=True, exist_ok=True)
    results = [run_engine(e, args.device, out_dir) for e in args.engines.split(",")]
    (out_dir / "results.json").write_text(json.dumps(results, indent=2, ensure_ascii=False), encoding="utf-8")
    for r in results:
        if "error" in r:
            print(f"{r['engine']}: ERROR {r['error']}")
            continue
        print(f"\n{r['engine']} on {r['device']}: load {r['processStartAndLoadS']}s, warmup {r['warmupMs']}ms, "
              f"GPU +{r['gpuMbDelta']} MB")
        for name, s in r["sets"].items():
            print(f"  {name:17} median {s['medianSynthMs']} ms/sentence, RTF {s['medianRtf']}, errors {s['errors']}")
            for row in s["rows"]:
                if "error" in row:
                    print(f"     ERR {row['error'][:100]}")
                else:
                    print(f"     {row['synthMs']:>6} ms  {row['audioS']:>5}s audio  words={row['wordTimes']}")


if __name__ == "__main__":
    main()
