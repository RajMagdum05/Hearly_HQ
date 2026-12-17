# Kokoro voice: speaks each line to a WAV and records when each word starts.
# usage: python tools/voice-kokoro.py <lines.json> <outdir>   (lines.json: [{ "id", "text" }])
# writes <outdir>/<id>.wav and <outdir>/<id>.json { dur, words: [[word, seconds], ...], ms }
import json, os, sys, time
import onnxruntime as ort
import soundfile as sf
from kokoro_onnx import Kokoro

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
VOICE_ROOT = os.environ.get('HEARLY_ANIMATION_VOICE_DIR', os.path.join(ROOT, 'voice'))
MODEL = os.path.join(VOICE_ROOT, 'models', 'v11-kokoro-v1.0.onnx')   # the export with phoneme durations
VOICES = os.path.join(VOICE_ROOT, 'models', 'voices-v1.0.bin')
VOICE = os.environ.get('HEARLY_VOICE', 'af_heart')
BREAKS = set(' ,.;:!?—…')


def word_starts(text, timings):
    """Phoneme timings -> one start time per word of the text."""
    words = text.split()
    groups, cur = [], None
    for t in timings:
        if t.phoneme in BREAKS:
            cur = None
            continue
        if cur is None:
            cur = t.start
            groups.append(cur)
    if not words:
        return []
    if not groups:
        return [[w, 0.0] for w in words]
    if len(groups) == len(words):
        return [[w, round(g, 3)] for w, g in zip(words, groups)]
    # numbers and symbols speak as several words: place each text word by its share of the line
    total = sum(len(w) for w in words)
    out, acc = [], 0
    for w in words:
        k = min(len(groups) - 1, int(round(acc / total * len(groups))))
        out.append([w, round(groups[k], 3)])
        acc += len(w) + 1
    return out


def main():
    lines = json.load(open(sys.argv[1], encoding='utf-8'))
    out = sys.argv[2]
    os.makedirs(out, exist_ok=True)
    so = ort.SessionOptions()
    so.intra_op_num_threads = int(os.environ.get('HEARLY_THREADS', '4'))
    k = Kokoro.from_session(ort.InferenceSession(MODEL, so, providers=['CPUExecutionProvider']), VOICES)
    for l in lines:
        t0 = time.time()
        audio, sr, tm = k.create_timed(l['text'], VOICE)
        ms = int((time.time() - t0) * 1000)
        sf.write(os.path.join(out, l['id'] + '.wav'), audio, sr)
        json.dump({'dur': round(len(audio) / sr, 3), 'words': word_starts(l['text'], tm), 'voice': VOICE, 'ms': ms},
                  open(os.path.join(out, l['id'] + '.json'), 'w', encoding='utf-8'))
        print(f"{l['id']} {len(audio) / sr:.1f}s audio in {ms / 1000:.1f}s", flush=True)


if __name__ == '__main__':
    main()
