import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { build } from 'esbuild';
import { launchOpts } from './refpage.mjs';

// From Animation_engine_build, run with the original rainwater screenshot path.
// The two rainwater lesson payloads and target rectangles come from out/rainwater-demo.

const out = 'out/floating-review';
fs.mkdirSync(out, { recursive: true });
const json = file => JSON.parse(fs.readFileSync(`out/rainwater-demo/${file}.json`, 'utf8'));
const sourceImage = `data:image/png;base64,${fs.readFileSync(process.argv[2]).toString('base64')}`;
const { captureSize, captureTargets } = json('screen-targets');
const targets = Object.fromEntries(Object.entries(captureTargets).map(([key, box]) => [key, {
  x: box.x * 1600 / captureSize.width, w: box.w * 1600 / captureSize.width,
  y: box.y * 828 / captureSize.height, h: box.h * 828 / captureSize.height, label: box.label,
}]));
const rain = {
  name: 'Rainwater on the original screen', model: 'Example planner JSON', sourceImage,
  scenario: { id: 'rainwater-floating', windowTitle: 'Trapping Rain Water', targets, evidence: ['frame_1'] },
  turns: [
    { question: 'Why use the shorter wall here?', lesson: json('lesson') },
    { question: 'How much water in the gap to the left?', lesson: json('follow-up') },
  ],
};
const sg = (say, actions) => ({ say, actions });
const show = (id, kind, content) => ({ op: 'show', id, kind, content });
const create = (id, name, question, sourceText, segments) => ({
  name, model: 'Example planner JSON', sourceText,
  scenario: { id, windowTitle: name, targets: {}, evidence: ['input'] },
  turns: [{ question, lesson: { title: name, status: 'answer', mode: 'quiet', beats: [{ id: 'explain', evidence: ['input'], segments }] } }],
});
const queue = create('new-queue', 'Airport queue', 'Who gets served after Maya?', 'Check-in queue\n\nMaya  →  Remy  →  Noor', [
  sg('Remy is next because the line is served from the front.', [show('line', 'row', ['Maya', 'Remy', 'Noor']), { op: 'frame', id: 'front', row: 'line', range: [0, 0] }]),
  sg('After Maya is served, move the front marker to Remy.', [{ op: 'move', id: 'front', range: [1, 1], on: 'Remy' }, { op: 'highlight', object: 'line:1', role: 'focus', on: 'Remy' }]),
]);
const price = create('new-price', 'Two discounts', 'Is ten percent off twice the same as twenty percent off?', 'Original price: $100\nOffer: 10% off, then another 10% off', [
  sg('The price is eighty-one dollars, because the second discount is on ninety dollars.', [show('first', 'equation', '$100 − $10 = $90')]),
  sg('Ten percent of ninety dollars is nine dollars, so take nine dollars off the new price.', [show('second', 'equation', '$90 − $9 = $81'), { op: 'check', object: 'second' }]),
]);
const flow = create('new-package', 'Return workflow', 'Why do I need the receipt?', 'Return request\nReceipt lookup\nRefund approval', [
  sg('The receipt links the return to the original purchase.', [show('receipt', 'node', 'Receipt'), show('purchase', 'node', 'Purchase'), { op: 'connect', from: 'receipt', to: 'purchase' }]),
  sg('Once the purchase is verified, the refund can move to approval.', [{ op: 'page', title: 'Approve the refund' }, show('approval', 'steps', ['Match the purchase', 'Approve the refund'])]),
]);
const bars = create('new-bars', 'Monthly trend', 'Can you draw a line chart of 2, 5, 3?', 'January  2\nFebruary 5\nMarch    3', [
  sg('The value rises to five in February and falls to three in March.', [show('trend', 'linechart', ['2', '5', '3'])]),
]);
const dense = create('new-dense', 'Thirty two readings', 'Can you show all 32 readings on one row?', 'Readings 100 through 131', [
  sg('Here are all thirty-two readings.', [show('readings', 'row', Array.from({ length: 32 }, (_, i) => String(100 + i)))]),
]);
const runs = [rain, queue, price, flow, bars, dense];
// The preview bundles the playable cases. Unsupported and stress cases stay in the test report.
const template = fs.readFileSync('tools/floating-preview.html', 'utf8');
const { outputFiles } = await build({ entryPoints: ['src/main.ts'], bundle: true, write: false, format: 'iife', globalName: 'Hearly', target: 'es2022' });
const bundle = outputFiles[0].text;
fs.writeFileSync(`${out}/preview.html`, template
  .replace('<head>', '<head>\n  <base href="../../harness/">')
  .replace('<script src="engine.js"></script>', () => `<script>${bundle}</script>`)
  .replace('<script src="floating-runs.js"></script>', () => `<script>window.FLOATING_RUNS=${JSON.stringify(runs.slice(0, 4)).replaceAll('<', '\\u003c')};</script>`));

