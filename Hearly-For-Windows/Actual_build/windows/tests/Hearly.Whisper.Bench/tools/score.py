"""Scores results/matrix.jsonl: word error rate vs the known TTS text (en/hi/mr). Hinglish is romanized in the
reference but Whisper answers in Devanagari, so it gets no WER (read the transcripts instead).
Usage: python score.py results/matrix.jsonl clips/refs.json"""
import json, re, sys, collections, statistics as st


def norm(t):
    t = t.lower()
    t = re.sub(r"[^\w\s]|_", " ", t)
    return t.split()


def wer(ref, hyp):
    r, h = norm(ref), norm(hyp)
    d = list(range(len(h) + 1))
    for i in range(1, len(r) + 1):
        p, d[0] = d[0], i
        for j in range(1, len(h) + 1):
            p, d[j] = d[j], min(d[j] + 1, d[j - 1] + 1, p + (r[i - 1] != h[j - 1]))
    return d[len(h)] / max(1, len(r))


rows = [json.loads(l) for l in open(sys.argv[1], encoding="utf-8-sig") if l.strip()]
refs = json.load(open(sys.argv[2], encoding="utf-8"))
print("| model | thr | clip | audio s | warm s | RTF | peak MiB | WER | det.lang |")
print("|---|---|---|---|---|---|---|---|---|")
for r in rows:
    tag = r["tag"]
    w = ""
    if tag.startswith("tts-") and not tag.startswith("tts-hg"):
        key = "_".join(tag.split("-")[1:])
        key = f"{key.split('_')[0]}_{key.split('_')[1]}s"
        w = f"{wer(refs[key]['text'], r['text']) * 100:.0f}%"
    r["wer"] = w
    print(f"| {r['model'][5:-4]} | {r['threads']} | {tag} | {r['audioSec']} | {r['warm']} | {r['rtf']} | {r['peakMiB']:.0f} | {w} | {r.get('lang','')} |")
json.dump(rows, open(sys.argv[1].replace(".jsonl", "_scored.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
