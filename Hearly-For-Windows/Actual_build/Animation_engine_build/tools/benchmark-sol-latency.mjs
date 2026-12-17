import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { launchOpts } from './refpage.mjs';
import { narrate } from './local-narration.mjs';

const model = 'gpt-6-sol';
const effort = 'low';
const question = 'i am not able to understand what he is teaching so explain me in simple and animated way so i opened the window of ti';
const image = path.resolve(process.argv[2]);
const codex = process.argv[3] || 'codex.exe';
const full = process.argv.includes('--full');
const out = full ? 'out/whiteboard-latency-full' : 'out/whiteboard-latency';
fs.mkdirSync(out, { recursive: true });
const planner = fs.readFileSync('prompts/planner.md', 'utf8');
const targets = JSON.parse(fs.readFileSync('out/whiteboard-animated/targets.json', 'utf8'));

function connect() {
  const child = spawn(codex, ['app-server', '--listen', 'stdio://'], {
    cwd: path.resolve('.tmp/empty'), windowsHide: true, stdio: ['pipe', 'pipe', 'ignore'],
  });
  const lines = createInterface({ input: child.stdout });
  const pending = new Map();
  const observers = new Set();
  let requestId = 0;
  lines.on('line', line => {
    let message;
    try { message = JSON.parse(line); } catch { return; }
    if (message.id !== undefined) {
      const waiter = pending.get(message.id);
      if (waiter) {
        pending.delete(message.id);
        clearTimeout(waiter.timeout);
        if (message.error) waiter.reject(new Error(message.error.message));
        else waiter.resolve(message.result);
      }
    }
    for (const observe of observers) observe(message);
  });
  function abort(reason) {
    for (const waiter of pending.values()) { clearTimeout(waiter.timeout); waiter.reject(reason); }
    pending.clear();
  }
  child.on('error', abort);
  child.on('close', code => abort(new Error(`Codex App Server closed (${code})`)));
  const write = message => child.stdin.write(`${JSON.stringify(message)}\n`);
  function send(method, params) {
    const id = ++requestId;
    return new Promise((resolve, reject) => {
      const timeout = setTimeout(() => { pending.delete(id); reject(new Error(`${method} timed out`)); }, 60_000);
      pending.set(id, { resolve, reject, timeout });
      write({ id, method, params });
    });
  }
  return {
    send,
    run: async threadId => {
      let firstText;
      let lastMessage = '';
      let settle;
      const completed = new Promise(resolve => { settle = resolve; });
      const observe = ({ method, params }) => {
        if (params?.threadId !== threadId) return;
        if (method === 'item/agentMessage/delta' && params.delta && firstText === undefined) firstText = performance.now();
        if (method === 'item/completed' && params.item?.type === 'agentMessage') lastMessage = params.item.text;
        if (method === 'turn/completed') settle({ turn: params.turn, ended: performance.now() });
      };
      observers.add(observe);
      const verifiedTargets = Object.entries(targets.measurements).map(([id, rectangle]) => `${id}: ${rectangle.slice(0, 4).join(', ')} (x, y, w, h)`).join('\n');
      const goal = full ? '\nFor this lesson, draw all eight visible bars, animate both puddles separately on that same chart, and show the total. Use short spoken sentences and keep the chart visible.' : '';
      const requestText = `Mode: voice\nQuestion: ${question}\nThe attached screenshot is evidence frame_309.\nVerified live targets:\n${verifiedTargets}\nNotepad: empty.${goal}\nReturn one JSON object only. Do not call tools.`;
      const sent = performance.now();
      let timeout;
      try {
        const watchdog = new Promise((_, reject) => { timeout = setTimeout(() => reject(new Error('Sol did not finish the lesson within 90 seconds')), 90_000); });
        const request = send('turn/start', {
          threadId, model, effort, input: [{ type: 'text', text: requestText, text_elements: [] }, { type: 'localImage', path: image }],
        }).then(() => completed);
        const { turn, ended } = await Promise.race([request, watchdog]);
        if (turn.status !== 'completed' || !lastMessage) throw new Error(turn.error?.message ?? 'Sol did not return a complete message');
        return { sent, firstText, ended, lastMessage };
      } finally { clearTimeout(timeout); observers.delete(observe); }
    },
    initialize: async () => {
      await send('initialize', { clientInfo: { name: 'hearly-latency-test', version: '0.1.0' }, capabilities: { experimentalApi: true } });
      write({ method: 'initialized', params: {} });
      return send('thread/start', { model, ephemeral: true, approvalPolicy: 'never', sandbox: 'read-only', cwd: path.resolve('.tmp/empty'), baseInstructions: planner });
    },
    close: () => { child.stdin.end(); if (child.exitCode === null) child.kill(); },
  };
}

function audioBounds(file) {
  const wav = fs.readFileSync(file);
  const rate = wav.readUInt32LE(24);
  let first, last;
  for (let offset = 44; offset + 2 <= wav.length; offset += 2) {
    if (Math.abs(wav.readInt16LE(offset)) <= 350) continue;
    const t = (offset - 44) / 2 / rate;
    first ??= t;
    last = t;
  }
  assert.ok(first !== undefined && last > first);
  return { first, last };
}

