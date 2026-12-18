import type { Action, Beat, Lesson, Segment } from './types';
import { OPS, validateLesson } from './validate';

export interface AcceptedSegment extends Pick<Lesson, 'status' | 'mode' | 'title'> {
  requestId: string;
  seq: number;
  beatId: string;
  evidence: string[];
  segment: Segment;
}

export interface LessonStreamOptions {
  requestId: string;
  mode: Lesson['mode'];
  evidence: string[];
  targets?: string[];
  known?: Map<string, number>;
  signal?: AbortSignal;
  onFirstDelta?: () => void;
  onTextDelta?: (delta: string) => void;
  onSegment: (unit: AcceptedSegment) => void;
}

const maxText = 64 * 1024;
const maxSegments = 32;

function object(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}

function label(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0;
}

function actions(value: unknown): value is Action[] {
  return Array.isArray(value) && value.every(a => object(a) && typeof a.op === 'string' &&
    Object.hasOwn(OPS, a.op) && OPS[a.op].every(field => field in a) &&
    ['id', 'kind', 'below', 'right_of', 'in', 'row', 'object', 'from', 'to', 'target', 'on', 'text', 'title', 'label']
      .every(field => !(field in a) || label(a[field])) &&
    (!('content' in a) || typeof a.content === 'string' ||
      Array.isArray(a.content) && a.content.every(item => typeof item === 'string')) &&
    (!('range' in a) || Array.isArray(a.range) && a.range.length === 2 &&
      a.range.every(index => Number.isInteger(index) && index >= 0) && a.range[0] <= a.range[1]));
}

function segment(value: unknown, targets: string[]): value is Segment {
  if (!object(value) || !label(value.say) || !actions(value.actions)) return false;
  const fallback = value.if_target_missing;
  return fallback === undefined || object(fallback) && typeof fallback.target === 'string' &&
    targets.includes(fallback.target) && label(fallback.say) && actions(fallback.actions);
}

// Accept complete records only. The accumulated result is the existing Lesson type.
class LessonRecords {
  raw = '';
  private pending = '';
  private lesson?: Lesson;
  private count = 0;
  private ended = false;
  private readonly objectIds: Set<string>;

  constructor(private readonly options: LessonStreamOptions) {
    this.objectIds = new Set(options.known?.keys());
  }

  push(delta: string) {
    if (this.raw.length + delta.length > maxText) throw new Error('Lesson stream exceeds the text limit');
    this.raw += delta;
    const lines = (this.pending + delta).split('\n');
    this.pending = lines.pop()!;
    for (const line of lines) this.accept(line.trim());
  }

  finish(): Lesson {
    this.accept(this.pending.trim());
    this.pending = '';
    if (!this.lesson || !this.ended) throw new Error('Lesson stream ended before a valid end record');
    return this.lesson;
  }

