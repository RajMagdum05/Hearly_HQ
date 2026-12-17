import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { build } from 'esbuild';
import { chromium } from 'playwright';
import { narrate } from './local-narration.mjs';
import { launchOpts } from './refpage.mjs';

const out = 'out/whiteboard-sol';
const planPath = process.argv[2] ?? `${out}/sol-lesson.json`;
const solLesson = JSON.parse(fs.readFileSync(planPath, 'utf8'));
const gold = [0, 2, 1, 0, 3, 2, 0, 0];
const dryStacks = [3, 1, 2, 4, 0, 1, 3, 2];
const browser = await chromium.launch(launchOpts);
try {
  const page = await browser.newPage({ viewport: { width: 1440, height: 990 } });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const toUrl = file => pathToFileURL(path.resolve(file)).href;
  await page.goto(toUrl('out/whiteboard-animated/preview.html'));
  const baseline = await page.evaluate(() => window.FLOATING_RUNS[0]);
  baseline.name = 'Original lesson · comparison';
  const sol = {
    ...baseline,
    name: 'GPT‑6 Sol · independent lesson', model: 'gpt-6-sol', narration: undefined,
    turns: [{ question: 'i am not able to understand what he is teaching so explain me in simple and animated way so i opened the window of ti', lesson: solLesson }],
  };
  const runs = [sol, baseline];
  const bundle = (await build({ entryPoints: ['src/main.ts'], bundle: true, write: false, format: 'iife', globalName: 'Hearly', target: 'es2022' })).outputFiles[0].text;
  const template = fs.readFileSync('tools/floating-preview.html', 'utf8')
    .replace('<head>', '<head>\n  <base href="../../harness/">')
    .replace('<script src="engine.js"></script>', () => `<script>${bundle}</script>`);
  const preview = `${out}/compare.html`;
  function savePreview() {
    fs.writeFileSync(preview, template.replace('<script src="floating-runs.js"></script>', () =>
      `<script>window.FLOATING_RUNS=${JSON.stringify(runs).replaceAll('<', '\\u003c')};</script>`));
  }
  savePreview();
  await page.goto(toUrl(preview));
  const results = [];
  for (const [index, run] of runs.entries()) {
    const check = await page.evaluate(i => {
      const r = window.FLOATING_RUNS[i];
      return Hearly.validateLesson(r.turns[0].lesson, { targets: Object.keys(r.scenario.targets), evidence: r.scenario.evidence });
    }, index);
    const info = await page.evaluate(i => window.floatingPreview.load(i), index);
    const sampled = await page.evaluate(({ duration, dryStacks, gold }) => {
      const same = (a, b) => a.every((value, i) => value === b[i]);
      const exactDry = dryStacks.map(() => 0);
      const puddles = [gold.slice(0, 4).concat([0, 0, 0, 0]), [0, 0, 0, 0].concat(gold.slice(4))];
      const milestones = {};
      let partialRise = false;
      let frame;
      for (let i = 0; i <= Math.ceil(duration * 10); i++) {
        const time = Math.min(duration, i / 10);
        window.floatingPreview.seek(time);
        for (const group of new Set([...document.querySelectorAll('[data-column-block]')].map(el => el.parentElement))) {
          let visible = true;
          for (let ancestor = group; ancestor; ancestor = ancestor.parentElement) {
            const style = getComputedStyle(ancestor);
            if (style.display === 'none' || style.visibility !== 'visible' || Number(style.opacity) < 0.5) { visible = false; break; }
          }
          if (!visible) continue;
          const dry = dryStacks.map(() => 0);
          const water = dryStacks.map(() => 0);
          for (const block of group.querySelectorAll('[data-column-block]')) {
            if (Number(block.getAttribute('opacity')) > 0.99) dry[Number(block.dataset.columnBlock)]++;
          }
          for (const block of group.querySelectorAll('[data-fill-column]')) {
            const width = Number(block.getAttribute('width'));
            const height = Number(block.getAttribute('height'));
            if (height > 0.05 && height < width - 0.05) partialRise = true;
            if (height >= width - 0.05) water[Number(block.dataset.fillColumn)]++;
          }
          if (dry.length !== dryStacks.length || !same(dry, dryStacks)) continue;
          const stage = same(water, gold) ? 'bothPuddles' : same(water, exactDry) ? 'dry' : same(water, puddles[0]) ? 'leftOnly' : same(water, puddles[1]) ? 'rightOnly' : undefined;
          if (stage) {
            const record = milestones[stage] ??= { start: time, last: time, water };
            record.last = time;
          }
          if (time === duration) frame = { dry, water };
        }
      }
      return { milestones, partialRise, finalVisibleChart: frame };
    }, { duration: info.T, dryStacks, gold });
    const screenshotAt = sampled.milestones.bothPuddles?.last ?? info.T;
    await page.evaluate(t => window.floatingPreview.seek(t), screenshotAt);
    const visibleText = await page.locator('#pages > g:visible text').allTextContents();
    await page.locator('#stage').screenshot({ path: `${out}/${index ? 'baseline' : 'gpt-sol'}.png` });
    results.push({ name: run.name, check, info, sampled, visibleText });
  }
  assert.ok(results[1].sampled.milestones.bothPuddles && results[1].sampled.milestones.leftOnly, 'Reference did not reproduce its verified phases');
  if (solLesson.mode === 'voice' && results[0].info.timeline.some(entry => entry.what.startsWith('say: '))) sol.narration = narrate(results[0].info, out);
  savePreview();
  await page.reload();
  await page.waitForFunction(() => document.querySelector('#pad-handle'));
  if (sol.narration) {
    await page.locator('#narration').evaluate(audio => { audio.muted = true; });
    await page.locator('#play').click();
    await page.waitForFunction(() => {
      const audio = document.querySelector('#narration');
      return !audio.paused && audio.currentTime > 3.5;
    });
    await page.locator('#play').click();
  }
  fs.writeFileSync(`${out}/comparison.json`, JSON.stringify({ model: 'gpt-6-sol', modelLessonEdited: false, errors, results }, null, 2) + '\n');
  console.log(JSON.stringify({ errors, results: results.map(({ name, check, info, sampled, visibleText }) => ({
    name, valid: check.valid, skipped: info.skipped, actions: info.actions, duration: info.T,
    segments: info.timeline.filter(cue => cue.what.startsWith('say: ')).map(cue => cue.what.slice(5)), sampled, visibleText,
  })) }));
} finally {
  await browser.close();
}
