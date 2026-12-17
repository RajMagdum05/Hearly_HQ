// Notepad crops of a reference scene at given times: node tools/refshots.mjs scene-2 21.9 32.2 44.9
import fs from 'node:fs'; import { chromium } from 'playwright'; import { openRef, SCENES, launchOpts } from './refpage.mjs';
const [id, ...ts] = process.argv.slice(2);
const b = await chromium.launch(launchOpts); const p = await openRef(b, SCENES.find(s => s.startsWith(id + '-')));
fs.mkdirSync('out/refshots', { recursive: true });
for (const t of ts) { await p.evaluate(x => window.__seek(x), +t); await p.screenshot({ path: `out/refshots/${id}-${t}.png`, clip: { x: 1070, y: 30, width: 500, height: 700 } }); }
await b.close();
