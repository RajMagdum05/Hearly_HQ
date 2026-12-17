import assert from 'node:assert/strict';
import fs from 'node:fs';
import { spawnSync } from 'node:child_process';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { build } from 'esbuild';
import { chromium } from 'playwright';
import { launchOpts } from './refpage.mjs';
import { narrate } from './local-narration.mjs';

const input = fs.readFileSync(process.argv[2]);
const width = input.readUInt32BE(16);
const height = input.readUInt32BE(20);
assert.deepEqual([width, height], [1917, 1078]);
const stageHeight = 1600 * height / width;
const measurements = {
  chart: [957, 347, 509, 211, 'each stack is a bar'],
  left_wall: [958, 406, 67, 150, 'shorter wall: 3'],
};
const targets = Object.fromEntries(Object.entries(measurements).map(([id, [x, y, w, h, label]]) => [id, {
  x: x * 1600 / width, y: y * stageHeight / height, w: w * 1600 / width, h: h * stageHeight / height, label,
}]));
const barHeights = [3, 1, 2, 4, 0, 1, 3, 2];
const water = barHeights.map((value, i) => Math.min(Math.max(...barHeights.slice(0, i + 1)), Math.max(...barHeights.slice(i))) - value);
assert.deepEqual(water, [0, 2, 1, 0, 3, 2, 0, 0]);
const [left, right] = [water[1] + water[2], water[4] + water[5]];
const show = (id, kind, content, on, role = 'focus') => ({ op: 'show', id, kind, content, on, role });
const mark = (target, on, kind = 'box') => ({ op: 'mark', target, on, kind });
const stacks = show('stacks', 'columns', barHeights.map(String), 'stacks');
const leftFill = { op: 'fill', object: 'stacks', range: [1, 2], level: 3, on: 'Watch' };
const lesson = { status: 'answer', mode: 'voice', title: 'Watch the rain collect', beats: [{ id: 'rain', evidence: ['frame_309'], segments: [
  { say: 'Think of the numbers as stacks of blocks. Rain falls into the dips.',
    actions: [mark('chart', 'stacks', 'point'), stacks],
    if_target_missing: { target: 'chart', say: 'Think of the numbers as stacks of blocks. Rain falls into the dips.', actions: [stacks] } },
  { say: 'Watch the left dip fill. Any higher, and it spills over the shorter wall.',
    actions: [mark('left_wall', 'shorter', 'point'), leftFill],
    if_target_missing: { target: 'left_wall', say: 'Watch the left dip fill. Any higher, and it spills over the shorter wall.', actions: [leftFill] } },
  { say: 'Count the blue squares. Two above the short stack, and one above the next.',
    actions: [show('left', 'code', `Left   2 + 1 = ${left}`, 'next')] },
  { say: 'Watch the right dip. The empty spot holds three, and the next holds two.',
    actions: [{ op: 'fill', object: 'stacks', range: [4, 5], level: 3, on: 'right' }, show('right', 'code', `Right  3 + 2 = ${right}`, 'two')] },
  { say: 'The blue squares are the trapped water. Three plus five gives us eight.',
    actions: [show('total', 'equation', `${left} + ${right} = ${left + right}`, 'eight', 'good')] },
] }] };

const run = {
  name: 'Rainwater at 3:09', model: 'Example planner JSON', stageHeight, skipWait: true,
  padPosition: { x: 90, y: 250 },
  sourceImage: `data:image/png;base64,${input.toString('base64')}`,
  scenario: { id: 'whiteboard-309', windowTitle: 'Trapping Rainwater Problem', source: 'Video · 3:09', evidence: ['frame_309'], targets },
  turns: [{ question: 'I am not able to understand what he is teaching. Explain it in a simple, animated way.', lesson }],
};
const noTargets = { ...run, name: 'Rainwater without screen marks', turns: [{ ...run.turns[0], missing: Object.keys(targets) }] };
const out = 'out/whiteboard-animated';
fs.mkdirSync(out, { recursive: true });
const { outputFiles } = await build({ entryPoints: ['src/main.ts'], bundle: true, write: false, format: 'iife', globalName: 'Hearly', target: 'es2022' });
const pageFile = `${out}/preview.html`;
const template = fs.readFileSync('tools/floating-preview.html', 'utf8')
  .replace('<head>', '<head>\n  <base href="../../harness/">')
  .replace('<script src="engine.js"></script>', () => `<script>${outputFiles[0].text}</script>`);
function savePreview() {
  fs.writeFileSync(pageFile, template.replace('<script src="floating-runs.js"></script>', () =>
    `<script>window.FLOATING_RUNS=${JSON.stringify([run, noTargets]).replaceAll('<', '\\u003c')};</script>`));
}
savePreview();
fs.writeFileSync(`${out}/lesson.json`, JSON.stringify(lesson, null, 2) + '\n');
fs.writeFileSync(`${out}/targets.json`, JSON.stringify({ captureSize: [width, height], measurements, targets }, null, 2) + '\n');