const browser = await chromium.launch(launchOpts);
const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
const pageErrors = [];
page.on('pageerror', error => pageErrors.push(error.message));
page.on('requestfailed', request => pageErrors.push(request.failure().errorText));
try {
  await page.goto(pathToFileURL(path.resolve(`${out}/preview.html`)).href);
  await page.waitForFunction(() => document.querySelector('#pad-handle') && document.querySelector('#source').complete);
  const info = await page.evaluate(() => window.floatingPreview.load(0));
  assert.equal(info.actions, 13);
  assert.deepEqual(info.skipped, []);
  await page.locator('#play').click();
  await page.waitForFunction(() => Number(document.querySelector('#scrub').value) > 0.15);
  await page.locator('#play').click();
  assert.equal(await page.locator('#pad').evaluate(el => getComputedStyle(el).visibility), 'hidden');
  const pointerPositions = [];
  for (const entry of info.timeline.filter(e => e.what.startsWith('mark '))) {
    await page.evaluate(t => window.floatingPreview.seek(t), entry.t + 1.65);
    const expectedId = entry.what.split(' ').at(-1);
    const measured = await page.locator('#ptr').evaluate(el => ({
      position: el.getAttribute('transform'), opacity: Number(el.getAttribute('opacity')), label: el.querySelector('#ptrTx').textContent,
      drawnStrokes: [...document.querySelectorAll('#ann > path')].filter(path => path.getAttribute('d') && Number(path.getAttribute('opacity')) > 0.1).length,
    }));
    assert.equal(measured.label, targets[expectedId].label);
    assert.ok(measured.opacity > 0.8);
    assert.ok(measured.drawnStrokes > 0);
    const pointerX = Number(measured.position.match(/translate\(([\d.]+)/)[1]);
    assert.ok(Math.abs(pointerX - (targets[expectedId].x + targets[expectedId].w + 14)) < 0.2);
    pointerPositions.push({ target: expectedId, t: entry.t, ...measured });
    if (expectedId === 'bar_6') {
      await page.evaluate(t => window.floatingPreview.seek(t), entry.t + 2.1);
      await page.locator('#stage').screenshot({ path: `${out}/floating-notepad.png` });
    }
  }
  assert.equal(new Set(pointerPositions.map(p => p.position)).size, 5);
  const handle = await page.locator('#pad-handle').boundingBox();
  const initialPad = await page.locator('#pad').getAttribute('transform');
  await page.mouse.move(handle.x + 30, handle.y + 20);
  await page.mouse.down();
  await page.mouse.move(handle.x - 150, handle.y + 75, { steps: 8 });
  await page.mouse.up();
  const draggedPad = await page.locator('#pad').getAttribute('transform');
  assert.notEqual(initialPad, draggedPad);
  assert.equal(await page.evaluate(() => {
    const r = document.querySelector('#stage').getBoundingClientRect();
    return document.elementFromPoint(r.left + 20, r.top + 20).id;
  }), 'source');

  const cases = await page.evaluate(input => input.map(run => {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.style.cssText = 'position:absolute;left:-1800px;top:0;width:1600px;height:1000px';
    document.body.append(svg);
    const validation = run.turns.map(turn => Hearly.validateLesson(turn.lesson, { targets: Object.keys(run.scenario.targets), evidence: run.scenario.evidence }));
    const engine = new Hearly.Engine(svg);
    try {
      const info = engine.load(run);
      let frameTravel;
      if (run.scenario.id === 'new-queue') {
        const movementLine = info.timeline.find(entry => entry.what.startsWith('say: After Maya'));
        engine.render(movementLine.t);
        const marker = svg.querySelector('#pages path[stroke-width="4.5"]');
        const before = marker.getBBox().x;
        engine.render(info.T);
        frameTravel = marker.getBBox().x - before;
      }
      for (let t = 0; t <= info.T; t += 0.12) engine.render(t);
      engine.render(info.T);
      const visible = selector => [...svg.querySelectorAll(selector)].filter(el => getComputedStyle(el).visibility === 'visible' && Number(getComputedStyle(el).opacity) > 0.1);
      const cells = visible('#pages text').filter(el => /^\d{3}$/.test(el.textContent)).map(el => el.getBBox());
      const overlaps = cells.slice(1).filter((box, i) => cells[i].x + cells[i].width > box.x).length;
      return { name: run.name, valid: validation.every(report => report.valid), errors: validation.flatMap(report => report.errors), actions: info.actions,
        skipped: info.skipped, pages: info.pages, duration: info.T, frameTravel, adjacentCellTextOverlaps: overlaps,
        wordContent: visible('#pages text').map(el => el.textContent), renderedStrokes: [...svg.querySelectorAll('#pages path')].filter(el => el.getAttribute('d')).length };
    } finally { svg.remove(); }
  }), runs.slice(1));
  assert.ok(cases.slice(0, 3).every(c => c.valid && !c.skipped.length && c.renderedStrokes));
  assert.ok(cases[0].frameTravel > 40);
  assert.ok(cases[1].wordContent.includes('$90 − $9 = $81'));
  assert.ok(cases[2].wordContent.includes('2. Approve the refund'));
  assert.equal(cases[3].valid, false);
  assert.ok(cases[4].adjacentCellTextOverlaps > 0);
  const existingRuns = JSON.parse(fs.readFileSync('harness/runs.js', 'utf8').trim().replace(/^window\.RUNS = /, '').replace(/;$/, ''));
  const existing = await page.evaluate(input => {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.style.cssText = 'position:absolute;left:-1800px;top:0;width:1600px;height:1000px';
    document.body.append(svg);
    const engine = new Hearly.Engine(svg);
    try {
      return input.map(run => {
        try {
          const info = engine.load(run);
          for (const cue of info.timeline) engine.render(cue.t);
          engine.render(info.T);
          return { name: run.name, skipped: info.skipped };
        } catch (error) {
          return { name: run.name, error: error.message };
        }
      });
    } finally { svg.remove(); }
  }, existingRuns);
  assert.deepEqual(pageErrors, []);
  const results = { overlay: { engineActions: info.actions, skipped: info.skipped, pointerPositions, initialPad, draggedPad, sourceReceivesClicks: true }, cases, existing, pageErrors };
  fs.writeFileSync(`${out}/results.json`, JSON.stringify(results, null, 2));
  console.log(JSON.stringify(results));
} finally {
  await browser.close();
}
