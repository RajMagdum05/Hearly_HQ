import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { build } from 'esbuild';
import { chromium } from 'playwright';
import { narrate } from './local-narration.mjs';
import { launchOpts } from './refpage.mjs';

const out = 'out/whiteboard-sol-followup';
const lesson = JSON.parse(fs.readFileSync(`${out}/sol-followup.json`, 'utf8'));
const question = 'explain me this more clearly';
const browser = await chromium.launch(launchOpts);
try {
  const page = await browser.newPage({ viewport: { width: 1440, height: 990 } });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const toUrl = file => pathToFileURL(path.resolve(file)).href;
  await page.goto(toUrl('out/whiteboard-sol/compare.html'));
  const first = await page.evaluate(() => window.FLOATING_RUNS[0]);
  assert.equal(first.model, 'gpt-6-sol');
  const priorPlan = JSON.parse(fs.readFileSync('out/whiteboard-sol/sol-lesson.json', 'utf8'));
  assert.deepEqual(first.turns[0].lesson, priorPlan);
  const run = { ...first, name: 'GPT‑6 Sol · follow-up', startTurn: 2, narration: undefined,
    turns: [...first.turns, { question, lesson }] };

  const bundle = (await build({ entryPoints: ['src/main.ts'], bundle: true, write: false, format: 'iife', globalName: 'Hearly', target: 'es2022' })).outputFiles[0].text;
  const template = fs.readFileSync('tools/floating-preview.html', 'utf8')
    .replace('<head>', '<head>\n  <base href="../../harness/">')
    .replace('<script src="engine.js"></script>', () => `<script>${bundle}</script>`);
  const preview = `${out}/preview.html`;
  function savePreview() {
    fs.writeFileSync(preview, template.replace('<script src="floating-runs.js"></script>', () =>
      `<script>window.FLOATING_RUNS=${JSON.stringify([run]).replaceAll('<', '\\u003c')};</script>`));
  }
  savePreview();
  await page.goto(toUrl(preview));
  const validation = await page.evaluate(() => {
    const r = window.FLOATING_RUNS[0];
    const known = new Map();
    return r.turns.map(turn => {
      const result = Hearly.validateLesson(turn.lesson, { known, targets: Object.keys(r.scenario.targets), evidence: r.scenario.evidence });
      for (const beat of turn.lesson.beats) for (const segment of beat.segments) for (const action of segment.actions) {
        if (action.op === 'show' && action.id) known.set(action.id, Array.isArray(action.content) ? action.content.length : -1);
      }
      return result;
    });
  });
  assert.ok(validation.every(result => result.valid), JSON.stringify(validation));
  const info = await page.evaluate(() => window.floatingPreview.load(0));
  assert.deepEqual(info.skipped, []);
  assert.equal(info.overflowPages, 0, 'An automatic page break separated the chart and the explanation');
  const start = info.timeline.find(cue => cue.what === 'turn 2')?.t;
  assert.ok(start !== undefined, 'Could not find the follow-up on the playback timeline');
  const waterPhases = await page.evaluate(({ start, end }) => {
    const counts = new Set();
    for (let t = start; t <= end; t += 0.1) {
      window.floatingPreview.seek(t);
      const active = [...document.querySelectorAll('[data-fill-column]')].filter(cell => {
        if (Number(cell.getAttribute('height')) < Number(cell.getAttribute('width')) - 0.05) return false;
        for (let e = cell; e; e = e.parentElement) {
          const style = getComputedStyle(e);
          if (style.display === 'none' || style.visibility !== 'visible' || Number(style.opacity) < 0.5) return false;
        }
        return true;
      });
      counts.add(active.length);
    }
    return [...counts];
  }, { start, end: info.T });
  await page.evaluate(time => window.floatingPreview.seek(time), info.T);
  const finalChart = await page.evaluate(() => [...document.querySelectorAll('#pages > g')]
    .filter(page => page.style.display !== 'none' && Number(page.getAttribute('opacity')) > 0.5)
    .flatMap(page => [...page.querySelectorAll('[data-fill-column]')])
    .filter(cell => Number(cell.getAttribute('height')) > 0.5).length);
  assert.equal(finalChart, 8, 'The finished page must still show the eight water blocks');
  assert.ok(waterPhases.includes(3), 'The first three water blocks should be shown before the second puddle fills');
  await page.locator('#stage').screenshot({ path: `${out}/followup.png` });
  if (lesson.mode === 'voice') run.narration = narrate(info, out);
  savePreview();
  await page.reload();
  await page.waitForFunction(t => Number(document.querySelector('#scrub').value) >= t - 0.02, start);
  if (run.narration) {
    await page.locator('#narration').evaluate(audio => { audio.muted = true; });
    await page.locator('#play').click();
    await page.waitForFunction(t => {
      const audio = document.querySelector('#narration');
      return !audio.paused && audio.currentTime > t + 0.2;
    }, start);
    await page.locator('#play').click();
  }
  assert.deepEqual(errors, []);
  const report = { validation, followupStart: start, duration: info.T - start, waterPhases, finalChart,
    followupCues: info.timeline.filter(cue => cue.t >= start), skipped: info.skipped, errors };
  fs.writeFileSync(`${out}/verification.json`, JSON.stringify(report, null, 2) + '\n');
  console.log(JSON.stringify(report));
} finally {
  await browser.close();
}
