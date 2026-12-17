// Hand-drawn stroke engine. Ported line for line from the 8 reference scenes
// (Hearly-Scenes/*/play.html) so strokes wobble and boil exactly like them.
export type Pt = [number, number];

export const cl = (x: number, a = 0, b = 1) => Math.max(a, Math.min(b, x));
export const pr = (t: number, a: number, b: number) => cl((t - a) / (b - a));
export const eio = (x: number) => (x < 0.5 ? 2 * x * x : 1 - Math.pow(-2 * x + 2, 2) / 2);
export const eo = (x: number) => 1 - Math.pow(1 - x, 3);
export const back = (x: number) => { const c = 1.4; return 1 + (c + 1) * Math.pow(x - 1, 3) + c * Math.pow(x - 1, 2); };
export const lerp = (a: number, b: number, k: number) => a + (b - a) * k;

export function rng(seed: number) {
  let a = seed >>> 0;
  return () => {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

let BOIL = 0;
export const setBoil = (b: number) => { BOIL = b; };

export function resample(pts: Pt[], p: number): [number, number, number][] {
  const L = [0];
  for (let i = 1; i < pts.length; i++) L.push(L[i - 1] + Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1]));
  const end = L[L.length - 1] * p, out: [number, number, number][] = [];
  let j = 1;
  for (let s = 0; ; s += 5) {
    const ss = Math.min(s, end);
    while (j < L.length - 1 && L[j] < ss) j++;
    const k = (ss - L[j - 1]) / ((L[j] - L[j - 1]) || 1);
    out.push([lerp(pts[j - 1][0], pts[j][0], k), lerp(pts[j - 1][1], pts[j][1], k), ss]);
    if (ss >= end) break;
  }
  return out;
}

export interface SketchOpts { R?: number; p?: number; passes?: number }
export function sketch(pts: Pt[], seed: number, o: SketchOpts = {}): string {
  const R = o.R ?? 1.6, p = o.p ?? 1, passes = o.passes ?? 2;
  if (p <= 0 || !pts || pts.length < 2) return '';
  const sm = resample(pts, p);
  if (sm.length < 2) return '';
  const r = rng(seed * 7919 + BOIL * 104729);
  let d = '';
  for (let q = 0; q < passes; q++) {
    const ox = (r() - 0.5) * R, oy = (r() - 0.5) * R, ph = r() * 6.3, ph2 = r() * 6.3, lam = 26 + r() * 30, A = R * 0.55;
    d += sm.map(([x, y, s], i) => (i ? 'L' : 'M') + (x + ox + A * Math.sin(s / lam + ph)).toFixed(1) + ' ' + (y + oy + A * Math.cos((s / lam) * 1.3 + ph2)).toFixed(1)).join('');
  }
  return d;
}

export const tip = (pts: Pt[], p: number): Pt => { const s = resample(pts, Math.max(p, 0.001)); const l = s[s.length - 1]; return [l[0], l[1]]; };
export const rectP = (x: number, y: number, w: number, h: number): Pt[] => [[x - 4, y + 3], [x + w, y], [x + w + 1, y + h], [x, y + h + 1], [x - 1, y - 5]];
export const ellP = (cx: number, cy: number, rx: number, ry: number): Pt[] => {
  const a: Pt[] = [];
  for (let i = 0; i <= 72; i++) { const t = -2.4 + (i / 72) * Math.PI * 2.2, f = 1 + 0.035 * Math.sin(i * 0.7); a.push([cx + Math.cos(t) * rx * f, cy + Math.sin(t) * ry * f]); }
  return a;
};
export const lineP = (x1: number, y1: number, x2: number, y2: number): Pt[] => [[x1, y1], [x2, y2]];
export const quadP = (x1: number, y1: number, cx: number, cy: number, x2: number, y2: number): Pt[] => {
  const a: Pt[] = [];
  for (let i = 0; i <= 24; i++) { const t = i / 24; a.push([(1 - t) ** 2 * x1 + 2 * (1 - t) * t * cx + t * t * x2, (1 - t) ** 2 * y1 + 2 * (1 - t) * t * cy + t * t * y2]); }
  return a;
};
export const braceP = (x1: number, x2: number, y: number, dep: number): Pt[] => {
  const a: Pt[] = [];
  for (let i = 0; i <= 40; i++) { const t = i / 40, flat = 0.5 * Math.min(1, t / 0.14) * Math.min(1, (1 - t) / 0.14), pk = Math.max(0, 1 - Math.abs(t - 0.5) / 0.07) * 0.5; a.push([lerp(x1, x2, t), y + dep * (flat + pk)]); }
  return a;
};
export const underP = (x1: number, x2: number, y: number) => quadP(x1, y + 2, (x1 + x2) / 2, y + 7, x2, y - 1);
export const checkP = (x: number, y: number, s = 1): Pt[] => [[x, y], [x + 9 * s, y + 10 * s], [x + 28 * s, y - 16 * s]];
export const headP = (x: number, y: number, ang: number, sz = 11): Pt[] => [[x - sz * Math.cos(ang - 0.5), y - sz * Math.sin(ang - 0.5)], [x, y], [x - sz * Math.cos(ang + 0.5), y - sz * Math.sin(ang + 0.5)]];
export const head = (x: number, y: number, ang: number, seed: number, sz = 11) => sketch(headP(x, y, ang, sz), seed, { R: 0.8, passes: 1 });
