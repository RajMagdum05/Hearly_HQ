"""Teaches Hearly's "Hey Hearly" keyword model the user's own voice. Runs on the user's PC with Hearly's local STT
Python (numpy + onnxruntime only), offline, in about a minute.

  python personalize.py --clips <folder of WAVs> --models <models\\wake> --out <hey_hearly.bin>

The shipped model is fine-tuned on the clips (each heard 25 ways: speed, room, microphone, loudness from a soft to a
normal voice) while replaying its original training examples, so it keeps rejecting ordinary speech. The wake threshold
is never lowered below the shipped one, and is raised if the new model scores the replayed non-wake speech higher than
the shipped model did. Prints one JSON line with what it measured (recall on clips it did not train on, before/after)."""
import argparse, glob, json, os, sys, time
from pathlib import Path
import numpy as np


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--clips", required=True)
    ap.add_argument("--models", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--augment", type=int, default=25)
    a = ap.parse_args()
    os.environ["HEARLY_WAKE_MODELS"] = a.models
    sys.path.insert(0, str(Path(__file__).parent))
    import wakefeat as wf, wake_data as wd, wake_train as wt

    def say(**kw):
        print(json.dumps(kw), flush=True)

    files = sorted(glob.glob(os.path.join(a.clips, "*.wav")))
    if len(files) < 5:
        say(error=f"Need at least 5 recordings of \"Hey Hearly\", found {len(files)}.")
        return 2
    base = wt.load_npz(os.path.join(a.models, "base_weights.npz"))
    replay = np.load(os.path.join(a.models, "replay.npz"))
    replay_pos, replay_neg = replay["pos"].astype(np.float32), replay["neg"].astype(np.float32)
    with open(os.path.join(a.models, "hey_hearly.bin"), "rb") as f:
        base_threshold = float(np.frombuffer(f.read(16)[12:16], "<f4")[0])

    rng = np.random.default_rng(11)
    # Background for the training mixes: quiet pink noise (fan / room), no recordings needed.
    white = rng.standard_normal(16000 * 20)
    pink = np.fft.irfft(np.fft.rfft(white) / np.sqrt(np.maximum(1, np.arange(len(white) // 2 + 1)))).astype(np.float32)
    noises = [pink / np.abs(pink).max()]
    clips = [wd.trim(wf.load(f)) for f in files]
    clips = [c for c in clips if 0.3 * wd.SR < len(c) < 3 * wd.SR]
    if len(clips) < 5:
        say(error="Most recordings were silent or too long. Record again, saying \"Hey Hearly\" once each time.")
        return 2

    def windows_for(group, reps):
        pos, part = [], []
        for clip in group:
            for _ in range(reps):
                p, n = wd.positive_windows(wd.augment(clip, rng), noises, rng)
                pos.append(p); part.append(n)
        return np.concatenate(pos), np.concatenate(part)

    def recall(p, group, threshold):
        hits = 0
        for clip in group:
            for level in (-24, -32, -40):  # normal, medium, soft voice
                audio, s, e = wd.compose(wd.set_level(clip, level), noises, rng, snr_db=(25, 30))
                sc = wt.predict(p, wf.windows(wf.embeddings(audio)))
                ends = (np.arange(len(sc)) + wf.WINDOW) * wf.STEP
                m = (ends >= s) & (ends <= e + int(0.6 * wd.SR))
                hits += bool(m.any() and sc[m].max() >= threshold)
        return hits / (3 * len(group))

    def fit(group, epochs=4):
        pos, part = windows_for(group, a.augment)
        p = {k: v.copy() for k, v in base.items()}
        return wt.train(p, np.concatenate([pos, pos, replay_pos]), np.concatenate([replay_neg, part]),
                        epochs=epochs, lr=3e-4, neg_weight=3.0, log=lambda m: None)

    start = time.time()
    say(stage="checking", clips=len(clips))
    held = clips[::4]
    trained = [c for i, c in enumerate(clips) if i % 4]
    trial = fit(trained)
    before, after = recall(base, held, base_threshold), recall(trial, held, base_threshold)
    say(stage="training", heldout_recall_before=round(before, 3), heldout_recall_after=round(after, 3))
    final = fit(clips)
    # Keep false wakes at or below the shipped model's level on the replayed non-wake speech.
    base_fa = float(np.mean(wt.predict(base, replay_neg) >= base_threshold))
    scores = np.sort(wt.predict(final, replay_neg))
    threshold = base_threshold
    while threshold < 0.99 and np.mean(scores >= threshold) > max(base_fa, 1e-4):
        threshold += 0.01
    final_recall = recall(final, clips, threshold)
    out = Path(a.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    tmp = out.with_suffix(".tmp")
    wt.save_bin(final, tmp, threshold)
    os.replace(tmp, out)
    say(stage="done", clips=len(clips), threshold=round(threshold, 2), heldout_recall_before=round(before, 3),
        heldout_recall_after=round(after, 3), recall_on_your_clips=round(final_recall, 3),
        seconds=round(time.time() - start, 1), out=str(out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
