// Motion and colour tokens from docs/design/HEARLY_DESIGN_SPEC.md §3 and §7.
// The same numbers are used by the WPF dock, so change the spec first.

export const springs = {
  snappy: { type: "spring", stiffness: 520, damping: 38, mass: 1 },
  smooth: { type: "spring", stiffness: 300, damping: 30, mass: 1 },
  gentle: { type: "spring", stiffness: 170, damping: 26, mass: 1 },
  bouncy: { type: "spring", stiffness: 400, damping: 22, mass: 1 },
} as const;

export const ease = {
  out: [0.22, 1, 0.36, 1],
  in: [0.4, 0, 1, 1],
  inOut: [0.65, 0, 0.35, 1],
} as const;

/** Reduced-motion replacement for every spring: 120 ms ease.out crossfade (§7.1). */
export const reducedFade = { duration: 0.12, ease: ease.out } as const;

export const colors = {
  lime: "#C5F04A",
  olive: "#5E7A0A",
  capture: "#FFB23E",
  danger: "#FF6A5C",
  ink: "#F2F4F1",
} as const;
