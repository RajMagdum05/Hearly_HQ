"""Turns clips into labelled training windows. Numpy only (runs in Hearly's own STT runtime for personalization).
A positive clip ("Hey Hearly") is placed after 1-1.6 s of background and followed by 0.5 s more; windows that end
between the end of the phrase and 0.4 s after it are positives, windows that end before 60% of it was said are
negatives (so "hey" alone never wakes), the rest are left out."""
import numpy as np
import wakefeat as wf

SR = 16000


def speech_span(audio):
    """(start, end) in samples of the part within 30 dB of the loudest 10 ms frame."""
    frames = len(audio) // 160
    if frames == 0:
        return 0, len(audio)
    energy = (audio[: frames * 160].reshape(frames, 160) ** 2).mean(1) + 1e-12
    db = 10 * np.log10(energy)
    on = np.nonzero(db > db.max() - 30)[0]
    return int(on[0] * 160), int((on[-1] + 1) * 160)


def trim(audio):
    s, e = speech_span(audio)
    return audio[max(0, s - 800): e + 800]


def set_level(audio, rms_db):
    s, e = speech_span(audio)
    rms = np.sqrt(np.mean(audio[s:e] ** 2) + 1e-12)
    return audio * (10 ** (rms_db / 20) / rms)


def reverb(audio, rng):
    t = np.arange(int(SR * rng.uniform(0.15, 0.5))) / SR
    ir = rng.standard_normal(len(t)) * np.exp(-t * rng.uniform(8, 25))
    ir[0] = 1.0
    ir /= np.sqrt(np.sum(ir ** 2))
    n = len(audio) + len(ir) - 1
    size = 1 << (n - 1).bit_length()
    out = np.fft.irfft(np.fft.rfft(audio, size) * np.fft.rfft(ir, size), size)[: len(audio)]
    return out.astype(np.float32)


def cheap_mic(audio, rng):
    """Band-limits like a laptop microphone (high-pass ~150 Hz, low-pass 3.5-6 kHz) via FFT masking."""
    spec = np.fft.rfft(audio)
    f = np.fft.rfftfreq(len(audio), 1 / SR)
    spec *= 1 / (1 + (150 / np.maximum(f, 1)) ** 4) / (1 + (f / rng.uniform(3500, 6000)) ** 6)
    return np.fft.irfft(spec, len(audio)).astype(np.float32)


def augment(clip, rng, level_db=(-42, -18)):
    """Speed, room, microphone and loudness changes. Level is speech RMS in dBFS: about -24 is a normal voice near a
    laptop, -36 and below is a soft voice or a farther speaker (the "medium intensity" case)."""
    speed = rng.uniform(0.88, 1.12)
    clip = wf.resample(clip, int(SR * speed), SR)
    if rng.random() < 0.4:
        clip = reverb(clip, rng)
    if rng.random() < 0.4:
        clip = cheap_mic(clip, rng)
    return set_level(clip, rng.uniform(*level_db)).astype(np.float32)


def background(noises, length, rng, rms_db):
    if not noises or rms_db is None:
        return (rng.standard_normal(length) * 10 ** (-75 / 20)).astype(np.float32)
    src = noises[rng.integers(len(noises))]
    if len(src) < length:
        src = np.tile(src, length // max(1, len(src)) + 1)
    start = rng.integers(0, len(src) - length + 1)
    seg = src[start:start + length].copy()
    rms = np.sqrt(np.mean(seg ** 2) + 1e-12)
    return (seg * (10 ** (rms_db / 20) / rms)).astype(np.float32)


def compose(clip, noises, rng, snr_db=(5, 35)):
    """[background 1-1.6 s][clip over background][background 0.5 s]; returns audio and clip span in samples."""
    pre, post = int(SR * rng.uniform(1.0, 1.6)), int(SR * 0.5)
    s, e = speech_span(clip)
    speech_db = 10 * np.log10(np.mean(clip[s:e] ** 2) + 1e-12)
    bg_db = speech_db - rng.uniform(*snr_db) if rng.random() < 0.8 else None
    total = pre + len(clip) + post
    audio = background(noises, total, rng, bg_db)
    audio[pre:pre + len(clip)] += clip
    return np.clip(audio, -1, 1), pre + s, pre + e


def positive_windows(clip, noises, rng):
    audio, s, e = compose(clip, noises, rng)
    win = wf.windows(wf.embeddings(audio))
    ends = (np.arange(len(win)) + wf.WINDOW) * wf.STEP  # sample index where each window ends
    pos = win[(ends >= e) & (ends <= e + int(0.4 * SR))]
    neg = win[ends <= s + int(0.6 * (e - s))]
    return pos, neg


def negative_windows(clip, noises, rng, stride=1):
    audio, _, _ = compose(clip, noises, rng)
    return wf.windows(wf.embeddings(audio))[::stride]


def long_windows(audio, stride=2):
    return wf.windows(wf.embeddings(audio))[::stride]
