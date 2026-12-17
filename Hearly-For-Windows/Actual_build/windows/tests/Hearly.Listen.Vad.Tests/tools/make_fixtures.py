"""Builds local VAD fixtures (16 kHz mono PCM16 WAV + manifest.json). Everything stays local.
Speech sources: Windows SAPI voices (synthetic English), the repo's Recordings/Audio WAVs (real),
and optional extra clips in <out>/speech_extra/*.wav named <lang>_<name>.wav (hi, mr, hinglish).
Music/noise are synthesized deterministically. Ground truth for synthetic compositions comes from
an independent energy labeller applied to the CLEAN speech clip (proxy labels, not human labels).
Usage: python make_fixtures.py <out_dir> <recordings_audio_dir>"""
import sys, os, json, subprocess, wave, glob
from math import gcd
import numpy as np
from scipy.signal import resample_poly

SR = 16000
out = sys.argv[1]; rec = sys.argv[2]
os.makedirs(os.path.join(out, "clean"), exist_ok=True)
rng = np.random.default_rng(1234)


def save(name, x, folder=""):
    x = np.clip(x, -1, 1)
    p = os.path.join(out, folder, name + ".wav")
    with wave.open(p, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x * 32767).astype("<i2").tobytes())
    return p


def load(p):
    with wave.open(p) as w:
        ch, sr, n = w.getnchannels(), w.getframerate(), w.getnframes()
        x = np.frombuffer(w.readframes(n), "<i2").astype(np.float32) / 32768
    if ch > 1:
        x = x.reshape(-1, ch).mean(1)
    if sr != SR:
        g = gcd(sr, SR)
        x = resample_poly(x, SR // g, sr // g).astype(np.float32)
    return x


def energy_labels(x, floor_db=-35, join_ms=250, min_ms=80):
    """Independent proxy labeller: 10 ms RMS frames, speech if within floor_db of the clip's 95th-percentile level."""
    f = 160
    n = len(x) // f
    rms = np.sqrt((x[:n * f].reshape(n, f) ** 2).mean(1) + 1e-12)
    db = 20 * np.log10(rms)
    ref = np.percentile(db, 95)
    on = db > ref + floor_db
    segs = []
    s = None
    for i, v in enumerate(on):
        if v and s is None:
            s = i
        if not v and s is not None:
            segs.append([s, i]); s = None
    if s is not None:
        segs.append([s, n])
    merged = []
    for a, b in segs:
        if merged and (a - merged[-1][1]) * 10 < join_ms:
            merged[-1][1] = b
        else:
            merged.append([a, b])
    return [[a * 10, b * 10] for a, b in merged if (b - a) * 10 >= min_ms]


SENT = [
    "Today we will learn how a sliding window works in an array problem.",
    "The loop adds the new element and subtracts the element that leaves the window.",
    "So the time complexity becomes linear instead of quadratic.",
    "Let me show you a quick example with the numbers one, three, two and six.",
    "Recursion means that a function calls itself until it reaches a base case.",
    "Please remember to submit the assignment before Friday evening.",
]


def sapi(voice, rate, text, path):
    ps = ("Add-Type -AssemblyName System.Speech;$s=New-Object System.Speech.Synthesis.SpeechSynthesizer;"
          f"$s.SelectVoice('{voice}');$s.Rate={rate};"
          "$f=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,[System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,[System.Speech.AudioFormat.AudioChannel]::Mono);"
          f"$s.SetOutputToWaveFile('{path}',$f);$s.Speak('{text}');$s.Dispose()")
    subprocess.run(["powershell", "-NoProfile", "-Command", ps], check=True)


clips = {}  # name -> (audio, labels_ms, kind, language)
for i, t in enumerate(SENT):
    v = "Microsoft David Desktop" if i % 2 == 0 else "Microsoft Zira Desktop"
    p = os.path.abspath(os.path.join(out, "clean", f"tts_en_{i}.wav"))
    sapi(v, [0, 1, -1][i % 3], t, p)
    x = load(p)
    clips[f"tts_en_{i}"] = (x, energy_labels(x), "synthetic-tts", "en")
p = os.path.abspath(os.path.join(out, "clean", "tts_en_long.wav"))
sapi("Microsoft Zira Desktop", 0, " ".join(SENT * 2), p)
x = load(p)
clips["tts_en_long"] = (x, energy_labels(x), "synthetic-tts", "en")
for name in ("reference", "target", "interferer"):
    x = load(os.path.join(rec, f"{name}.wav.wav"))
    save("real_" + name, x, "clean")
    clips["real_" + name] = (x, energy_labels(x), "real-recording", "unknown")
for p in sorted(glob.glob(os.path.join(out, "speech_extra", "*.wav"))):
    n = os.path.splitext(os.path.basename(p))[0]
    x = load(p)
    clips["extra_" + n] = (x, energy_labels(x), "extra", n.split("_")[0])


def sil(sec, level_db=None):
    n = int(sec * SR)
    if level_db is None:
        return np.zeros(n, np.float32)
    return (rng.standard_normal(n) * 10 ** (level_db / 20)).astype(np.float32)


def music(sec, tempo=100, seed=7):
    """Synthetic instrumental: chord pads, plucked melody, kick and hat."""
    r = np.random.default_rng(seed)
    n = int(sec * SR)
    y = np.zeros(n, np.float32)
    beat = 60 / tempo
    chords = [[220, 277.18, 329.63], [174.61, 220, 261.63], [196, 246.94, 293.66], [164.81, 207.65, 246.94]]
    for b in range(int(sec / beat / 2) + 1):
        i0 = int(b * beat * 2 * SR)
        if i0 >= n:
            break
        L = min(int(beat * 2.2 * SR), n - i0)
        tt = np.arange(L) / SR
        env = np.exp(-tt * 1.2) * (1 - np.exp(-tt * 40))
        for f in chords[b % 4]:
            for h, a in ((1, 1), (2, .5), (3, .25), (4, .12)):
                y[i0:i0 + L] += (a * .12 * env * np.sin(2 * np.pi * f * h * tt)).astype(np.float32)
    scale = [440, 494, 554, 659, 740, 880]
    for k in range(int(sec / (beat / 2))):
        if r.random() < .25:
            continue
        i0 = int(k * beat / 2 * SR)
        L = min(int(beat * .6 * SR), n - i0)
        if L <= 0:
            break
        tt = np.arange(L) / SR
        f = scale[r.integers(0, len(scale))]
        env = np.exp(-tt * 5) * (1 - np.exp(-tt * 200))
        y[i0:i0 + L] += (.14 * env * (np.sin(2 * np.pi * f * tt) + .3 * np.sin(2 * np.pi * 2 * f * tt))).astype(np.float32)
    for k in range(int(sec / beat)):
        i0 = int(k * beat * SR)
        L = min(int(.12 * SR), n - i0)
        if L <= 0:
            break
        tt = np.arange(L) / SR
        y[i0:i0 + L] += (.35 * np.exp(-tt * 35) * np.sin(2 * np.pi * (55 + 90 * np.exp(-tt * 30)) * tt)).astype(np.float32)
        if k % 2 == 1:
            y[i0:i0 + L] += (.12 * np.exp(-tt * 40) * r.standard_normal(L)).astype(np.float32)
    return y / max(1e-6, np.abs(y).max()) * .6


def at_snr(speech, bed, snr_db):
    if len(bed) < len(speech):
        bed = np.tile(bed, int(np.ceil(len(speech) / len(bed))))
    bed = bed[:len(speech)]
    rs = np.sqrt((speech ** 2).mean() + 1e-12)
    rb = np.sqrt((bed ** 2).mean() + 1e-12)
    bed = bed * (rs / rb) * 10 ** (-snr_db / 20)
    m = speech + bed
    pk = np.abs(m).max()
    return m / pk * .8 if pk > .95 else m


manifest = []


def add(name, x, labels, category, lang="en", note=""):
    save(name, x)
    manifest.append(dict(file=name + ".wav", category=category, language=lang,
                         durationMs=int(len(x) / SR * 1000), speechLabelsMs=labels, note=note))


def compose(names, gaps_ms, lead_ms=1000, tail_ms=1000):
    parts = [sil(lead_ms / 1000)]
    labels = []
    pos = lead_ms
    for i, n in enumerate(names):
        x, lab = clips[n][0], clips[n][1]
        labels += [[pos + a, pos + b] for a, b in lab]
        parts.append(x)
        pos += int(len(x) / SR * 1000)
        if i < len(names) - 1:
            g = gaps_ms[i] if i < len(gaps_ms) else 0
            parts.append(sil(g / 1000)); pos += g
    parts.append(sil(tail_ms / 1000))
    return np.concatenate(parts).astype(np.float32), labels


add("silence_digital", sil(20), [], "silence")
add("silence_roomtone", sil(20, -62), [], "silence")
add("silence_noise_-40dB", sil(20, -40), [], "silence", note="broadband noise at -40 dBFS rms")
for s in (7, 11):
    add(f"music_instrumental_{s}", music(30, tempo=90 + s, seed=s), [], "music", note="synthetic instrumental")
for n in ("tts_en_0", "tts_en_1", "tts_en_4"):
    x, lab = compose([n], [], 1500, 1500)
    add("speech_" + n, x, lab, "speech", note="synthetic TTS (SAPI)")
for n in ("real_reference", "real_target", "real_interferer"):
    x, lab = compose([n], [], 1000, 1000)
    add("speech_" + n, x, lab, "speech", "unknown", "real recording; labels are energy proxies")
for gap in (300, 600, 1500):
    x, lab = compose(["tts_en_0", "tts_en_1", "tts_en_2", "tts_en_3"], [gap] * 3)
    add(f"pauses_{gap}ms", x, lab, "pauses", note="4 sentences")
x, lab = compose(["tts_en_long"], [], 1000, 1000)
add("speech_long_continuous", x, lab, "long", note="synthetic TTS, one long passage")
bed = music(120, tempo=96, seed=3)
for snr in (10, 5, 0, -5):
    x, lab = compose(["tts_en_0", "tts_en_1", "tts_en_2", "tts_en_3"], [800] * 3, 2000, 2000)
    add(f"speech_over_music_snr{snr}dB", at_snr(x, bed, snr), lab, "speech_over_music",
        note="TTS over synthetic instrumental; SNR vs speech rms")
for n, (x0, lab0, kind, lang) in list(clips.items()):
    if n.startswith("extra_"):
        xx, ll = compose([n], [], 1000, 1000)
        add("speech_" + n, xx, ll, "speech", lang, "extra clip; labels are energy proxies")
json.dump(manifest, open(os.path.join(out, "manifest.json"), "w"), indent=1)
print("fixtures:", len(manifest), "total sec:", sum(m["durationMs"] for m in manifest) / 1000)
