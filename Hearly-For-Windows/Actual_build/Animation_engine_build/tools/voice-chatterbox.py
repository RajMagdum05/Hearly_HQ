# Chatterbox Multilingual voice: speaks each line to a WAV, then finds when each word starts
# by forced alignment (torchaudio MMS_FA), because Chatterbox gives no word times.
# usage: python tools/voice-chatterbox.py <lines.json> <outdir>   (lines.json: [{ "id", "text" }])
# writes <outdir>/<id>.wav and <outdir>/<id>.json { dur, words: [[word, seconds], ...], ms, align_ms }
import json, os, re, sys, time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
# C: is full on this PC: keep model downloads on R:
CACHE = os.path.join(os.path.dirname(os.path.dirname(ROOT)), 'Local', '.cache')
os.environ.setdefault('HF_HOME', os.path.join(CACHE, 'hf'))
os.environ.setdefault('TORCH_HOME', os.path.join(CACHE, 'torch'))

import torch
import torchaudio
import soundfile as sf

LANG = os.environ.get('HEARLY_LANG', 'en')
DEVICE = os.environ.get('HEARLY_DEVICE') or ('cuda' if torch.cuda.is_available() else 'cpu')

ONES = 'zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen'.split()
TENS = 'twenty thirty forty fifty sixty seventy eighty ninety'.split()


def say_int(n):
    if n < 20: return ONES[n]
    if n < 100: return TENS[n // 10 - 2] + ('' if n % 10 == 0 else ' ' + ONES[n % 10])
    if n < 1000: return ONES[n // 100] + ' hundred' + ('' if n % 100 == 0 else ' ' + say_int(n % 100))
    if n < 10000: return say_int(n // 1000) + ' thousand' + ('' if n % 1000 == 0 else ' ' + say_int(n % 1000))
    return ' '.join(ONES[int(d)] for d in str(n))


def spoken(word):
    """One text word -> the letters the aligner can match (numbers spelled out)."""
    w = word.lower().replace('−', '-')
    def num(m):
        s = m.group(0)
        if len(s) == 2 and s[0] == '0': return 'oh ' + ONES[int(s[1])]
        return say_int(int(s))
    w = re.sub(r'\d+', lambda m: ' ' + num(m) + ' ', w)
    w = w.replace('+', ' plus ').replace('=', ' equals ').replace('%', ' percent ')
    parts = [re.sub(r"[^a-z']", '', p) for p in w.split()]
    return [p.strip("'") for p in parts if p.strip("'")]


class Aligner:
    def __init__(self):
        b = torchaudio.pipelines.MMS_FA
        self.sr = b.sample_rate
        self.model = b.get_model(with_star=False).to(DEVICE).eval()
        self.tok = b.get_tokenizer()
        self.align = b.get_aligner()

    def words(self, text, wav, sr):
        words = text.split()
        groups = [spoken(w) for w in words]
        flat = [p for g in groups for p in g]
        if not flat: return [[w, 0.0] for w in words]
        x = torch.as_tensor(wav, dtype=torch.float32).unsqueeze(0)
        if sr != self.sr: x = torchaudio.functional.resample(x, sr, self.sr)
        with torch.inference_mode():
            em, _ = self.model(x.to(DEVICE))
            spans = self.align(em[0], self.tok(flat))
        sec = x.shape[1] / self.sr / em.shape[1]
        starts = [s[0].start * sec for s in spans]
        out, k, last = [], 0, 0.0
        for w, g in zip(words, groups):
            if g: last = starts[k]; k += len(g)
            out.append([w, round(last, 3)])
        return out


def main():
    lines = json.load(open(sys.argv[1], encoding='utf-8'))
    out = sys.argv[2]
    os.makedirs(out, exist_ok=True)
    from chatterbox.mtl_tts import ChatterboxMultilingualTTS
    t0 = time.time()
    model = ChatterboxMultilingualTTS.from_pretrained(device=DEVICE)
    al = Aligner()
    print(f'loaded on {DEVICE} in {time.time() - t0:.1f}s', flush=True)
    for l in lines:
        t0 = time.time()
        with torch.inference_mode():
            wav = model.generate(l['text'], language_id=LANG)
        if DEVICE == 'cuda': torch.cuda.synchronize()
        ms = int((time.time() - t0) * 1000)
        a = wav.squeeze().detach().cpu().numpy()
        t1 = time.time()
        words = al.words(l['text'], a, model.sr)
        align_ms = int((time.time() - t1) * 1000)
        sf.write(os.path.join(out, l['id'] + '.wav'), a, model.sr)
        json.dump({'dur': round(len(a) / model.sr, 3), 'words': words, 'voice': f'chatterbox-mtl/{LANG}', 'ms': ms, 'align_ms': align_ms, 'device': DEVICE},
                  open(os.path.join(out, l['id'] + '.json'), 'w', encoding='utf-8'))
        print(f"{l['id']} {len(a) / model.sr:.1f}s audio in {ms / 1000:.1f}s (+{align_ms / 1000:.1f}s align)", flush=True)


if __name__ == '__main__':
    main()
