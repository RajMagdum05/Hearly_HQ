// One image with the last frame of every run, for a quick look.
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { chromium } from 'playwright';
import { launchOpts } from './refpage.mjs';
const runs = JSON.parse(fs.readFileSync('out/run-all.json', 'utf8'));
const cells = runs.map(r => `<figure><img src="${pathToFileURL(path.resolve(r.shots[r.shots.length - 1])).href}"><figcaption>${r.name} · ${r.valid ? 'valid' : 'INVALID'} · skipped ${r.skipped.length} · layout ${r.layout.length}</figcaption></figure>`).join('');
fs.writeFileSync('out/contact.html', `<html><body style="margin:0;background:#fff;font:13px system-ui"><div style="display:grid;grid-template-columns:repeat(4,1fr);gap:8px;padding:8px">${cells}</div><style>img{width:100%;display:block}figure{margin:0}</style></body></html>`);
const b = await chromium.launch(launchOpts);
const p = await b.newPage({ viewport: { width: 2400, height: 800 } });
await p.goto(pathToFileURL(path.resolve('out/contact.html')).href);
await p.screenshot({ path: 'out/contact-sheet.png', fullPage: true });
await b.close();
