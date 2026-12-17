import { useId } from "react";

// Signal H (design spec §2). Bars as [centre x offset, height, width, kind].
const BARS: ReadonlyArray<readonly [number, number, number, "outer" | "main"]> = [
  [-8, 4.2, 2.4, "outer"],
  [-4, 12.6, 2.6, "main"],
  [0, 5.2, 2.4, "main"],
  [4, 12.6, 2.6, "main"],
  [8, 4.2, 2.4, "outer"],
];

export interface FlatMarkProps {
  size?: number;
  color?: string;
  /** Outer bar opacity: 0.45, or 0.6 below 20 px. */
  outerOpacity?: number;
  /** Quiet outer bars (Processing) per spec §8. */
  quiet?: boolean;
  className?: string;
}

/** Flat mark: tray, dock and anything at or below 32 px. */
export function FlatMark({ size = 16, color = "currentColor", outerOpacity, quiet, className }: FlatMarkProps) {
  const outer = quiet ? 0.3 : (outerOpacity ?? (size < 20 ? 0.6 : 0.45));
  return (
    <svg className={className} width={size} height={size} viewBox="0 0 24 24" aria-hidden="true" focusable="false">
      {BARS.map(([dx, h, w, kind], i) => (
        <rect
          key={i}
          x={12 + dx - w / 2}
          y={12 - h / 2}
          width={w}
          height={h}
          rx={w / 2}
          fill={color}
          opacity={kind === "outer" ? outer : 1}
        />
      ))}
    </svg>
  );
}

/** Dimensional app icon, for 48 px and up (notepad empty state, about). */
export function AppIcon({ size = 48 }: { size?: number }) {
  const g = useId().replace(/:/g, "");
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" aria-hidden="true" focusable="false">
      <defs>
        <linearGradient id={`${g}t`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#262C2A" />
          <stop offset="1" stopColor="#0B0E0D" />
        </linearGradient>
        <linearGradient id={`${g}r`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#fff" stopOpacity=".22" />
          <stop offset=".35" stopColor="#fff" stopOpacity=".04" />
          <stop offset="1" stopColor="#fff" stopOpacity=".08" />
        </linearGradient>
        <radialGradient id={`${g}g`} cx=".5" cy=".62" r=".5">
          <stop offset="0" stopColor="#C5F04A" stopOpacity=".22" />
          <stop offset="1" stopColor="#C5F04A" stopOpacity="0" />
        </radialGradient>
        <linearGradient id={`${g}m`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#E6FF86" />
          <stop offset=".5" stopColor="#C5F04A" />
          <stop offset="1" stopColor="#9FCC2B" />
        </linearGradient>
        <linearGradient id={`${g}o`} x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#7E9C2E" />
          <stop offset="1" stopColor="#55701A" />
        </linearGradient>
      </defs>
      <rect width="24" height="24" rx="5.4" fill={`url(#${g}t)`} />
      <rect width="24" height="24" rx="5.4" fill={`url(#${g}g)`} />
      <rect x=".2" y=".2" width="23.6" height="23.6" rx="5.2" fill="none" stroke={`url(#${g}r)`} strokeWidth=".4" />
      {BARS.map(([dx, h, w]) => (
        <rect key={`s${dx}`} x={12 + dx - w / 2} y={12 - h / 2 + 0.45} width={w} height={h} rx={w / 2} fill="#000" opacity=".38" />
      ))}
      {BARS.map(([dx, h, w, kind]) => {
        const x = 12 + dx - w / 2;
        const y = 12 - h / 2;
        return (
          <g key={`b${dx}`}>
            <rect x={x} y={y} width={w} height={h} rx={w / 2} fill={`url(#${g}${kind === "outer" ? "o" : "m"})`} />
            {kind === "main" && (
              <rect x={x + w * 0.28} y={y + 0.45} width={w * 0.44} height={Math.min(2, h * 0.22)} rx={w * 0.22} fill="#fff" opacity=".55" />
            )}
          </g>
        );
      })}
    </svg>
  );
}
