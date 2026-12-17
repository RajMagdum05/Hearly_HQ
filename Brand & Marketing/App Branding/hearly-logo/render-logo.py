"""Hearly logo, float-precision renderer (no 8-bit gradient banding).
Master (>=64px): squircle tile + drop shadow + halo + glow + rim, dithered.
Small (<=48px): full-bleed tile with bars snapped to the pixel grid, drawn per size."""
import numpy as np, sys, os
from PIL import Image, ImageFilter

OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)

def hexc(h): h = h.lstrip('#'); return np.array([int(h[i:i+2], 16) / 255 for i in (0, 2, 4)])
def srgb2lin(c): return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
def lin2srgb(c): c = np.clip(c, 0, 1); return np.where(c <= .0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - .055)

def grad(t, stops):
    """t: array 0..1; stops: [(pos, '#hex')] -> HxWx3 (sRGB floats)"""
    ps = np.array([p for p, _ in stops]); cs = np.array([hexc(c) for _, c in stops])
    return np.stack([np.interp(t, ps, cs[:, k]) for k in range(3)], -1)

def squircle_mask(S, cx, cy, r, n=5.0, ss=4):
    N = S * ss
    y, x = np.mgrid[0:N, 0:N].astype(np.float32)
    x = (x + .5) / ss; y = (y + .5) / ss
    v = np.abs((x - cx) / r) ** n + np.abs((y - cy) / r) ** n
    m = (v <= 1).astype(np.float32)
    return m.reshape(S, ss, S, ss).mean((1, 3))

def capsule_mask(S, rects, ss=8):
    """rects: list of (x0, y0, x1, y1) in px; vertical capsules (radius = width/2). returns list of masks"""
    N = S * ss
    y, x = np.mgrid[0:N, 0:N].astype(np.float32)
    x = (x + .5) / ss; y = (y + .5) / ss
    out = []
    for x0, y0, x1, y1 in rects:
        r = (x1 - x0) / 2; cx = (x0 + x1) / 2
        yc = np.clip(y, y0 + r, y1 - r)
        m = ((x - cx) ** 2 + (y - yc) ** 2 <= r * r).astype(np.float32)
        out.append(m.reshape(S, ss, S, ss).mean((1, 3)))
    return out

def blur(a, sigma):
    k = int(sigma * 3) | 1; xs = np.arange(-k, k + 1); g = np.exp(-xs ** 2 / (2 * sigma * sigma)); g /= g.sum()
    a = np.apply_along_axis(lambda r: np.convolve(r, g, 'same'), 1, a)
    return np.apply_along_axis(lambda r: np.convolve(r, g, 'same'), 0, a)

def over(dst_rgb, dst_a, src_rgb, src_a):
    """premultiplied-free 'over' in linear light"""
    a = src_a + dst_a * (1 - src_a)
    rgb = np.where(a[..., None] > 0, (src_rgb * src_a[..., None] + dst_rgb * dst_a[..., None] * (1 - src_a[..., None])) / np.maximum(a, 1e-6)[..., None], 0)
    return rgb, a

def finish(rgb_lin, a, S, name):
    rgb = lin2srgb(rgb_lin) * 255
    dither = (rng.random(rgb.shape) - rng.random(rgb.shape))  # triangular, +-1 LSB
    rgb = np.clip(np.round(rgb + dither), 0, 255).astype(np.uint8)
    al = np.clip(np.round(a * 255), 0, 255).astype(np.uint8)
    Image.fromarray(np.dstack([rgb, al]), 'RGBA').save(f'{OUT}/{name}')

