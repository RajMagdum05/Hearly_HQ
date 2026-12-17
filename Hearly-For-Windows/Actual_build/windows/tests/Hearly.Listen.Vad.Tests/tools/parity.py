"""Parity check: reference Silero (python onnxruntime, same model file) vs the C# port.
Usage: python parity.py <model.onnx> <audio.wav> <csharp_probs.csv> [labels_json_key]
Prints max/mean absolute probability difference across all 512-sample windows."""
import sys, wave
import numpy as np
import onnxruntime as ort

model, wav, csv = sys.argv[1:4]
with wave.open(wav) as w:
    x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(np.float32) / 32768
s = ort.InferenceSession(model, providers=["CPUExecutionProvider"])
state = np.zeros((2, 1, 128), np.float32)
ctx = np.zeros(64, np.float32)
ref = []
for i in range(0, len(x) - 511, 512):
    win = x[i:i + 512]
    inp = np.concatenate([ctx, win])[None, :]
    out, state = s.run(None, {"input": inp, "state": state, "sr": np.array(16000, np.int64)})
    ctx = win[-64:]
    ref.append(float(out[0, 0]))
cs = np.loadtxt(csv)
ref = np.array(ref)
d = np.abs(ref - cs)
print(f"{wav.split('/')[-1]}: windows={len(ref)} max|diff|={d.max():.2e} mean|diff|={d.mean():.2e}")
