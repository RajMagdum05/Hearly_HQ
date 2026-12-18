// Checks a lesson before it is played. Same checks as Playback-Benchmark/player.mjs,
// extended to the added ops. Pure: runs in node (tests) and in the browser.
import type { Action, Lesson } from './types';
import { columnHeights, validColumnFill } from './columns';

export const SHOW_KINDS = ['row', 'label', 'equation', 'node', 'timeline', 'code', 'list', 'steps', 'card', 'quote', 'rule', 'walk', 'sum', 'bars', 'heading', 'numberline', 'tally', 'hits', 'stairs', 'button', 'pairs', 'moment', 'link', 'speech', 'nest', 'story', 'question', 'dots', 'take', 'score', 'columns', 'recap', 'said', 'lead'];
export const MARK_KINDS = ['point', 'ring', 'underline', 'box'];
export const ROLES = ['focus', 'in', 'out', 'wrong', 'good', 'note'];
export const OPS: Record<string, string[]> = {
  // op: required fields
  show: ['id', 'kind'],
  frame: ['id', 'row', 'range'],
  move: ['id', 'range'],
  fill: ['object', 'range', 'level'],
  highlight: ['object'],
  connect: ['from', 'to'],
  remove: ['object'],
  mark: ['target', 'kind'],
  circle: ['object'],
  cross: ['object'],
  check: ['object'],
  underline: ['object'],
  box: ['object'],
  strike: ['object'],
  brace: ['object'],
  note: ['text'],
  ask: ['object'],
  page: [],
};

export interface Report {
  valid: boolean;
  playable: boolean;
  errors: string[];
  warnings: string[];
  segments: number;
  actions: number;
  ops: Record<string, number>;
}

