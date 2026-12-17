// Records runs playing in real time (webm), one file per run.
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { launchOpts } from './refpage.mjs';
const names = process.argv.slice(2);
fs.mkdirSync('out/video', { recursive: true });
const b = await chromium.launch(launchOpts);
for (const name of names) {
  const ctx = await b.newContext({ viewport: { width: 1600, height: 1000 }, recordVideo: { dir: 'out/video/tmp', size: { width: 1600, height: 1000 } } });
  const p = await ctx.newPage();
  await p.goto(pathToFileURL(path.resolve('harness/index.html')).href + '?run=' + encodeURIComponent(name));
  await p.addStyleTag({ content: 'svg#s{position:fixed!important;left:0;top:0;width:1600px!important;height:1000px!important;z-index:999}' });
  await p.waitForFunction(() => window.__info);
  const T = await p.evaluate(() => window.__eng.T);
  await p.evaluate(() => document.getElementById('play').click());
  await p.waitForTimeout(T * 1000 + 800);
  const v = p.video();
  await ctx.close();
  const out = `out/video/${name.replace(/[^\w.-]+/g, '_')}.webm`;
  fs.renameSync(await v.path(), out);
  console.log(out, T.toFixed(1) + 's');
}
await b.close();