async function makeLoop(page, times) {
  const directory = fs.mkdtempSync(path.resolve('.tmp/whiteboard-frames-'));
  const frames = [];
  const stage = await page.locator('#stage').boundingBox();
  const scale = stage.width / 1600;
  const clip = {
    x: stage.x + (run.padPosition.x - 10) * scale,
    y: stage.y + (run.padPosition.y - 10) * scale,
    width: (500 * 0.72 + 20) * scale,
    height: (710 * 0.72 + 20) * scale,
  };
  for (const [i, time] of times.entries()) {
    await page.evaluate(t => window.floatingPreview.seek(t), time);
    const file = path.join(directory, `${i}.png`);
    await page.screenshot({ path: file, clip });
    frames.push(file);
  }
  const manifest = path.join(directory, 'frames.json');
  fs.writeFileSync(manifest, JSON.stringify(frames));
  const gif = spawnSync('python', ['-c', [
    'import sys, json', 'from PIL import Image',
    'with open(sys.argv[1], encoding="utf-8") as m: files = json.load(m)',
    'images = [Image.open(f).convert("RGB") for f in files]',
    'images[0].save(sys.argv[2], save_all=True, append_images=images[1:], duration=[145]*(len(images)-1)+[2000], loop=0)',
  ].join('\n'), manifest, path.resolve(out, 'water-fills.gif')], { windowsHide: true, encoding: 'utf8' });
  if (gif.status !== 0) throw new Error(gif.stderr || gif.error?.message || 'Could not build the animation preview');
}

const browser = await chromium.launch(launchOpts);
try {
  const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } });
  await page.goto(pathToFileURL(path.resolve(pageFile)).href);
  await page.waitForFunction(() => document.querySelector('#pad-handle'));
  const validation = await page.evaluate(() => {
    const r = window.FLOATING_RUNS[0];
    return Hearly.validateLesson(r.turns[0].lesson, { targets: Object.keys(r.scenario.targets), evidence: r.scenario.evidence });
  });
  assert.ok(validation.valid, validation.errors.join('\n'));
  const info = await page.evaluate(() => window.floatingPreview.load(0));
  assert.deepEqual(info.skipped, []);
  const fills = info.timeline.filter(cue => cue.what.startsWith('fill '));
  assert.equal(fills.length, 2);
  async function heightsAt(time) {
    return page.evaluate(t => {
      window.floatingPreview.seek(t);
      return [...document.querySelectorAll('[data-fill-column]')].map(rect => Number(rect.getAttribute('height')));
    }, time);
  }
  const empty = await heightsAt(fills[0].t - 0.05);
  const rising = await heightsAt(fills[0].t + 0.73);
  const first = await heightsAt(fills[1].t - 0.05);
  const total = await heightsAt(info.T);
  assert.equal(empty.filter(Boolean).length, 0);
  assert.ok(rising.some(h => h > 0 && h < Math.max(...total) - 0.2));
  assert.equal(first.filter(Boolean).length, left);
  assert.equal(total.filter(Boolean).length, left + right);
  assert.deepEqual(await heightsAt(fills[0].t - 0.05), empty);
  await page.evaluate(t => window.floatingPreview.seek(t), info.T);
  assert.equal(await page.locator('#pages text').filter({ hasText: '3 + 5 = 8' }).count(), 1);
  await page.locator('#stage').screenshot({ path: `${out}/explained.png` });
  const firstCue = info.timeline.find(cue => cue.what.startsWith('say: '));
  await makeLoop(page, [firstCue.t, ...Array.from({ length: 12 }, (_, i) => firstCue.t + i * 0.15),
    ...fills.flatMap(cue => Array.from({ length: 11 }, (_, i) => cue.t + i * 0.15)), info.T]);
  const fallback = await page.evaluate(() => window.floatingPreview.load(1));
  assert.equal(fallback.branches.length, 2);
  assert.deepEqual(fallback.skipped, []);
  run.narration = narrate(info, out);
  const speechCues = plan => plan.timeline.filter(entry => entry.what.startsWith('say: '));
  noTargets.narration = info.T === fallback.T && JSON.stringify(speechCues(info)) === JSON.stringify(speechCues(fallback)) ? run.narration : narrate(fallback, out);
  savePreview();
  await page.reload();
  await page.waitForFunction(() => Number.isFinite(document.querySelector('#narration').duration));
  await page.locator('#narration').evaluate(audio => { audio.muted = true; });
  await page.locator('#play').click();
  await page.waitForFunction(() => {
    const audio = document.querySelector('#narration');
    return !audio.paused && audio.currentTime > 3.55;
  });
  await page.locator('#play').click();
  assert.equal(await page.locator('#narration').evaluate(audio => audio.paused), true);
  const savedRuns = JSON.parse(fs.readFileSync('harness/runs.js', 'utf8').trim().replace(/^window\.RUNS = /, '').replace(/;$/, ''));
  const preserved = await page.evaluate(runs => {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.style.cssText = 'position:absolute;left:-1800px;top:0;width:1600px;height:1000px';
    document.body.append(svg);
    const engine = new Hearly.Engine(svg);
    try {
      return runs.map(run => {
        const info = engine.load(run);
        for (const cue of info.timeline) engine.render(cue.t);
        engine.render(info.T);
        return { name: run.name, skipped: info.skipped };
      });
    } finally { svg.remove(); }
  }, savedRuns);
  assert.ok(preserved.every(run => !run.skipped.length));
  fs.writeFileSync(`${out}/verification.json`, JSON.stringify({ actionCount: info.actions, fills, water, empty, rising, first, total, fallback: fallback.branches, audioPlayed: true, preserved }, null, 2));
  console.log(`${info.actions} actions, animated water counts 0 → ${left} → ${left + right}, browser narration verified.`);
} finally {
  await browser.close();
}
