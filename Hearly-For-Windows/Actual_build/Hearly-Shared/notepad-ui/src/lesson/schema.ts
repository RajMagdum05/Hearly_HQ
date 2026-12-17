// Lesson schema v1 as the notepad renders it.
// Based on the illustrative contract in "Hearly v1 Architecture.md" §7 and the
// sketch hooks in HEARLY_DESIGN_SPEC.md §6.2b. The final shared schema is owned
// with Hearly.Lesson; until it is agreed this file is the renderer's proposal.

export type LessonMode = "read" | "sketch";

/** Fixed sketch canvas (spec §6.2b): the model places things on this grid. */
export const SKETCH_CANVAS = { width: 560, height: 600 } as const;

export const LIMITS = {
  titleChars: 200,
  answerChars: 600,
  sayChars: 600,
  displayChars: 1200,
  steps: 20,
  actionsPerStep: 40,
  codeLines: 60,
  codeLineChars: 200,
  arrayValues: 16,
  bullets: 12,
  stepMsMin: 300,
  stepMsMax: 60_000,
} as const;

export interface LessonSource {
  app: string;
  detail?: string;
  when?: string;
}

export interface Lesson {
  schemaVersion: 1;
  /** Demo responses must be labelled simulated (foundation contract). */
  simulated: boolean;
  mode: LessonMode;
  title: string;
  answer: string;
  source?: LessonSource;
  sourceRefs: string[];
  steps: LessonStep[];
  unclear: string[];
  exampleIsIllustrative: boolean;
}

export interface LessonStep {
  id: string;
  /** Spoken narration (TTS later). Shown as the caption for now. */
  say: string;
  /** Optional on-screen text, separate from narration. */
  display?: string;
  durationMs: number;
  sourceRefs: string[];
  actions: LessonAction[];
}

// ---- reading-mode actions -------------------------------------------------

export interface CodeAction {
  type: "code";
  id: string;
  file: string;
  startLine: number;
  /** Exact source text as captured; never model-corrected. */
  lines: string[];
  sourceRef?: string;
}
export interface HighlightLinesAction {
  type: "highlight_lines";
  id: string;
  target: string; // a code action id
  from: number; // absolute line numbers
  to: number;
}
export interface BulletsAction {
  type: "bullets";
  id: string;
  items: string[];
}
export interface DrawArrayAction {
  type: "draw_array";
  id: string;
  values: number[];
}
export interface HighlightRangeAction {
  type: "highlight_range";
  id: string;
  target: string; // a draw_array id
  from: number; // indexes, inclusive
  to: number;
}

// ---- sketch-mode actions (spec §6.2b) -------------------------------------

export type InkColor = "ink" | "answer" | "out" | "in" | "note";

interface SketchBase {
  id: string;
  /** Start offset within the step, in ms of narration. */
  beat: number;
  /** Rough.js seed, fixed per object so replays draw the same lines. */
  seed: number;
}
export interface BoxAction extends SketchBase {
  type: "box";
  x: number; y: number; w: number; h: number;
}
export interface RowAction extends SketchBase {
  type: "row";
  x: number; y: number;
  values: Array<number | string>;
  cell?: number;
}
export interface WindowAction extends SketchBase {
  type: "window";
  target: string; // a row id
  from: number;
  to: number;
}
export interface ArrowAction extends SketchBase {
  type: "arrow";
  from: [number, number];
  to: [number, number];
  color: "out" | "in" | "ink";
  bend?: number;
  label?: string;
}
export interface WriteAction extends SketchBase {
  type: "write";
  x: number; y: number;
  text: string;
  size: number;
  color: InkColor;
  weight?: 400 | 700;
  anchor?: "start" | "middle" | "end";
}
export interface HighlightAction extends SketchBase {
  type: "highlight";
  target: string; // a write id
}
export interface CircleAction extends SketchBase {
  type: "circle";
  target?: string;
  cx: number; cy: number; rx: number; ry: number;
  label?: string;
}
export interface TapeAction extends SketchBase {
  type: "tape";
  sourceRef: string;
  x: number; y: number; w: number;
  /** Exact captured line(s). */
  text: string;
  caption: string;
}

export type ReadAction = CodeAction | HighlightLinesAction | BulletsAction | DrawArrayAction | HighlightRangeAction;
export type SketchAction = BoxAction | RowAction | WindowAction | ArrowAction | WriteAction | HighlightAction | CircleAction | TapeAction;
export type LessonAction = ReadAction | SketchAction;

export const READ_ACTIONS = ["code", "highlight_lines", "bullets", "draw_array", "highlight_range"] as const;
export const SKETCH_ACTIONS = ["box", "row", "window", "arrow", "write", "highlight", "circle", "tape"] as const;
