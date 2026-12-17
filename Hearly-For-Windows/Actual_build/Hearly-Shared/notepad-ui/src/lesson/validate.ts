// Validates untrusted lesson JSON before anything renders it.
// Hard errors reject the lesson (caller shows a safe text fallback or error).
// Unsupported or malformed actions are dropped with a warning, so one bad
// action never blanks a whole lesson. No model text is ever executed or
// injected as markup: React renders strings as text.

import {
  LIMITS,
  READ_ACTIONS,
  SKETCH_ACTIONS,
  SKETCH_CANVAS,
  type InkColor,
  type Lesson,
  type LessonAction,
  type LessonMode,
  type LessonStep,
} from "./schema";

export type ValidationResult =
  | { ok: true; lesson: Lesson; warnings: string[] }
  | { ok: false; errors: string[] };

type Obj = Record<string, unknown>;
const isObj = (v: unknown): v is Obj => typeof v === "object" && v !== null && !Array.isArray(v);
const isStr = (v: unknown, max = Infinity): v is string => typeof v === "string" && v.trim().length > 0 && v.length <= max;
const isNum = (v: unknown): v is number => typeof v === "number" && Number.isFinite(v);
const isInt = (v: unknown): v is number => isNum(v) && Number.isInteger(v);
const inX = (v: unknown) => isNum(v) && v >= 0 && v <= SKETCH_CANVAS.width;
const inY = (v: unknown) => isNum(v) && v >= 0 && v <= SKETCH_CANVAS.height;
const INK: InkColor[] = ["ink", "answer", "out", "in", "note"];

/** Stable 31-bit seed from an id, used when the lesson omits one. */
export function seedFromId(id: string): number {
  let h = 2166136261;
  for (let i = 0; i < id.length; i++) h = Math.imul(h ^ id.charCodeAt(i), 16777619);
  return (h >>> 0) % 2147483646 + 1;
}

function strList(v: unknown, max: number, itemMax: number): string[] | null {
  if (!Array.isArray(v) || v.length > max) return null;
  return v.every((s) => isStr(s, itemMax)) ? (v as string[]) : null;
}

export function validateLesson(input: unknown): ValidationResult {
  const errors: string[] = [];
  const warnings: string[] = [];
  if (!isObj(input)) return { ok: false, errors: ["Lesson is not an object."] };

  if (input.schemaVersion !== 1) errors.push(`Unsupported schemaVersion ${String(input.schemaVersion)}.`);
  const mode = input.mode as LessonMode;
  if (mode !== "read" && mode !== "sketch") errors.push('mode must be "read" or "sketch".');
  if (!isStr(input.title, LIMITS.titleChars)) errors.push("title is missing or too long.");
  if (!isStr(input.answer, LIMITS.answerChars)) errors.push("answer is missing or too long.");
  const sourceRefs = input.sourceRefs === undefined ? [] : strList(input.sourceRefs, 50, 64);
  if (!sourceRefs) errors.push("sourceRefs must be a list of ids.");
  if (!Array.isArray(input.steps) || input.steps.length === 0) errors.push("steps must be a non-empty list.");
  else if (input.steps.length > LIMITS.steps) errors.push(`Too many steps (max ${LIMITS.steps}).`);
  if (errors.length) return { ok: false, errors };

  let source: Lesson["source"];
  if (isObj(input.source) && isStr(input.source.app, 80)) {
    source = {
      app: input.source.app,
      detail: isStr(input.source.detail, 160) ? input.source.detail : undefined,
      when: isStr(input.source.when, 40) ? input.source.when : undefined,
    };
  } else if (input.source !== undefined) warnings.push("source ignored: needs an app name.");

  const knownRefs = new Set(sourceRefs!);
  const ids = new Map<string, LessonAction["type"]>();
  const stepIds = new Set<string>();
  const steps: LessonStep[] = [];

  (input.steps as unknown[]).forEach((raw, si) => {
    const where = `step ${si + 1}`;
    if (!isObj(raw)) return errors.push(`${where} is not an object.`);
    if (!isStr(raw.say, LIMITS.sayChars)) return errors.push(`${where}: say is missing or too long.`);
    let id = isStr(raw.id, 64) ? raw.id : `s${si + 1}`;
    if (stepIds.has(id)) id = `${id}_${si + 1}`;
    stepIds.add(id);
    const display = isStr(raw.display, LIMITS.displayChars) ? raw.display : undefined;
    let durationMs = isNum(raw.durationMs) ? raw.durationMs : Math.max(1500, raw.say.length * 55);
    durationMs = Math.min(LIMITS.stepMsMax, Math.max(LIMITS.stepMsMin, durationMs));

    const refs = raw.sourceRefs === undefined ? [] : strList(raw.sourceRefs, 20, 64) ?? [];
    for (const r of refs) if (!knownRefs.has(r)) warnings.push(`${where}: sourceRef ${r} is not listed on the lesson.`);

    const rawActions = Array.isArray(raw.actions) ? raw.actions : [];
    if (rawActions.length > LIMITS.actionsPerStep) warnings.push(`${where}: only the first ${LIMITS.actionsPerStep} actions are used.`);
    const actions: LessonAction[] = [];
    for (const a of rawActions.slice(0, LIMITS.actionsPerStep)) {
      const res = checkAction(a, mode, ids, knownRefs);
      if (typeof res === "string") warnings.push(`${where}: ${res}`);
      else {
        ids.set(res.id, res.type);
        actions.push(res);
      }
    }
    steps.push({ id, say: raw.say, display, durationMs, sourceRefs: refs, actions });
  });
  if (errors.length) return { ok: false, errors };

  const unclear = strList(input.unclear ?? [], 20, 300) ?? [];
  return {
    ok: true,
    warnings,
    lesson: {
      schemaVersion: 1,
      simulated: input.simulated === true,
      mode,
      title: input.title as string,
      answer: input.answer as string,
      source,
      sourceRefs: sourceRefs!,
      steps,
      unclear,
      exampleIsIllustrative: input.exampleIsIllustrative === true,
    },
  };
}

