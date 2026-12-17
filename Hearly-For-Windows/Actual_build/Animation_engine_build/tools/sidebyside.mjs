// Reference and engine notepad pages side by side, one row per page.
import fs from 'node:fs'; import path from 'node:path'; import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright'; import { launchOpts } from './refpage.mjs';
const id = process.argv[2] ?? 'scene-1';
const rows = JSON.parse(fs.readFileSync(`out/score/${id}.json`, 'utf8'));
const u = f => pathToFileURL(path.resolve(f)).href;
const html = `<html><body style="margin:0;background:#fff;font:600 18px system-ui">${rows.map(r => `<div style="display:flex;gap:16px;padding:12px;align-items:flex-start"><div><div>reference p${r.page}</div><img src="${u(`out/score/${id}-p${r.page}-ref.png`)}"></div><div><div>engine p${r.page} · mean SSIM ${r.meanSSIM} · finished ${r.finishedPageSSIM}</div><img src="${u(`out/score/${id}-p${r.page}-engine.png`)}"></div></div>`).join('')}</body></html>`;
fs.writeFileSync(`out/score/${id}-compare.html`, html);
const b = await chromium.launch(launchOpts); const p = await b.newPage({ viewport: { width: 1060, height: 800 } });
await p.goto(u(`out/score/${id}-compare.html`)); await p.screenshot({ path: `out/score/${id}-compare.png`, fullPage: true }); await b.close();