# ---------------- master ----------------
BARS = [(-216, 150, .55), (-108, 430, 1), (0, 196, 1), (108, 430, 1), (216, 150, .55)]
def master(S=1024):
    k = S / 1024
    cx = cy = 512 * k; R = 448 * k
    tile = squircle_mask(S, cx, cy, R)
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    ty = np.clip((yy - (cy - R)) / (2 * R), 0, 1)
    bg = srgb2lin(grad(ty, [(0, '#0D0E0D'), (1, '#0A0B0A')]))
    # halo behind the mark
    d = np.sqrt((xx - cx) ** 2 + (yy - cy - 8 * k) ** 2) / R
    halo = np.interp(d, [0, .35, .75, 1.2], [0, 0, 0, 0])
    lime = srgb2lin(hexc('#C5F04A'))
    bg = bg * (1 - halo[..., None]) + lime * halo[..., None]
    # faint top light
    top = np.interp(ty, [0, .3], [0, 0])
    bg = bg + top[..., None] * 1.0
    # inner rim (lit from above), 1.5 px band inside the edge
    inner = squircle_mask(S, cx, cy, R - 3 * k)
    rim = np.clip(tile - inner, 0, 1) * np.interp(ty, [0, .2, .6, 1], [.07, .07, .07, .07])
    bg = bg * (1 - rim[..., None]) + rim[..., None] * 1.0
    # drop shadow
    sh = blur(np.roll(tile, int(8 * k), 0), 10 * k) * .28
    shadow_rgb = np.zeros((S, S, 3))
    rgb, a = shadow_rgb, sh
    rgb, a = over(rgb, a, bg, tile)
    # bars
    rects = []
    for dx, h, _ in BARS:
        w = 60 * k; x = cx + dx * k
        rects.append((x - w / 2, cy - h * k / 2, x + w / 2, cy + h * k / 2))
    masks = capsule_mask(S, rects, ss=4)
    allm = sum(m * op for m, (_, _, op) in zip(masks, BARS))
    glow = allm * 0
    rgb, a = over(rgb, a, np.broadcast_to(lime, (S, S, 3)), glow)
    ink = srgb2lin(grad(np.clip((yy - (cy - 215 * k)) / (430 * k), 0, 1), [(0, '#C5F04A'), (1, '#C5F04A')]))
    for m, (_, _, op) in zip(masks, BARS):
        rgb, a = over(rgb, a, ink, m * op)
    # specular line on top of each bar's cap
    spec_rects = [(x0 + (x1 - x0) * .32, y0 + (x1 - x0) * .25, x1 - (x1 - x0) * .32, y0 + (x1 - x0) * 1.3) for x0, y0, x1, y1 in rects]
    return rgb, a

# ---------------- small, pixel-snapped ----------------
SMALL = {  # size: list of (centre_x, width, height, opacity); bars centred vertically on S/2
    16: [(5, 2, 10, 1), (8, 2, 4, 1), (11, 2, 10, 1)],
    20: [(4, 2, 4, .7), (7, 2, 10, 1), (10, 2, 6, 1), (13, 2, 10, 1), (16, 2, 4, .7)],
    24: [(4, 2, 6, .7), (8, 2, 14, 1), (12, 2, 6, 1), (16, 2, 14, 1), (20, 2, 6, .7)],
    32: [(8, 2, 6, .7), (12, 2, 16, 1), (16, 2, 8, 1), (20, 2, 16, 1), (24, 2, 6, .7)],
    40: [(10, 3, 6, .7), (15, 3, 20, 1), (20, 2, 10, 1), (25, 3, 20, 1), (30, 3, 6, .7)],
    48: [(12, 4, 8, .7), (18, 4, 24, 1), (24, 4, 12, 1), (30, 4, 24, 1), (36, 4, 8, .7)],
}
def small(S):
    tile = squircle_mask(S, S / 2, S / 2, S / 2 - (0 if S < 32 else .5), ss=8)
    yy = np.mgrid[0:S, 0:S][0].astype(np.float32)
    bg = srgb2lin(grad((yy + .5) / S, [(0, '#0D0E0D'), (1, '#0A0B0A')]))
    rgb, a = np.zeros((S, S, 3)), np.zeros((S, S))
    rgb, a = over(rgb, a, bg, tile)
    bars = SMALL[S]
    rects = [(c - w / 2, S / 2 - h / 2, c + w / 2, S / 2 + h / 2) for c, w, h, _ in bars]
    ink = srgb2lin(grad((yy + .5) / S, [(0, '#C5F04A'), (1, '#C5F04A')]))
    for m, (_, _, _, op) in zip(capsule_mask(S, rects, ss=8), bars):
        rgb, a = over(rgb, a, ink, m * op)
    return rgb, a

rgb, a = master(1024)
finish(rgb, a, 1024, 'hearly-logo-1024.png')
big = Image.open(f'{OUT}/hearly-logo-1024.png')
for s in (512, 256, 128, 64):
    rgb, a = master(s) if s >= 256 else (None, None)
    if rgb is not None: finish(rgb, a, s, f'hearly-logo-{s}.png')
    else:
        im = big.resize((s, s), Image.LANCZOS)
        im.save(f'{OUT}/hearly-logo-{s}.png')
for s in SMALL:
    rgb, a = small(s); finish(rgb, a, s, f'hearly-logo-{s}.png')
print('ok')
