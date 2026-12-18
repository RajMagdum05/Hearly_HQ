import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { setImmediate as tick } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import { build } from 'esbuild';

const engine = new URL('../', import.meta.url);
const root = new URL('../../../', engine);
const lecture = new URL('output/hearly-lecture-20261218/', root);
const out = new URL('output/hearly-m2/', root);
const [{ outputFiles: [moduleFile] }, planner, fixture, transcriptText, png] = await Promise.all([
  build({ entryPoints: [fileURLToPath(new URL('src/lessonStream.ts', engine))],
    platform: 'node', format: 'esm', bundle: true, write: false }),
  readFile(new URL('prompts/planner.md', engine), 'utf8'),
  readFile(new URL('fixtures/m2-cpp-0201.jsonl', engine), 'utf8'),
  readFile(new URL('transcript.json', lecture), 'utf8'),
  readFile(new URL('pause-02-01.png', lecture)),
]);
const { readResponsesLesson } = await import('data:text/javascript;base64,' + Buffer.from(moduleFile.contents).toString('base64'));
const original = JSON.parse(transcriptText);
assert.deepEqual(original.window, [61, 121]);
assert.equal(original.segments.length, 15);
assert.deepEqual([png.readUInt32BE(16), png.readUInt32BE(20)], [1920, 1080]);
assert.ok(planner.includes('lesson-stream-v1'));
const rows = original.segments.map(({ start, end, text }, i) => ({
  id: 't_cpp' + String(i + 1).padStart(2, '0'), startMs: Math.round(start * 1000), endMs: Math.round(end * 1000), text,
}));
const bundle = {
  version: 1, requestId: 'cpp-0201', outputFormat: 'lesson-stream-v1', mode: 'voice',
  question: 'I am not understanding what he is teaching. Explain it to me simply.',
  scope: 'current', clock: 'media', cutoffMs: 121000,
  source: { appId: 'fixture-cpp-player', sessionId: 'fixture-cpp-0201' }, outcome: 'ready',
  transcript: { state: 'available', windowStartMs: 61000, latestTranscribedMs: 121000, processedThroughMs: 121000, spans: rows },
  screenshot: { state: 'available', frame: {
    id: 'r_cpp0201', kind: 'current', capturedMs: 121000, width: 1920, height: 1080, contentType: 'image/png',
  } }, targets: [],
};
const request = {
  model: 'gpt-6-sol', stream: true, store: false, reasoning: { effort: 'low' }, max_output_tokens: 1500,
  instructions: planner,
  input: [{ role: 'user', content: [
    { type: 'input_text', text: JSON.stringify(bundle) },
    { type: 'input_text', text: 'Image source r_cpp0201. Exact paused frame at 121000 media milliseconds.' },
    { type: 'input_image', image_url: 'data:image/png;base64,' + png.toString('base64') },
  ] }],
};

const encoder = new TextEncoder();
const sse = event => encoder.encode('data: ' + JSON.stringify(event) + '\r\n\r\n');
const delta = text => sse({ type: 'response.output_text.delta', delta: text });
const completed = sse({ type: 'response.completed' });

function inProcessResponses(input) {
  assert.equal(input.instructions, planner);
  assert.deepEqual(JSON.parse(input.input[0].content[0].text), bundle);
  assert.deepEqual(Buffer.from(input.input[0].content[2].image_url.split(',')[1], 'base64'), png);
  let upstream;
  const body = new ReadableStream({ start(controller) { upstream = controller; } });
  return { body, send(bytes) { upstream.enqueue(bytes); }, close() { upstream.close(); } };
}
const endpoint = inProcessResponses(request);
const events = [];
const units = [];
const clock = performance.now();
const stamp = (event, extra = {}) => events.push({ requestId: bundle.requestId, event, elapsedMs: performance.now() - clock, ...extra });
const evidence = [...rows.map(row => row.id), bundle.screenshot.frame.id];
const options = { requestId: bundle.requestId, evidence, mode: bundle.mode, targets: [] };
let settled = false;
let received = '';
const reading = readResponsesLesson(endpoint.body, {
  ...options,
  onFirstDelta: () => stamp('first_token'),
  onTextDelta: text => { received += text; },
  onSegment: unit => {
    units.push(unit);
    if (unit.seq === 0) stamp('first_playable_segment', { seq: 0, actions: unit.segment.actions.length,
      receivedTextBytes: Buffer.byteLength(received) });
  },
}).then(result => { settled = true; stamp('lesson_complete'); return result; });
const [header, first, ...tail] = fixture.trimEnd().split(/\r?\n/);
const cut = first.indexOf('→');
const partial = header + '\n' + first.slice(0, cut);
endpoint.send(delta(partial));
await tick();
assert.equal(units.length, 0, 'a partial JSON segment must never be emitted');
const suffix = delta(first.slice(cut) + '\n');
const split = suffix.indexOf(0xe2) + 1;
assert.ok(split > 0);
endpoint.send(suffix.slice(0, split));
endpoint.send(suffix.slice(split));
await tick();
assert.equal(units.length, 1, 'the complete first record must be released immediately');
assert.equal(settled, false);
assert.equal(units[0].requestId, bundle.requestId);
assert.equal(units[0].mode, 'voice');
assert.equal(units[0].status, 'answer');
assert.match(units[0].segment.say, /main ends.*print statement below it is skipped/);
assert.equal(units[0].segment.actions[0].id, 'order');
stamp('remaining_records_released');
endpoint.send(delta(tail.join('\n') + '\n'));
endpoint.send(completed);
const result = await reading;
assert.equal(units.length, 4);
assert.equal(result.rawText, fixture.trimEnd().replace(/\r\n/g, '\n') + '\n');
assert.deepEqual(events.map(event => event.event), [
  'first_token', 'first_playable_segment', 'remaining_records_released', 'lesson_complete',
]);
assert.ok(events[1].elapsedMs < events[3].elapsedMs);
assert.ok(events[1].receivedTextBytes < Buffer.byteLength(result.rawText));
assert.equal(result.usage, undefined, 'A provider double reports no live token usage');

