// Scores the engine against a reference scene: SSIM of the notepad area
// (x1070..1570, y30..730), sampled every 0.25 s from the start of each answer
// and when each page is complete. Run with: node tools/score.mjs scene-1
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { PNG } from 'pngjs';
import { ssim } from 'ssim.js';
import { openRef, SCENES, launchOpts } from './refpage.mjs';
const id = process.argv[2] ?? 'scene-1';
// when Hearly starts each answer in the reference (from its TURNS table), and when the page is done
// each notepad page of the reference: when it starts (Hearly's answer) and when it is complete
const REF_TURNS = {
  'scene-1': [[3.0, 15.4], [18.5, 31.6], [34.2, 45.5]],
  'scene-2': [[3.2, 20.0], [22.6, 32.2], [32.4, 44.9]],
  'scene-3': [[2.9, 16.4], [18.8, 39.2], [39.6, 47.4]],
  'scene-4': [[2.8, 11.8], [11.9, 24.0], [24.2, 33.6], [33.8, 45.9]],
  'scene-5': [[2.2, 9.4], [11.2, 20.2], [22.0, 38.9]],
  'scene-6': [[2.3, 22.6], [22.8, 32.6], [32.8, 45.0]],
  'scene-7': [[2.2, 14.9], [15.0, 24.3], [24.4, 45.8], [45.9, 53.9]],
  'scene-8': [[1.9, 17.6], [17.8, 27.2], [27.4, 45.0]],
};
const clip = { x: 1070, y: 30, width: 500, height: 700 };
const img = buf => { const p = PNG.sync.read(buf); return { data: new Uint8ClampedArray(p.data), width: p.width, height: p.height }; };
const browser = await chromium.launch(launchOpts);
const ref = await openRef(browser, SCENES.find(s => s.startsWith(id + '-')));
const eng = await browser.newPage({ viewport: { width: 1600, height: 1000 } });
await eng.goto(pathToFileURL(path.resolve('harness/index.html')).href + '?run=' + encodeURIComponent('fixture · ' + id));
await eng.addStyleTag({ content: 'svg#s{position:fixed!important;left:0;top:0;width:1600px!important;height:1000px!important;z-index:999}' });
await eng.waitForFunction(() => window.__info);
const info = process.env.VOICE ? await eng.evaluate(v => window.__voice(v), process.env.VOICE) : await eng.evaluate(() => window.__info);
const ours = info.timeline.filter(x => /^page \d+:/.test(x.what)).map(x => x.t);
fs.mkdirSync('out/score', { recursive: true });
const rows = [];
for (const [k, [ra, rEnd]] of REF_TURNS[id].entries()) {
  const oa = ours[k], oEnd = (ours[k + 1] ?? info.T + 0.85) - 0.85;
  const samples = [];
  for (let d = 0; d <= rEnd - ra; d += 0.25) {
    await ref.evaluate(x => window.__seek(x), ra + d);
    await eng.evaluate(x => window.__seek(x), Math.min(oa + d, oEnd));
    const a = img(await ref.screenshot({ clip })), b = img(await eng.screenshot({ clip }));
    samples.push(ssim(a, b).mssim);
  }
  await ref.evaluate(x => window.__seek(x), rEnd);
  await eng.evaluate(x => window.__seek(x), oEnd);
  const ra2 = await ref.screenshot({ clip, path: `out/score/${id}-p${k + 1}-ref.png` }), ob2 = await eng.screenshot({ clip, path: `out/score/${id}-p${k + 1}-engine.png` });
  const done = ssim(img(ra2), img(ob2)).mssim;
  const mean = samples.reduce((s, x) => s + x, 0) / samples.length;
  rows.push({ page: k + 1, samples: samples.length, meanSSIM: +mean.toFixed(3), minSSIM: +Math.min(...samples).toFixed(3), finishedPageSSIM: +done.toFixed(3), answerStartRef: ra, answerStartEngine: +oa.toFixed(2), series: samples.map(x => +x.toFixed(3)) });
}
console.table(rows.map(({ series, ...r }) => r));
fs.writeFileSync(`out/score/${id}.json`, JSON.stringify(rows, null, 1));
await browser.close();