/** Returns a clean action, or a reason string when it must be dropped. */
function checkAction(
  a: unknown,
  mode: LessonMode,
  ids: Map<string, LessonAction["type"]>,
  refs: Set<string>,
): LessonAction | string {
  if (!isObj(a) || typeof a.type !== "string") return "dropped an action without a type.";
  const type = a.type;
  const allowed: readonly string[] = mode === "sketch" ? SKETCH_ACTIONS : READ_ACTIONS;
  if (!allowed.includes(type)) return `dropped unsupported ${mode} action "${type.slice(0, 40)}".`;
  if (!isStr(a.id, 64)) return `dropped ${type}: missing id.`;
  const id = a.id;
  if (ids.has(id) && type !== "highlight_lines" && type !== "highlight_range" && type !== "window" && type !== "highlight")
    return `dropped ${type} "${id}": duplicate id.`;
  const bad = (why: string) => `dropped ${type} "${id}": ${why}.`;
  const targetIs = (t: unknown, kind: string) => isStr(t, 64) && ids.get(t) === kind;

  // Sketch common fields.
  const beat = isNum(a.beat) && a.beat >= 0 && a.beat <= LIMITS.stepMsMax ? a.beat : 0;
  const seed = isInt(a.seed) && a.seed > 0 ? a.seed : seedFromId(id);

  switch (type) {
    case "code": {
      if (!isStr(a.file, 160)) return bad("file is required");
      if (!isInt(a.startLine) || a.startLine < 1) return bad("startLine must be a positive integer");
      if (!Array.isArray(a.lines) || a.lines.length === 0 || a.lines.length > LIMITS.codeLines) return bad("lines must be 1 to 60 strings");
      if (!a.lines.every((l) => typeof l === "string" && l.length <= LIMITS.codeLineChars)) return bad("a line is not text or too long");
      const sourceRef = isStr(a.sourceRef, 64) && refs.has(a.sourceRef) ? a.sourceRef : undefined;
      return { type, id, file: a.file, startLine: a.startLine, lines: a.lines as string[], sourceRef };
    }
    case "highlight_lines": {
      if (!targetIs(a.target, "code")) return bad("target must be an earlier code block");
      if (!isInt(a.from) || !isInt(a.to) || a.from > a.to) return bad("from/to must be a line range");
      return { type, id, target: a.target as string, from: a.from, to: a.to };
    }
    case "bullets": {
      const items = strList(a.items, LIMITS.bullets, 400);
      if (!items || items.length === 0) return bad("items must be 1 to 12 strings");
      return { type, id, items };
    }
    case "draw_array": {
      if (!Array.isArray(a.values) || a.values.length === 0 || a.values.length > LIMITS.arrayValues || !a.values.every(isNum))
        return bad("values must be 1 to 16 finite numbers");
      return { type, id, values: a.values as number[] };
    }
    case "highlight_range": {
      if (!targetIs(a.target, "draw_array")) return bad("target must be an earlier array");
      if (!isInt(a.from) || !isInt(a.to) || a.from < 0 || a.from > a.to || a.to >= LIMITS.arrayValues) return bad("from/to out of range");
      return { type, id, target: a.target as string, from: a.from, to: a.to };
    }
    case "box": {
      if (![a.x, a.w].every(inX) || ![a.y, a.h].every(inY)) return bad("box outside the canvas");
      return { type, id, beat, seed, x: a.x as number, y: a.y as number, w: a.w as number, h: a.h as number };
    }
    case "row": {
      if (!inX(a.x) || !inY(a.y)) return bad("row outside the canvas");
      if (!Array.isArray(a.values) || a.values.length === 0 || a.values.length > LIMITS.arrayValues) return bad("values must be 1 to 16 items");
      if (!a.values.every((v) => isNum(v) || isStr(v, 6))) return bad("values must be numbers or short text");
      const cell = isNum(a.cell) && a.cell >= 20 && a.cell <= 80 ? a.cell : 40;
      if ((a.x as number) + a.values.length * (cell + 6) > SKETCH_CANVAS.width + 6) return bad("row runs off the canvas");
      return { type, id, beat, seed, x: a.x as number, y: a.y as number, values: a.values as Array<number | string>, cell };
    }
    case "window": {
      if (!targetIs(a.target, "row")) return bad("target must be an earlier row");
      if (!isInt(a.from) || !isInt(a.to) || a.from < 0 || a.from > a.to) return bad("from/to must be an index range");
      return { type, id, beat, seed, target: a.target as string, from: a.from, to: a.to };
    }
    case "arrow": {
      const pt = (p: unknown) => Array.isArray(p) && p.length === 2 && inX(p[0]) && inY(p[1]);
      if (!pt(a.from) || !pt(a.to)) return bad("from/to must be points on the canvas");
      const color = a.color === "out" || a.color === "in" ? a.color : "ink";
      const bend = isNum(a.bend) ? Math.max(-80, Math.min(80, a.bend)) : 0;
      return { type, id, beat, seed, from: a.from as [number, number], to: a.to as [number, number], color, bend, label: isStr(a.label, 24) ? a.label : undefined };
    }
    case "write": {
      if (!inX(a.x) || !inY(a.y)) return bad("text outside the canvas");
      if (!isStr(a.text, 80)) return bad("text is missing or longer than 80 characters");
      const size = isNum(a.size) ? Math.max(12, Math.min(40, a.size)) : 20;
      const color = INK.includes(a.color as InkColor) ? (a.color as InkColor) : "ink";
      const anchor = a.anchor === "middle" || a.anchor === "end" ? a.anchor : "start";
      return { type, id, beat, seed, x: a.x as number, y: a.y as number, text: a.text, size, color, weight: a.weight === 700 ? 700 : 400, anchor };
    }
    case "highlight": {
      if (!targetIs(a.target, "write")) return bad("target must be earlier written text");
      return { type, id, beat, seed, target: a.target as string };
    }
    case "circle": {
      if (!inX(a.cx) || !inY(a.cy) || !isNum(a.rx) || !isNum(a.ry) || a.rx < 6 || a.ry < 6 || a.rx > 200 || a.ry > 200) return bad("circle outside the canvas");
      return { type, id, beat, seed, cx: a.cx as number, cy: a.cy as number, rx: a.rx, ry: a.ry, label: isStr(a.label, 16) ? a.label : undefined };
    }
    case "tape": {
      if (!isStr(a.sourceRef, 64) || !refs.has(a.sourceRef)) return bad("tape needs a sourceRef listed on the lesson");
      if (!inX(a.x) || !inY(a.y) || !isNum(a.w) || a.w < 60 || (a.x as number) + a.w > SKETCH_CANVAS.width) return bad("tape outside the canvas");
      if (!isStr(a.text, 200) || !isStr(a.caption, 120)) return bad("tape needs text and a caption");
      return { type, id, beat, seed, sourceRef: a.sourceRef, x: a.x as number, y: a.y as number, w: a.w, text: a.text, caption: a.caption };
    }
  }
  return `dropped unsupported action "${type}".`;
}
