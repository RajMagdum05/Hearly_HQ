// Plays every run in the harness: validity, skipped actions, layout problems,
// render cost per frame, and screenshots at the end of each turn.
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { launchOpts } from './refpage.mjs';
fs.mkdirSync('out/shots', { recursive: true });
const browser = await chromium.launch(launchOpts);
const page = await browser.newPage({ viewport: { width: 1600, height: 1000 } });
await page.goto(pathToFileURL(path.resolve('harness/index.html')).href + '?run=__none');
await page.addStyleTag({ content: 'svg#s{position:fixed!important;left:0;top:0;width:1600px!important;height:1000px!important;z-index:999}' });
const names = await page.evaluate(() => window.__runs());
const only = process.env.ONLY;
const results = [];
for (const [i, name] of names.entries()) {
  if (only && !name.includes(only)) continue;
  const info = await page.evaluate(n => window.__load(n), name);
  const turnEnds = info.timeline.filter(x => x.what.startsWith('turn ')).map(x => x.t).slice(1).map(t => t - 0.85).concat([info.T]);
  const layout = await page.evaluate(() => {
    const out = [];
    const pages = [...document.querySelectorAll('#pages > g')];
    pages.forEach((g, pi) => {
      const d = g.style.display; g.style.display = '';
      const boxes = [...g.querySelectorAll('text')].map(e => ({ s: e.textContent, b: e.getBBox() }));
      boxes.forEach(({ s, b }) => { if (b.x + b.width > 1566 || b.y + b.height > 704 || b.x < 1074) out.push(`p${pi + 1} off paper: "${s}"`); });
      for (let a = 0; a < boxes.length; a++) for (let c = a + 1; c < boxes.length; c++) {
        const A = boxes[a].b, B = boxes[c].b;
        const w = Math.min(A.x + A.width, B.x + B.width) - Math.max(A.x, B.x), h = Math.min(A.y + A.height, B.y + B.height) - Math.max(A.y, B.y);
        if (w > 4 && h > 0 && w * h > 0.35 * Math.min(A.width * A.height, B.width * B.height)) out.push(`p${pi + 1} overlap: "${boxes[a].s}" / "${boxes[c].s}"`);
      }
      g.style.display = d;
    });
    return out;
  });
  // render cost: 300 frames across the whole run
  const perf = await page.evaluate(() => { const e = window.__eng, n = 300, ts = []; for (let k = 0; k < n; k++) { const t0 = performance.now(); e.render(e.T * k / n); ts.push(performance.now() - t0); } ts.sort((a, b) => a - b); return { median: ts[n >> 1], p95: ts[Math.floor(n * 0.95)] }; });
  const shots = [];
  for (const [k, t] of turnEnds.entries()) {
    await page.evaluate(x => window.__seek(x), t);
    const f = `out/shots/${String(i).padStart(2, '0')}-${name.replace(/[^\w.-]+/g, '_')}-t${k + 1}.png`;
    await page.screenshot({ path: f, clip: { x: 0, y: 0, width: 1600, height: 1000 } });
    shots.push(f);
  }
  const r = { name, valid: info.valid, actions: info.actions, skipped: info.skipped, branches: info.branches, pages: info.pages, overflow: info.overflowPages, layout, T: +info.T.toFixed(1), renderMs: { median: +perf.median.toFixed(2), p95: +perf.p95.toFixed(2) }, shots, checks: info.checks };
  results.push(r);
  console.log(`${r.valid ? 'valid  ' : 'INVALID'} ${name}: ${r.actions} actions, skipped ${r.skipped.length}, layout issues ${layout.length}, ${r.T}s, render ${r.renderMs.median}/${r.renderMs.p95} ms`);
}
fs.writeFileSync('out/run-all.json', JSON.stringify(results, null, 1));
await browser.close();
