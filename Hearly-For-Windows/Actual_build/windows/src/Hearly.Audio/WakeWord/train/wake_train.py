"""Small "Hey Hearly" classifier on openWakeWord embeddings: 16 x 96 -> 64 ReLU -> 1 sigmoid.
Pure numpy (no torch), so the same code personalizes the model on the user's PC with Hearly's own STT runtime.
Exports ONNX with the onnx helper when available, else writes the graph by hand-free fallback (see export_onnx)."""
import numpy as np

IN, HID = 16 * 96, 64


def init(rng):
    return {"w1": (rng.standard_normal((IN, HID)) * np.sqrt(2 / IN)).astype(np.float32),
            "b1": np.zeros(HID, np.float32),
            "w2": (rng.standard_normal((HID, 1)) * np.sqrt(1 / HID)).astype(np.float32),
            "b2": np.zeros(1, np.float32)}


def forward(p, x):
    h = np.maximum(x @ p["w1"] + p["b1"], 0)
    z = (h @ p["w2"] + p["b2"])[:, 0]
    return h, z


def predict(p, windows, batch=4096):
    x = windows.reshape(len(windows), -1).astype(np.float32)
    out = np.empty(len(x), np.float32)
    for i in range(0, len(x), batch):
        out[i:i + batch] = 1 / (1 + np.exp(-forward(p, x[i:i + batch])[1]))
    return out


def train(p, pos, neg, epochs=12, lr=1e-3, neg_weight=1.0, batch=512, seed=0, l2=1e-4, log=print):
    """pos, neg: (N, 16, 96) arrays. Balanced batches (half positive) with Adam; neg_weight > 1 punishes false wakes."""
    rng = np.random.default_rng(seed)
    m = {k: np.zeros_like(v) for k, v in p.items()}
    v = {k: np.zeros_like(v) for k, v in p.items()}
    t = 0
    steps = max(len(neg), len(pos)) * 2 // batch
    for epoch in range(epochs):
        loss_sum = 0.0
        for _ in range(steps):
            ip = rng.integers(0, len(pos), batch // 2)
            ineg = rng.integers(0, len(neg), batch // 2)
            x = np.concatenate([pos[ip], neg[ineg]]).reshape(batch, -1).astype(np.float32)
            y = np.concatenate([np.ones(batch // 2), np.zeros(batch // 2)]).astype(np.float32)
            w = np.where(y > 0, 1.0, neg_weight).astype(np.float32)
            h, z = forward(p, x)
            s = 1 / (1 + np.exp(-z))
            loss_sum += float(np.mean(w * (np.logaddexp(0, z) - y * z)))
            dz = (w * (s - y) / batch)[:, None]
            g = {"w2": h.T @ dz, "b2": dz.sum(0)}
            dh = (dz @ p["w2"].T) * (h > 0)
            g["w1"] = x.T @ dh + l2 * p["w1"]
            g["b1"] = dh.sum(0)
            t += 1
            for k in p:
                m[k] = 0.9 * m[k] + 0.1 * g[k]
                v[k] = 0.999 * v[k] + 0.001 * g[k] ** 2
                p[k] -= lr * (m[k] / (1 - 0.9 ** t)) / (np.sqrt(v[k] / (1 - 0.999 ** t)) + 1e-8)
        log(f"epoch {epoch + 1}/{epochs} loss {loss_sum / steps:.4f}")
    return p


def export_onnx(p, path):
    """Input "x" [1,16,96] float32 -> output "score" [1,1] (probability), like an openWakeWord model."""
    import onnx
    from onnx import helper, numpy_helper, TensorProto
    inits = [numpy_helper.from_array(p[k].astype(np.float32), k) for k in ("w1", "b1", "w2", "b2")]
    inits.append(numpy_helper.from_array(np.array([-1, IN], np.int64), "shape"))
    nodes = [helper.make_node("Reshape", ["x", "shape"], ["flat"]),
             helper.make_node("MatMul", ["flat", "w1"], ["m1"]), helper.make_node("Add", ["m1", "b1"], ["a1"]),
             helper.make_node("Relu", ["a1"], ["r1"]),
             helper.make_node("MatMul", ["r1", "w2"], ["m2"]), helper.make_node("Add", ["m2", "b2"], ["a2"]),
             helper.make_node("Sigmoid", ["a2"], ["score"])]
    graph = helper.make_graph(nodes, "hey_hearly",
                              [helper.make_tensor_value_info("x", TensorProto.FLOAT, [1, 16, 96])],
                              [helper.make_tensor_value_info("score", TensorProto.FLOAT, [1, 1])], inits)
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 13)], producer_name="hearly")
    model.ir_version = 8
    onnx.checker.check_model(model)
    onnx.save(model, str(path))


def save_npz(p, path):
    np.savez(path, **p)


def load_npz(path):
    d = np.load(path)
    return {k: d[k].astype(np.float32) for k in ("w1", "b1", "w2", "b2")}


def save_bin(p, path, threshold):
    """The format Hearly's KeywordSpotter reads: b"HWW1", int32 in, int32 hidden, float32 threshold, then
    w1 (in x hidden, row-major), b1, w2 (hidden), b2, all float32 little-endian."""
    with open(path, "wb") as f:
        f.write(b"HWW1")
        f.write(np.array([IN, HID], "<i4").tobytes())
        f.write(np.array([threshold], "<f4").tobytes())
        for k in ("w1", "b1", "w2", "b2"):
            f.write(np.ascontiguousarray(p[k], "<f4").tobytes())