  private accept(line: string) {
    if (!line) return;
    this.options.signal?.throwIfAborted();
    if (this.ended) throw new Error('Record received after lesson end');
    let row: unknown;
    try { row = JSON.parse(line); }
    catch { throw new Error('Malformed lesson record'); }
    if (!object(row) || row.requestId !== this.options.requestId) throw new Error('Lesson request ID mismatch');

    if (row.type === 'error') throw new Error('Planner ended with an error record');
    if (row.type === 'start') {
      if (this.lesson || row.version !== 1 || row.mode !== this.options.mode ||
          (row.status !== 'answer' && row.status !== 'clarify' && row.status !== 'insufficient') ||
          (row.title !== undefined && !label(row.title))) throw new Error('Invalid lesson start');
      this.lesson = { status: row.status, mode: this.options.mode, title: row.title, beats: [] };
      return;
    }

    if (!this.lesson) throw new Error('Missing lesson start');
    if (row.type === 'end') {
      if (this.count === 0 || row.segmentCount !== this.count) throw new Error('Invalid lesson segment count');
      this.ended = true;
      return;
    }

    const targets = this.options.targets ?? [];
    if (row.type !== 'segment' || row.seq !== this.count || this.count >= maxSegments ||
        !label(row.beatId) || !Array.isArray(row.evidence) ||
        !row.evidence.every(id => typeof id === 'string' && this.options.evidence.includes(id)) ||
        !segment(row.segment, targets)) throw new Error('Invalid lesson segment');
    if (this.lesson.status !== 'answer' && (row.segment.actions.length || row.segment.if_target_missing))
      throw new Error('Clarifications and insufficient-evidence segments must be text only');

    const part = row.segment;
    const definitions = [...part.actions, ...(part.if_target_missing?.actions ?? [])]
      .filter(a => (a.op === 'show' || a.op === 'frame') && a.id).map(a => a.id!);
    if (definitions.some(id => this.objectIds.has(id))) throw new Error('Duplicate lesson object ID');

    const last = this.lesson.beats.at(-1);
    const evidence: string[] = row.evidence;
    const beat: Beat = { id: row.beatId, evidence, segments: [part] };
    if (last?.id === beat.id) {
      if (JSON.stringify(last.evidence) !== JSON.stringify(evidence)) throw new Error('Evidence changed inside a beat');
      last.segments.push(part);
    } else {
      if (this.lesson.beats.some(b => b.id === beat.id)) throw new Error('Noncontiguous lesson beat');
      this.lesson.beats.push(beat);
    }
    const report = validateLesson(this.lesson, { ...this.options, targets, strictFallbacks: true });
    if (!report.valid) throw new Error('Lesson validation failed: ' + report.errors.join('; '));
    definitions.forEach(id => this.objectIds.add(id));
    this.options.onSegment(structuredClone({ requestId: this.options.requestId,
      status: this.lesson.status, mode: this.lesson.mode, title: this.lesson.title,
      seq: this.count++, beatId: beat.id, evidence, segment: part }));
  }
}

// Responses emits text deltas over SSE. The existing Windows text caller can keep
// its current behavior until the request and player are wired together at M5.
export async function readResponsesLesson(body: ReadableStream<Uint8Array>, options: LessonStreamOptions) {
  const reader = body.getReader();
  const decoder = new TextDecoder('utf-8', { fatal: true });
  const records = new LessonRecords(options);
  let pending = '';
  let data: string[] = [];
  let dataSize = 0;
  const abort = () => { void reader.cancel().catch(() => {}); };
  options.signal?.addEventListener('abort', abort, { once: true });
  try {
    for (;;) {
      options.signal?.throwIfAborted();
      const { value, done } = await reader.read();
      options.signal?.throwIfAborted();
      if (done) throw new Error('Provider stream closed before response.completed');
      const lines = (pending + decoder.decode(value, { stream: true })).split('\n');
      pending = lines.pop()!;
      if (pending.length > maxText) throw new Error('Provider event exceeds the text limit');
      for (const rawLine of lines) {
        const line = rawLine.replace(/\r$/, '');
        if (line.startsWith('data:')) {
          dataSize += line.length;
          if (dataSize > maxText) throw new Error('Provider event exceeds the text limit');
          data.push(line.slice(5).trimStart());
        } else if (line === '' && data.length > 0) {
          const event: unknown = JSON.parse(data.join('\n'));
          data = [];
          dataSize = 0;
          if (!object(event)) throw new Error('Malformed provider event');
          options.signal?.throwIfAborted();
          switch (event.type) {
            case 'response.output_text.delta':
              if (typeof event.delta !== 'string') throw new Error('Invalid provider text delta');
              if (!records.raw && event.delta) options.onFirstDelta?.();
              options.onTextDelta?.(event.delta);
              records.push(event.delta);
              break;
            case 'response.completed':
              return { lesson: records.finish(), rawText: records.raw,
                usage: object(event.response) ? event.response.usage : undefined };
            case 'response.failed':
            case 'response.incomplete':
            case 'response.output_text.refusal':
            case 'response.refusal.delta':
            case 'response.refusal.done':
            case 'error':
              throw new Error('Provider could not complete the lesson: ' + event.type);
          }
        }
      }
    }
  } finally {
    options.signal?.removeEventListener('abort', abort);
    abort();
    reader.releaseLock();
  }
}