/** known: object ids already on the notepad from earlier turns, with row lengths (or -1). */
export function validateLesson(lesson: Lesson, opts: {
  known?: Map<string, number>; targets?: string[]; evidence?: string[]; strictFallbacks?: boolean;
} = {}): Report {
  const errors: string[] = [], warnings: string[] = [];
  const ops: Record<string, number> = {};
  const objs = new Map<string, number>(opts.known ?? []);
  const objects = new Map<string, { kind: string; maxLevel?: number }>();
  const frames = new Map<string, string>();
  let segments = 0, actions = 0;
  if (!lesson || typeof lesson !== 'object') return { valid: false, playable: false, errors: ['not an object'], warnings, segments, actions, ops };
  if (!['answer', 'clarify', 'insufficient'].includes(lesson.status)) errors.push(`bad status ${lesson.status}`);
  if (!['voice', 'quiet'].includes(lesson.mode)) errors.push(`bad mode ${lesson.mode}`);
  if (!Array.isArray(lesson.beats) || !lesson.beats.length) errors.push('no beats');

  const ref = (r: string | undefined, where: string) => {
    if (!r) return;
    const [base, idx] = r.split(':');
    if (!objs.has(base)) { errors.push(`${where}: unknown object ${r}`); return; }
    if (idx !== undefined && /^\d+$/.test(idx)) {
      const n = objs.get(base)!;
      const i = Number(idx);
      if (!Number.isInteger(i) || i < 0 || (n >= 0 && i >= n)) errors.push(`${where}: index out of range ${r}`);
    }
  };

  const check = (a: Action, where: string) => {
    actions++;
    if (!a || typeof a.op !== 'string' || !(a.op in OPS)) { errors.push(`${where}: unknown op ${a?.op}`); return; }
    ops[a.op] = (ops[a.op] ?? 0) + 1;
    for (const f of OPS[a.op]) if ((a as any)[f] === undefined) errors.push(`${where}: ${a.op} missing ${f}`);
    if (a.role && !ROLES.includes(a.role)) errors.push(`${where}: bad role ${a.role}`);
    switch (a.op) {
      case 'show': {
        if (!SHOW_KINDS.includes(a.kind!)) errors.push(`${where}: bad kind ${a.kind}`);
        if (a.id && objs.has(a.id)) errors.push(`${where}: duplicate id ${a.id}`);
        if (a.kind !== 'rule' && (a.content === undefined || a.content === '' || (Array.isArray(a.content) && !a.content.length))) errors.push(`${where}: show without content`);
        ref(a.below, where); ref(a.right_of, where); ref(a.in, where); if (a.kind === 'walk') ref(a.row, where);
        const heights = a.kind === 'columns' ? columnHeights(a.content) : undefined;
        if (a.kind === 'columns' && !heights) errors.push(`${where}: columns require 1 to 12 heights from 0 to 12`);
        if (a.kind === 'columns' && (a.in || a.right_of)) errors.push(`${where}: columns require their own row of the notepad`);
        const n = a.kind === 'row' || a.kind === 'timeline' || a.kind === 'list' || a.kind === 'steps' || a.kind === 'columns' ? (Array.isArray(a.content) ? a.content.length : String(a.content).split(/[,\s]+/).filter(Boolean).length) : -1;
        if (a.id) objs.set(a.id, n);
        if (a.id && a.kind) objects.set(a.id, { kind: a.kind, maxLevel: heights && Math.max(...heights) });
        break;
      }
      case 'fill': {
        ref(a.object, where);
        const object = objects.get(a.object!);
        const n = objs.get(a.object!);
        if (a.object?.includes(':') || (object && object.kind !== 'columns')) errors.push(`${where}: fill requires a columns object`);
        if (!validColumnFill(a.range, a.level, n !== undefined && n >= 0 ? n : undefined) || (object?.maxLevel !== undefined && a.level! > object.maxLevel)) errors.push(`${where}: bad column fill range or level`);
        break;
      }
      case 'frame': {
        if (a.id && objs.has(a.id)) errors.push(`${where}: duplicate id ${a.id}`);
        ref(a.row, where);
        const n = objs.get(a.row!) ?? -1;
        if (!Array.isArray(a.range) || a.range.length !== 2 || a.range[0] > a.range[1] || a.range[0] < 0 || (n >= 0 && a.range[1] >= n)) errors.push(`${where}: bad range ${JSON.stringify(a.range)}`);
        if (a.id) { objs.set(a.id, -1); frames.set(a.id, a.row!); }
        break;
      }
      case 'move': {
        if (!frames.has(a.id!) && !objs.has(a.id!)) errors.push(`${where}: move of unknown frame ${a.id}`);
        const n = objs.get(frames.get(a.id!) ?? '') ?? -1;
        if (!Array.isArray(a.range) || a.range.length !== 2 || a.range[0] > a.range[1] || (n >= 0 && a.range[1] >= n)) errors.push(`${where}: bad range ${JSON.stringify(a.range)}`);
        break;
      }
      case 'connect': ref(a.from, where); ref(a.to, where); break;
      case 'remove': ref(a.object, where); break;
      case 'mark':
        if (!MARK_KINDS.includes(a.kind!)) errors.push(`${where}: bad mark kind ${a.kind}`);
        if (opts.targets && !opts.targets.includes(a.target!)) errors.push(`${where}: mark on unknown target ${a.target}`);
        break;
      case 'note': if (a.object) ref(a.object, where); break;
      case 'page': break;
      default: ref(a.object, where);
    }
  };

  (lesson.beats ?? []).forEach((b, bi) => {
    if (opts.evidence) for (const e of b.evidence ?? []) if (!opts.evidence.includes(e)) warnings.push(`beat ${bi}: evidence ${e} not supplied`);
    (b.segments ?? []).forEach((s, si) => {
      segments++;
      const where = `b${bi}.s${si}`;
      if (typeof s.say !== 'string' || !s.say.trim()) errors.push(`${where}: empty say`);
      if (!Array.isArray(s.actions)) { errors.push(`${where}: actions not an array`); return; }
      // the missing-target branch is checked against the same starting state
      const before = new Map(objs);
      const objectsBefore = new Map(objects);
      const framesBefore = opts.strictFallbacks ? new Map(frames) : undefined;
      s.actions.forEach((a, ai) => check(a, `${where}.a${ai}`));
      if (s.if_target_missing) {
        const after = new Map(objs);
        const objectsAfter = new Map(objects);
        const framesAfter = framesBefore ? new Map(frames) : undefined;
        objs.clear(); before.forEach((v, k) => objs.set(k, v));
        objects.clear(); objectsBefore.forEach((v, k) => objects.set(k, v));
        if (framesBefore) { frames.clear(); framesBefore.forEach((v, k) => frames.set(k, v)); }
        (s.if_target_missing.actions ?? []).forEach((a, ai) => check(a, `${where}.alt${ai}`));
        if (opts.strictFallbacks) {
          for (const [id, length] of objs) {
            const primary = objectsAfter.get(id);
            const fallback = objects.get(id);
            if (after.get(id) !== length || primary?.kind !== fallback?.kind || primary?.maxLevel !== fallback?.maxLevel ||
                framesAfter?.get(id) !== frames.get(id)) {
              objs.delete(id); objects.delete(id); frames.delete(id);
            }
          }
        } else {
          objs.clear(); after.forEach((v, k) => objs.set(k, v));
          objects.clear(); objectsAfter.forEach((v, k) => objects.set(k, v));
        }
      }
      if (s.say && s.say.split(/(?<=[.!?])\s+/).length > 2) warnings.push(`${where}: more than two sentences`);
    });
  });
  const valid = errors.length === 0;
  return { valid, playable: valid || errors.every(e => !/bad status|bad mode|no beats|not an object/.test(e)), errors, warnings, segments, actions, ops };
}