const app = connect();
let browser;
try {
  const { thread } = await app.initialize();
  browser = await chromium.launch(launchOpts);
  const page = await browser.newPage({ viewport: { width: 1440, height: 990 } });
  const toUrl = file => pathToFileURL(path.resolve(file)).href;
  const replay = `${out}/replay.html`;
  const sourceHtml = fs.readFileSync('out/whiteboard-sol/compare.html', 'utf8');
  const initialRun = /<script>window\.FLOATING_RUNS=.*?<\/script>/s;
  assert.ok(initialRun.test(sourceHtml));
  await page.goto(toUrl('out/whiteboard-sol/compare.html'));
  await page.waitForFunction(() => document.querySelector('#pad-handle'));

  const submitted = performance.now();
  const { sent, firstText, ended, lastMessage } = await app.run(thread.id);
  console.log(`Sol returned a complete response in ${((ended - sent) / 1000).toFixed(2)} s.`);
  const lesson = JSON.parse(lastMessage);
  fs.writeFileSync(`${out}/sol-lesson.json`, `${lastMessage}\n`);
  const { info, validation, run } = await page.evaluate(async ({ lesson, question }) => {
    const run = window.FLOATING_RUNS[0];
    run.name = 'GPT‑6 Sol · latency benchmark';
    run.turns = [{ question, lesson }];
    delete run.narration;
    const validation = Hearly.validateLesson(lesson, { targets: Object.keys(run.scenario.targets), evidence: run.scenario.evidence });
    if (!validation.valid) return { run, validation, info: null };
    const info = await window.floatingPreview.load(0);
    return { run, validation, info };
  }, { lesson, question });
  const compiled = performance.now();
  assert.ok(validation.valid, validation.errors.join('\n'));
  assert.deepEqual(info.skipped, []);
  assert.equal(lesson.mode, 'voice');
  run.narration = narrate(info, out);
  const audioReady = performance.now();
  const audio = audioBounds(`${out}/narration.wav`);
  fs.writeFileSync(replay, sourceHtml.replace(initialRun, () => `<script>window.FLOATING_RUNS=${JSON.stringify([run]).replaceAll('<', '\\u003c')};</script>`));
  await page.evaluate(url => {
    const el = document.querySelector('#narration');
    el.src = url;
    el.muted = true;
  }, run.narration);
  await page.waitForFunction(() => document.querySelector('#narration').readyState >= 2);
  const marks = [];
  await page.exposeFunction('benchmarkMark', name => { marks.push({ name, at: performance.now() }); });
  await page.evaluate(({ first, last, end }) => {
    const a = document.querySelector('#narration');
    const scrubber = document.querySelector('#scrub');
    const button = document.querySelector('#play');
    const observed = new Set();
    function mark(flag) {
      if (observed.has(flag)) return;
      observed.add(flag);
      void window.benchmarkMark(flag);
    }
    const record = () => {
      if (document.querySelector('#pad').style.visibility === 'visible') mark('notepad visible');
      if (a.currentTime >= first) mark('first spoken audio');
      if (a.currentTime >= last) mark('last spoken audio');
      if (Number(scrubber.value) >= end - 0.02 && button.textContent === 'Play') {
        mark('playback complete');
        return;
      }
      requestAnimationFrame(record);
    };
    a.addEventListener('playing', () => mark('audio playback started'), { once: true });
    button.addEventListener('click', () => requestAnimationFrame(record), { once: true });
  }, { ...audio, end: info.T });
  const playRequested = performance.now();
  await page.locator('#play').click();
  await page.waitForFunction(end => {
    const slider = document.querySelector('#scrub');
    return Number(slider.value) >= end - 0.02 && document.querySelector('#play').textContent === 'Play';
  }, info.T, { timeout: Math.ceil(info.T * 1000) + 15_000 });
  const finished = performance.now();
  const finalWaterCells = await page.evaluate(() => [...document.querySelectorAll('#pages > g')]
    .filter(page => page.style.display !== 'none' && Number(page.getAttribute('opacity')) > 0.5)
    .flatMap(page => [...page.querySelectorAll('[data-fill-column]')])
    .filter(cell => Number(cell.getAttribute('height')) > 0.5).length);
  const ms = time => time === undefined ? null : Math.round(time - submitted);
  const fromSubmitMs = { submitted: 0, modelRequestSent: ms(sent), firstModelText: ms(firstText), fullModelResponse: ms(ended),
    engineCompiled: ms(compiled), narrationRendered: ms(audioReady), playbackRequested: ms(playRequested),
    ...Object.fromEntries(marks.map(({ name, at }) => [name, ms(at)])), playbackFinished: ms(finished) };
  assert.ok(fromSubmitMs['first spoken audio'] > fromSubmitMs.narrationRendered);
  const report = { model, effort, provider: 'Codex App Server, signed-in ChatGPT service',
    measurement: 'One warm-renderer run from a typed question and supplied PNG through muted browser audio-clock playback. No mic, STT, WPF overlay startup, or public Responses API key.',
    fromSubmitMs, requestMs: Math.round(ended - sent), firstModelTextMs: firstText === undefined ? null : Math.round(firstText - sent),
    compileMs: Math.round(compiled - ended), ttsMs: Math.round(audioReady - compiled), lessonTimelineMs: Math.round(info.T * 1000),
    actions: info.actions, skipped: info.skipped, finalWaterCells, cues: info.timeline };
  fs.writeFileSync(`${out}/timing.json`, JSON.stringify(report, null, 2) + '\n');
  console.log(JSON.stringify(report));
} finally {
  app.close();
  if (browser) await browser.close();
}