const asLines = records => records.map(row => JSON.stringify(row)).join('\n') + '\n';
const start = { type: 'start', version: 1, requestId: 'case', status: 'answer', mode: 'quiet' };
const end = count => ({ type: 'end', requestId: 'case', segmentCount: count });
const unit = (seq, segment, extra = {}) => ({
  type: 'segment', requestId: 'case', seq, beatId: 'example', evidence: ['t1'], segment, ...extra,
});
const shift = unit(0, {
  say: 'Two leaves because the window moves one position right.',
  actions: [{ op: 'show', kind: 'steps', id: 'shift', content: ['Before: 2, 4, 3', 'After: 4, 3, 5'] }],
});
const stressOpts = { requestId: 'case', mode: 'quiet', evidence: ['t1'], targets: ['screen-line'] };
async function run(records, { events = [completed], onSegment = () => {}, signal } = {}) {
  return readResponsesLesson(new ReadableStream({ start(controller) {
    controller.enqueue(delta(typeof records === 'string' ? records : asLines(records)));
    for (const item of events) controller.enqueue(item);
    controller.close();
  } }), { ...stressOpts, onSegment, signal });
}

// Separate examples of the planner contract. The only supplied text for the
// ownership case deliberately leaves the owner unstated.
const transferInput = { question: 'Why did two leave?', t1: 'The three-slot window has 2, 4, 3. Move it right to 4, 3, 5.' };
const insufficientInput = { question: 'Who owns sign-off?', t1: 'We need sign-off before release.' };
const transfer = await run([start, shift, end(1)]);
const insufficient = await run([{ ...start, status: 'insufficient' }, unit(0, {
  say: "The recording says sign-off is required, but it doesn't name an owner.", actions: [],
}), end(1)]);
assert.equal(transfer.lesson.beats[0].segments[0].actions[0].id, 'shift');
assert.equal(insufficient.lesson.status, 'insufficient');
const checks = [
  [asLines([start]) + '{"type":"segment"', /Malformed lesson record/],
  [[start, shift], /before a valid end/],
  [[start, shift, end(2)], /segment count/],
  [[start, { ...shift, seq: 1 }, end(1)], /Invalid lesson segment/],
  [[start, { ...shift, requestId: 'other' }], /request ID mismatch/],
  [[start, { ...shift, evidence: ['invented'] }], /Invalid lesson segment/],
  [[start, unit(0, { ...shift.segment, actions: [{ op: 'highlight', object: 'future' }] })], /unknown object/],
  [[start, shift, unit(1, shift.segment), end(2)], /Duplicate lesson object/],
  [[start, shift, { ...unit(1, { say: 'Four stays in the window.', actions: [] }), evidence: [] }], /Evidence changed/],
  [[start, shift, { type: 'error', requestId: 'case', reason: 'insufficient_output' }], /error record/],
  [[start, unit(0, { ...shift.segment, actions: [
    { op: 'mark', target: 'screen-line', kind: 'ring' },
    { op: 'show', kind: 'steps', id: 'primary-only', content: ['Visible'] },
  ], if_target_missing: { target: 'screen-line', say: 'Use the notepad.', actions: [] } }),
  unit(1, { say: 'Look at that line again.', actions: [{ op: 'highlight', object: 'primary-only' }] })], /unknown object/],
];
for (const [records, error] of checks) await assert.rejects(run(records), error);
await assert.rejects(run([start, shift, end(1)], { events: [] }), /before response.completed/);
await assert.rejects(run([start, shift], { events: [sse({ type: 'response.incomplete' })] }), /response.incomplete/);
const cancelled = new AbortController();
let accepted = 0;
await assert.rejects(run([start, shift, unit(1, { say: 'Later.', actions: [] }), end(2)], {
  signal: cancelled.signal, onSegment: () => { accepted++; cancelled.abort(); },
}), { name: 'AbortError' });
assert.equal(accepted, 1);

const metrics = {
  source: 'In-process Responses SSE test double. The remaining records were withheld until first segment acceptance.',
  samples: 1,
  evidence: { transcriptSpans: rows.length, imageBytes: png.length, imageSha256: createHash('sha256').update(png).digest('hex') },
  requestBytes: Buffer.byteLength(JSON.stringify(request)), events,
  completedSegments: units.length, failureCasesChecked: checks.length + 3,
};
await mkdir(out, { recursive: true });
const files = [
  ['planner.txt', planner],
  ['cpp-0201.evidence.json', JSON.stringify(bundle, null, 2)],
  ['cpp-0201.raw.jsonl', result.rawText],
  ['cpp-0201.lesson.json', JSON.stringify(result.lesson, null, 2)],
  ['cpp-0201.trace.json', JSON.stringify(metrics, null, 2)],
  ['transfer.check.json', JSON.stringify({ input: transferInput, lesson: transfer.lesson }, null, 2)],
  ['insufficient.check.json', JSON.stringify({ input: insufficientInput, lesson: insufficient.lesson }, null, 2)],
];
await Promise.all(files.map(([name, content]) => writeFile(new URL(name, out), content)));
console.log(JSON.stringify(metrics, null, 2));
